using System.Collections.Generic;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using TMPro;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    public sealed class PatrolRoute : MonoBehaviour
    {
        StationMissionManager mission;
        EVAAirlockSequence airlock;
        EVASuitController suit;
        EVAInspectController inspection;
        StationMicroGravityPlayer movement;
        Transform eye;
        readonly TMP_Text[] screens = new TMP_Text[3];
        readonly string[] codes = { "P-01   电池欠压", "L-02   滤芯堵塞", "B-03   培养盒离线" };
        readonly string[] inserted = { "P-01   已接入 · 待合闸", "L-02   已接入 · 待锁环", "B-03   已装入 · 待自检" };
        readonly string[] ready = { "P-01   合闸就绪 · 按重启", "L-02   锁环到位 · 待重启", "B-03   探头在线 · 待启动" };
        readonly string[] messages = new string[3];
        float departure = -1;
        TMP_FontAsset patrolFont;

        public void Install(Dictionary<string,Transform> nodes)
        {
            mission = GetComponent<StationMissionManager>();
            var system = nodes["EVA_SystemRoot"];
            airlock = system.GetComponent<EVAAirlockSequence>();
            suit = system.GetComponent<EVASuitController>();
            inspection = system.GetComponent<EVAInspectController>();
            movement = FindObjectOfType<StationMicroGravityPlayer>();
            eye = nodes["VR_Player_Rig"].GetComponentInChildren<Camera>(true).transform;
            mission.OnMissionResetEvent.AddListener(ResetRoute);
            mission.OnAllFixedEvent.AddListener(PrepareInspection);
            airlock.AirlockStateChanged += Transition;
            inspection.InspectionStateChanged += UpdateCheckpoints;

            // Leave room for the part to rotate without hitting a cabinet wall or socket.
            Place(nodes["Prop_BatteryCell"],new Vector3(.82f,-.52f,-1.89f));
            Place(nodes["Prop_O2Filter"],new Vector3(-.86f,-.36f,-2.92f));
            Place(nodes["Prop_SpacePlantBox"],new Vector3(.46f,.22f,-6.59f));

            var template = GetComponent<HoloUIManager>().progressText;
            foreach (var font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font.name != "EVA_SimHei_Dynamic_SDF") continue;
                // Use an independent runtime atlas. Dynamic glyphs must not dirty the EVA font asset.
                patrolFont = TMP_FontAsset.CreateFontAsset(font.sourceFontFile);
                foreach(var label in GetComponentsInChildren<TMP_Text>(true)) label.font = patrolFont;
                break;
            }
            var positions = new[]{new Vector3(1.395f,.362f,-.03f),new Vector3(-1.395f,.362f,-2.51f),new Vector3(-.18f,-.17f,-6.73f)};
            for(int i=0;i<3;i++)
            {
                var canvas = new GameObject("Station_Fault_"+i,typeof(Canvas)).GetComponent<Canvas>();
                canvas.renderMode=RenderMode.WorldSpace;
                canvas.transform.SetParent(nodes["SpaceStation_Interior"],true);
                canvas.transform.SetPositionAndRotation(positions[i],Quaternion.Euler(0,i==0?90:i==1?-90:180,0));
                canvas.transform.localScale = Vector3.one * .001f;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(560,78);
                var backing=canvas.gameObject.AddComponent<UnityEngine.UI.Image>();
                backing.color=new Color(.015f,.045f,.072f,.96f);
                backing.raycastTarget=false;
                var text=Instantiate(template,canvas.transform,false);
                text.rectTransform.anchoredPosition3D=Vector3.zero;
                text.rectTransform.sizeDelta=new Vector2(545,74);
                text.raycastTarget=false;
                text.fontSize=34;
                text.enableWordWrapping=false;
                text.gameObject.SetActive(true);
                screens[i]=text;
            }
        }

        static void Place(Transform item, Vector3 point)
        {
            var prop=item.GetComponent<ZeroGProp>();
            if (!prop) return;
            prop.SetSpawnPoint(point,item.rotation);
            // Initial placement has no selection to cancel. ResetToSpawn blocks selection for a physics tick.
            item.position = point;
            if (item.TryGetComponent<Rigidbody>(out var body)) body.position = point;
        }

        void ResetRoute()
        {
            departure=-1;
            if(movement) movement.Brake();
        }

        void PrepareInspection()
        {
            if (!mission.FullPatrol) return;
            inspection.ResetAllCheckpoints();
            departure=airlock.IsOutside ? mission.ElapsedSeconds : -1;
        }

        void UpdateCheckpoints()
        {
            if (mission.FullPatrol && mission.IsAllFixed && !mission.IsMissionComplete)
                mission.SetInspectionProgress(inspection.CompletedCount);
        }

        void Transition(EVAAirlockState state)
        {
            if (movement) movement.Brake();
            if (!mission.FullPatrol || !mission.IsAllFixed || mission.IsMissionComplete) return;
            if (state==EVAAirlockState.OutsideEVA) departure=mission.ElapsedSeconds;
            if (state!=EVAAirlockState.PressurizedIndoors || departure<0) return;
            if (airlock != null && airlock.IsStaffDemo)
            {
                // 工作人员演示不计入正式成绩，也不提交舱外进度。
                departure=-1;
                return;
            }
            UpdateCheckpoints();
            suit.UnequipAll();
            mission.FinishReturn(mission.ElapsedSeconds-departure);
            departure=-1;
        }

        void Update()
        {
            if (!mission) return;
            for(int i=0;i<3;i++)
            {
                var t=screens[i];
                if (!t) continue;
                bool show=mission.FullPatrol && mission.IsMissionRunning && !mission.IsMissionComplete;
                var panel=t.transform.parent.gameObject;
                if(panel.activeSelf!=show) panel.SetActive(show);
                if (!show || !panel.activeInHierarchy) continue;
                bool repaired=i==0?mission.IsPowerFixed:i==1?mission.IsLifeFixed:mission.IsBioFixed;
                var stage=mission.GetStage(i);
                string message = repaired || stage==StarPatrol.UI.StationMissionManager.StationStage.Online ? "正常    ONLINE"
                    : stage==StarPatrol.UI.StationMissionManager.StationStage.Ready ? ready[i]
                    : stage==StarPatrol.UI.StationMissionManager.StationStage.Inserted ? inserted[i] : codes[i];
                messages[i] = message;
                if (t.text!=message)
                {
                    t.text=message;
                    t.color = repaired || stage==StarPatrol.UI.StationMissionManager.StationStage.Online ? new Color(.34f,1,.72f)
                        : stage==StarPatrol.UI.StationMissionManager.StationStage.Ready ? new Color(.5f,1,.8f)
                        : stage==StarPatrol.UI.StationMissionManager.StationStage.Inserted ? new Color(.4f,.92f,1f)
                        : new Color(1,.64f,.28f);
                }
                // 修复后再看屏幕不算“观察故障”；只有故障态读到线索才记一条。
                if (repaired || stage!=StarPatrol.UI.StationMissionManager.StationStage.Fault) continue;
                if(mission.IsDiagnosed(i)) continue;
                var to=t.transform.position-eye.position;
                if (to.sqrMagnitude<2.56f && Vector3.Dot(eye.forward,to.normalized)>.78f)
                    mission.Diagnose(i);
            }
        }

        /// <summary>当前故障屏文字，便于 UI/引导/测试核对同一状态。</summary>
        public string Message(int i) => i >= 0 && i < 3 ? messages[i] : "";

        void OnDestroy()
        {
            if (patrolFont)
            {
                foreach (var page in patrolFont.atlasTextures) if (page) Destroy(page);
                Destroy(patrolFont.material);
                Destroy(patrolFont);
            }
            if (airlock) airlock.AirlockStateChanged-=Transition;
            if (inspection) inspection.InspectionStateChanged-=UpdateCheckpoints;
            if (!mission) return;
            mission.OnMissionResetEvent.RemoveListener(ResetRoute);
            mission.OnAllFixedEvent.RemoveListener(PrepareInspection);
        }
    }
}
