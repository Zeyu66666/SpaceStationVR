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


            foreach (var font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font.name != "EVA_SimHei_Dynamic_SDF") continue;
                // Use an independent runtime atlas. Dynamic glyphs must not dirty the EVA font asset.
                patrolFont = TMP_FontAsset.CreateFontAsset(font.sourceFontFile);
                foreach(var label in GetComponentsInChildren<TMP_Text>(true)) label.font = patrolFont;
                break;
            }
            // StationOps installs the only physical readout. This route keeps the compact status
            // for telemetry clients without laying a second panel over the same equipment.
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
                if (!mission.IsMissionRunning) { messages[i]=""; continue; }
                bool repaired=i==0?mission.IsPowerFixed:i==1?mission.IsLifeFixed:mission.IsBioFixed;
                var stage=mission.GetStage(i);
                string message = repaired || stage==StarPatrol.UI.StationMissionManager.StationStage.Online ? "正常    ONLINE"
                    : stage==StarPatrol.UI.StationMissionManager.StationStage.Ready ? ready[i]
                    : stage==StarPatrol.UI.StationMissionManager.StationStage.Inserted ? inserted[i] : codes[i];
                messages[i] = message;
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
