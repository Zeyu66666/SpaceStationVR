using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SpaceStationVR.Dawn;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 第四阶段：舱外主动巡检。
    /// 靠近只发现目标，完成必须由玩家在设备上完成一次明确操作：
    /// 机械臂脚限位锁止 / 太阳翼 A 路稳定读回 / 隔热盖合回锁扣。
    /// 旧按钮、旧事件、快捷键和靠近自动完成都不再写成绩。
    /// </summary>
    [DefaultExecutionOrder(970)]
    public sealed class EVAStage4Controller : MonoBehaviour
    {
        public enum ArmState { Idle, Aligning, Locked }
        public enum SolarState { Waiting, ReadingA, StableA, RejectedB }
        public enum ThermalState { Closed, Open, Latching, Done }

        EVAInspectController inspect;
        EVAAirlockSequence airlock;
        EVARoboticArmRide arm;
        EVAWristAndHelmetHUD wrist;
        EVASpaceLocomotion locomotion;
        StationMissionManager mission;
        EVADesktopPreviewController desktop;
        XRInteractionManager xr;
        Transform head;
        Transform exteriorRoot;
        Transform controlsRoot;
        Transform playerRig;

        Transform armRoot;
        Transform solarRoot;
        Transform thermalRoot;
        Transform returnRoot;

        ArmState armState;
        float armAlignStart = -1f;
        XRSimpleInteractable armDockButton;
        Transform armDockAnchor;
        Transform armDockGroup;
        Transform solarGroup;
        Transform thermalGroup;
        XRSimpleInteractable armTourButton;
        TMP_Text armDockText;
        Transform dockLabel;
        TMP_Text armTourText;
        Renderer armDockLamp;
        Renderer armAlignTarget;
        Renderer armAlignPlayer;

        SolarState solarState;
        float solarReadStart = -1f;
        XRSimpleInteractable solarAButton;
        XRSimpleInteractable solarBButton;
        TMP_Text solarStatusText;
        OrbitArray array;
        XRSimpleInteractable decrease, increase;
        public Transform SolarMinusControl => decrease ? decrease.transform : null;
        public Transform SolarPlusControl => increase ? increase.transform : null;
        public bool SolarRejected => solarState==SolarState.RejectedB;
        public bool WingStill => array && array.Settled;

        ThermalState thermalState;
        OrbitField field;
        XRSimpleInteractable cool, conserve, thermalHelp;
        public bool Latching => thermalState==ThermalState.Latching;
        public Transform OpenLouvers => cool?cool.transform:null;
        public Transform ShutLouvers => conserve?conserve.transform:null;
        public Transform ThermalHelpControl => thermalHelp?thermalHelp.transform:null;
        float thermalLatchAt = -1f;
        Quaternion thermalClosed;
        Vector3 thermalClosedPos;
        GameObject thermalMarker;
        Renderer thermalLamp;
        TMP_Text thermalStatusText;
        TMP_Text thermalMarkLabel;
        XRSimpleInteractable thermalButton;
        XRSimpleInteractable thermalControl;

        GameObject returnPrompt;
        TMP_Text returnBodyText;
        XRSimpleInteractable continueButton;
        XRSimpleInteractable returnButton;
        GameObject returnHighlight;
        bool promptOpen;
        bool returnInProgress;
        EVASuitController suit;
        Renderer[] fpChestRenderers;
        bool[] fpChestOriginalEnabled;
        bool fpChestHidden;
        float resetAt = -10f;

        static readonly Color Amber = new Color(1f, .62f, .16f, 1f);
        static readonly Color Green = new Color(.22f, .95f, .62f, 1f);
        static readonly Color Red = new Color(1f, .25f, .2f, 1f);
        static readonly Color Off = new Color(.12f, .14f, .16f, 1f);
        static readonly Color Plate = new Color(.12f, .2f, .24f, 1f);
        static readonly Dictionary<(Color, float), Material> MatCache = new Dictionary<(Color, float), Material>();

        public bool ArmLocked => armState == ArmState.Locked;
        public OrbitPayload Freight {get;private set;}
        internal bool CargoAvailable => ArmLocked && CanOperate();
        internal bool CargoPanelInEVA => outside && airlock && airlock.IsOutside && !airlock.IsStaffDemo;
        public OrbitArray ArrayDrive => array;
        public OrbitField HeatDrive => field;
        public bool SolarStable => solarState == SolarState.StableA;
        public bool SolarReading => solarState == SolarState.ReadingA;
        public bool ThermalDone => thermalState == ThermalState.Done;
        public bool ThermalOpen => thermalState == ThermalState.Open || thermalState == ThermalState.Latching;
        public bool ReturnPromptOpen => promptOpen;
        public string ReturnPromptText => returnBodyText ? returnBodyText.text : "";
        public Transform ArmTarget => armRoot;
        public Transform SolarTarget => solarRoot;
        public Transform ThermalTarget => thermalRoot;
        public Transform ReturnTarget => returnRoot;
        public Transform ArmDockControl => armDockButton ? armDockButton.transform : null;
        public Transform ThermalMarkerTransform => thermalMarker ? thermalMarker.transform : null;
        public Transform ThermalCoverControl => field && field.isActiveAndEnabled
            ? field.CoverTarget : thermalButton ? thermalButton.transform : null;
        public Transform SolarGroupTransform => solarGroup;
        public Transform ThermalGroupTransform => thermalGroup;
        public Transform ArmTourControl => armTourButton ? armTourButton.transform : null;
        public Transform SolarAControl => solarAButton ? solarAButton.transform : null;
        public Transform SolarBControl => solarBButton ? solarBButton.transform : null;
        public Transform ThermalControl => thermalControl ? thermalControl.transform : null;
        public Transform ReturnContinueControl => continueButton ? continueButton.transform : null;
        public Transform ReturnNowControl => returnButton ? returnButton.transform : null;

        public bool TryDock()
        {
            OnDockActivate();
            return armState != ArmState.Idle;
        }

        public void SelectSolarA() => OnSolarA();
        public void SelectSolarB() => OnSolarB();
        public void ToggleThermal() => OnThermalActivate();
        public void ToggleTour() => OnTourActivate();

        public bool TryShowEarlyReturnPrompt()
        {
            if (airlock == null || !outside || inspect == null) return false;
            if (inspect.CompletedCount >= 3) return false;
            ShowReturnPrompt(inspect.CompletedCount);
            return true;
        }

        public void ContinueInspection() => OnContinueInspection();
        public void ReturnNow() => OnReturnNow();

        public string ArmStatus => armState == ArmState.Locked ? "脚限位已锁止"
            : armState == ArmState.Aligning ? "对中标线中" : "待停靠";
        public string SolarStatus => solarState == SolarState.StableA ? "A 路稳定"
            : solarState == SolarState.ReadingA ? "A 路读取中"
            : solarState == SolarState.RejectedB ? "B 路不匹配"
            : mission && mission.Shift.Running && array && !array.MeetsLoad ? "调角 "+array.Reading+" W"
            : "A 路待复核";
        public string ThermalStatus => thermalState == ThermalState.Done ? "隔热盖已复位"
            : thermalState == ThermalState.Open ? (mission.Shift.TemperatureSafe?"合盖锁止":"调节百叶")
            : thermalState == ThermalState.Latching ? "锁扣合回中"
            : "隔热盖待检查";

        void Awake()
        {
            playerRig = GameObject.Find("VR_Player_Rig")?.transform;
            head = Camera.main != null ? Camera.main.transform : null;
        }

        public void Install()
        {
            inspect = FindObjectOfType<EVAInspectController>();
            airlock = FindObjectOfType<EVAAirlockSequence>();
            arm = FindObjectOfType<EVARoboticArmRide>();
            wrist = FindObjectOfType<EVAWristAndHelmetHUD>();
            locomotion = FindObjectOfType<EVASpaceLocomotion>();
            mission = StationMissionManager.Instance;
            desktop = FindObjectOfType<EVADesktopPreviewController>();
            xr = FindObjectOfType<XRInteractionManager>();
            if (playerRig == null) playerRig = GameObject.Find("VR_Player_Rig")?.transform;
            if (head == null && Camera.main != null) head = Camera.main.transform;

            if (inspect == null || airlock == null || arm == null || xr == null)
            {
                Debug.LogWarning("[Stage4] 缺少 EVA 巡检/气闸/机械臂/XR 管理器，阶段四降级。");
                enabled = false;
                return;
            }

            var cps = inspect.Checkpoints;
            if (cps == null || cps.Length < 3)
            {
                Debug.LogWarning("[Stage4] 巡检点不足 3 个，阶段四降级。");
                enabled = false;
                return;
            }
            armRoot = cps[0].targetTransform;
            solarRoot = cps[1].targetTransform;
            thermalRoot = cps[2].targetTransform;
            for(Transform p=solarRoot;p;p=p.parent) if(p.name=="SpaceStation_Exterior") exteriorRoot=p;
            if(!exteriorRoot) exteriorRoot=GameObject.Find("SpaceStation_Exterior")?.transform;

            controlsRoot = new GameObject("Stage4_EVA_Controls").transform;
            controlsRoot.SetParent(exteriorRoot != null ? exteriorRoot : transform, false);

            DisableLegacySolarPort(cps[1]);
            BuildArmControls(cps[0]);
            BuildSolarControls(cps[1]);
            BuildThermalControls(cps[2]);
            if (array)
            {
                var truss=controlsRoot.gameObject.AddComponent<OrbitTruss>();
                truss.Install(armRoot);
                OrbitField.Foot(armDockGroup,armRoot);
                Freight=controlsRoot.gameObject.AddComponent<OrbitPayload>();
                Freight.Install(this,mission,arm,truss);
                OrbitField.Support(solarGroup,solarRoot,Vector3.forward*(.376f*(1-OrbitArray.Scale)));
                field=thermalGroup.gameObject.AddComponent<OrbitField>();
                field.Install(this,mission,thermalRoot);
                cool=MakeVentKey(1);
                conserve=MakeVentKey(0);
                thermalHelp=MakeThermalHelpKey();
            }
            BuildReturnControls();

            if (mission != null) mission.OnMissionResetEvent.AddListener(ResetStage);
            if (airlock != null) airlock.SetNormalReturnGate(TryRequestNormalReturn, this);
            if (wrist != null) wrist.SetStage4(this);
            suit=FindObjectOfType<EVASuitController>();
            var chest=playerRig?playerRig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="EVA_FP_ChestDCM_Root")?.gameObject:null;
            if (chest != null) { fpChestRenderers = chest.GetComponentsInChildren<Renderer>(true); fpChestOriginalEnabled = new bool[fpChestRenderers.Length]; for (int i = 0; i < fpChestRenderers.Length; i++) fpChestOriginalEnabled[i] = fpChestRenderers[i] != null && fpChestRenderers[i].enabled; }
            inspect.CompletionGate = CanComplete;
            airlock.AirlockStateChanged += OnAirlockStateChanged;

            // Default state: no checkpoint is complete; the old scene may have saved none, but make it explicit.
            for (int i = 0; i < cps.Length; i++)
                if (cps[i] != null && cps[i].completed && inspect.CompletedCount == 0) cps[i].completed = false;
            ResetVisualState();
        }

        // ------------------------------------------------------------ arm
        void BuildArmControls(EVAInspectController.Checkpoint cp)
        {
            if (armRoot == null) return;
            Vector3 toStation = (Vector3.zero - armRoot.position);
            if (toStation.sqrMagnitude < .01f) toStation = Vector3.forward;
            toStation.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toStation).normalized;
            float footExtent = .35f;
            foreach (var c in armRoot.GetComponentsInChildren<Collider>())
            {
                float projection = Vector3.Dot(c.bounds.center - armRoot.position, toStation) + c.bounds.extents.magnitude;
                footExtent = Mathf.Max(footExtent, projection);
            }
            Vector3 dockPos = armRoot.position - toStation * (footExtent + .56f) + Vector3.up * .47f;
            Quaternion face = Quaternion.LookRotation(-toStation, Vector3.up);

            armDockGroup = new GameObject("Stage4_ArmDockGroup").transform;
            armDockGroup.SetParent(controlsRoot, false);
            armDockGroup.SetPositionAndRotation(dockPos, face);
            MakePlate("Stage4_ArmDockPanel", dockPos + face * Vector3.up * .046f, face, new Vector3(.54f, .32f, .025f), new Color(.08f, .13f, .16f), armDockGroup);
            var anchorGo = new GameObject("Stage4_ArmDockAnchor");
            anchorGo.transform.SetParent(controlsRoot, false);
            Vector3 fixedAnchorPos = armRoot.position - toStation * (footExtent + .34f) + Vector3.up * .28f;
            // Use a level footprint for docking. The sloped arm axis otherwise turns eye
            // height into a fore/aft alignment error even directly above the foot plate.
            anchorGo.transform.SetPositionAndRotation(fixedAnchorPos,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(-toStation, Vector3.up), Vector3.up));
            armDockAnchor = anchorGo.transform;
            armDockButton = MakeButton("Stage4_ArmDockButton", dockPos + face * Vector3.forward * .032f,
                face, OrbitField.DockKeyHitSize, new Color(.18f, .32f, .38f), OnDockActivate, "停靠锁止", armDockGroup, .32f, .08f, 26f, OrbitTraverse.AssistedReach);
            armDockText = MakeLabel("Stage4_ArmDockText", dockPos + face * Vector3.forward * .02f + face * Vector3.up * .151f, face, .58f, .10f, "脚限位器 · 待停靠", 28f, new Color(.85f, .95f, 1f), armDockGroup);
            armDockLamp = MakeLamp("Stage4_ArmDockLamp", dockPos + face * Vector3.forward * .032f - right * .207f, face, Amber, .028f, .028f, armDockGroup);
            armAlignTarget = MakeLamp("Stage4_ArmAlignTarget", dockPos + face * Vector3.forward * .027f + face * Vector3.up * .112f, face, Green, .012f, .055f, armDockGroup);
            armAlignPlayer = MakeLamp("Stage4_ArmAlignPlayer", dockPos + face * Vector3.forward * .027f + face * Vector3.up * .112f, face, Amber, .012f, .055f, armDockGroup);

            dockLabel = armDockGroup.Find("Stage4_ArmDockButton_Label");
            Vector3 tourPos = armDockButton.transform.position;
            armTourButton = MakeButton("Stage4_ArmTourButton", tourPos, face, OrbitField.DockKeyHitSize, new Color(.18f, .30f, .34f), OnTourActivate, null, armDockGroup);
            armTourText = MakeLabel("Stage4_ArmTourText", tourPos + face * Vector3.forward * .017f, face, .37f, .08f, "观景一圈，返回此处", 29f, new Color(.8f, .93f, 1f), armDockGroup);
            armTourButton.gameObject.SetActive(false);
            armTourText.transform.parent.gameObject.SetActive(false);
        }

        void OnDockActivate()
        {
            if (!CanOperate() || armState != ArmState.Idle) return;
            float dist = head != null && armDockButton != null ? Vector3.Distance(head.position, armDockButton.transform.position) : 99f;
            if (dist > 1.5f)
            {
                // B4-03: VR primary trigger or ray click on the dock panel from 08 rail triggers hand-over without F.
                if (OrbitTraverse.Current && OrbitTraverse.Current.NearDockRail && !(locomotion && locomotion.IsClimbing))
                {
                    OrbitTraverse.Current.ApproachDock();
                    return;
                }
                FlashArmLamp(Amber, .35f);
                return;
            }
            armState = ArmState.Aligning;
            armAlignStart = Time.time;
            if (armDockText) armDockText.text = "脚限位器 · 对中";
            if (armDockLamp) armDockLamp.sharedMaterial = MakeMat(Amber, 1.4f);
            if (wrist) wrist.RefreshAllUI();
        }

        void UpdateArmAlignment()
        {
            if (armState != ArmState.Aligning || head == null || armDockAnchor == null) return;
            var dockT = armDockAnchor;
            float dist = Vector3.Distance(head.position, dockT.position);
            Vector3 lateral = dockT.InverseTransformPoint(head.position);
            float offset = new Vector2(lateral.x, lateral.z).magnitude;
            bool aligned = dist <= 1.5f && offset <= .60f;

            if (armAlignPlayer)
            {
                armAlignPlayer.sharedMaterial = MakeMat(aligned ? Green : Amber, 1.3f);
                float error = aligned ? 0f : Mathf.Clamp((offset - .60f) * .4f + .03f, .03f, .20f);
                armAlignPlayer.transform.localPosition = new Vector3(Mathf.Sign(lateral.x) * error, .112f, .042f);
            }
            if (!aligned)
            {
                armAlignStart = Time.time;
                if (armDockText) armDockText.text = dist > 1.5f ? "脚限位器 · 距离过远" : "脚限位器 · 未对齐";
                return;
            }
            if (armDockText) armDockText.text = "脚限位器 · 标线对齐";
            if (Time.time - armAlignStart >= 1.0f)
            {
                if (!CanOperate())
                {
                    armState = ArmState.Idle;
                    if (armDockText) armDockText.text = "停靠中断";
                    if (armDockLamp) armDockLamp.sharedMaterial = MakeMat(Amber, 1.2f);
                    return;
                }
                armState = ArmState.Locked;
                if (armDockText) armDockText.text = "脚限位器 · 已锁止";
                if (armDockLamp) armDockLamp.sharedMaterial = MakeMat(Green, 1.6f);
                if (armAlignTarget) armAlignTarget.sharedMaterial = MakeMat(Green, 1.6f);
                if (armAlignPlayer) armAlignPlayer.sharedMaterial = MakeMat(Green, 1.6f);
                if (!Complete(0))
                {
                    armState = ArmState.Idle;
                    if (armDockText) armDockText.text = "停靠失败 · 请重试";
                    if (armDockLamp) armDockLamp.sharedMaterial = MakeMat(Amber, 1.2f);
                    if (armTourButton) armTourButton.gameObject.SetActive(false);
                    if (armTourText) armTourText.transform.parent.gameObject.SetActive(false);
                    if (wrist) wrist.RefreshAllUI();
                    return;
                }
                armDockButton.gameObject.SetActive(false);
                dockLabel.gameObject.SetActive(false);
                if (armTourButton) armTourButton.gameObject.SetActive(true);
                if (armTourText) armTourText.transform.parent.gameObject.SetActive(true);
                if (wrist) wrist.RefreshAllUI();
            }
        }

        void OnTourActivate()
        {
            if (arm == null) return;
            if (arm.IsRiding)
            {
                arm.AbortTourAndReturn();
                if (wrist) wrist.RefreshAllUI();
                return;
            }
            if (!CanOperate()) return;
            if (!ArmLocked)
            {
                FlashArmLamp(Amber, .35f);
                return;
            }
            if (playerRig == null) playerRig = GameObject.Find("VR_Player_Rig")?.transform;
            if (playerRig == null) return;
            arm.StartTour(playerRig);
            if (arm.IsRiding && armTourText) armTourText.text = "中止 · 返回此处";
            if (wrist) wrist.RefreshAllUI();
        }

        void FlashArmLamp(Color c, float seconds)
        {
            if (armDockLamp == null) return;
            armDockLamp.sharedMaterial = MakeMat(c, 1.5f);
            StartCoroutine(ResetLampLater(armDockLamp, seconds));
        }

        // ------------------------------------------------------------ solar
        void DisableLegacySolarPort(EVAInspectController.Checkpoint cp)
        {
            if (cp == null) return;
            if (cp.interactable != null)
            {
                cp.interactable.enabled = false;
                foreach (var c in cp.interactable.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
        }

        void BuildSolarControls(EVAInspectController.Checkpoint cp)
        {
            if (solarRoot == null) return;
            Vector3 toStation = Vector3.zero - solarRoot.position;
            if (toStation.sqrMagnitude < .01f) toStation = Vector3.forward;
            toStation.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toStation).normalized;
            Quaternion face = Quaternion.LookRotation(-toStation, Vector3.up);
            solarGroup = new GameObject("Stage4_SolarGroup").transform;
            solarGroup.SetParent(controlsRoot, false);
            // Pivot through the console, so aiming never orbits the switches around the gimbal.
            Vector3 basePos = solarRoot.position + new Vector3(.51f,1.05f,-.18f);
            face=Quaternion.LookRotation(new Vector3(-.18f,.57f,-.58f),Vector3.up);
            solarGroup.SetPositionAndRotation(basePos, face);
            array=solarGroup.gameObject.AddComponent<OrbitArray>();
            array.Install(this,mission,solarGroup,solarRoot);
            solarStatusText=array.Status;

            XRSimpleInteractable Control(int key,string id,Action action)
            {
                var pos=solarGroup.TransformPoint(OrbitArray.ButtonLocation(key)+Vector3.forward*(.016f*OrbitArray.Scale));
                var hit=MakeButton("Stage4_Solar_"+id,pos,face,new Vector3(.198f,.137f,.045f)*OrbitArray.Scale,
                                   Off,action,null,solarGroup);
                hit.GetComponent<Renderer>().enabled=false;
                array.Connect(key,hit.transform);
                return hit;
            }
            decrease=Control(0,"Minus",()=>TurnSolar(-1));
            increase=Control(1,"Plus",()=>TurnSolar(1));
            solarAButton=Control(2,"A",OnSolarA);
            solarBButton=Control(3,"B",OnSolarB);
        }

        bool InSolarReach() => head && solarGroup &&
            Vector3.Distance(head.position,solarGroup.position) <= 1.55f;

        public void TurnSolar(int direction)
        {
            if (!CanOperate() || !InSolarReach() || SolarStable || SolarReading || direction==0) return;
            array.Touch(direction<0?0:1);
            solarState=SolarState.Waiting;
            mission.Shift.TurnWing(direction);
            if(wrist) wrist.RefreshAllUI();
        }

        void OnSolarA()
        {
            if (!CanOperate() || !InSolarReach() || SolarStable || SolarReading) return;
            array.Touch(2);
            if (!array.MeetsLoad)
            {
                solarState=SolarState.Waiting;
                if(!mission.Shift.Tracking) mission.Shift.VerifySolar();
                DawnAudio.PlayAt("warn",solarGroup.position,.3f,.92f);
                if(wrist) wrist.RefreshAllUI();
                return;
            }
            solarState = SolarState.ReadingA;
            solarReadStart = Time.time;
            if (wrist) wrist.RefreshAllUI();
        }

        void OnSolarB()
        {
            if (!CanOperate() || !InSolarReach() || SolarStable) return;
            array.Touch(3);
            solarState = SolarState.RejectedB;
            solarReadStart = -1f;
            DawnAudio.PlayAt("warn",solarGroup.position,.3f,.84f);
            if (wrist) wrist.RefreshAllUI();
        }

        void UpdateControlGroups()
        {
            if (head == null) return;

            // Keep distant exterior consoles statically bolted on the station hull (no distant sunflower-billboarding).
            // Within close EVA working range (< 3.2m), keep them dead-level toward the astronaut while strictly
            // stripping out VR head-roll (euler.z = 0) to prevent overhead gimbal tilt and VR roll nausea.
            const float activeRangeSq = 10.24f;
            if (solarGroup != null)
            {
                var d = head.position - solarGroup.position;
                if (d.sqrMagnitude > 0.01f && d.sqrMagnitude < activeRangeSq)
                    solarGroup.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            if (armDockGroup != null)
            {
                var d = head.position - armDockGroup.position;
                if (d.sqrMagnitude > 0.01f && d.sqrMagnitude < activeRangeSq)
                {
                    // Keep the panel level for horizontal approaches; when directly below/above
                    // the panel, World Up is near-collinear with d and flips 180° on tiny drift,
                    // so project the camera's up vector onto the panel plane instead.
                    Vector3 dn = d.normalized;
                    Vector3 refUp = Mathf.Abs(Vector3.Dot(dn, Vector3.up)) > 0.75f ? head.up : Vector3.up;
                    Vector3 up = Vector3.ProjectOnPlane(refUp, dn);
                    if (up.sqrMagnitude < .0025f)
                        up = Vector3.Cross(dn, armDockGroup.right);
                    armDockGroup.rotation = Quaternion.LookRotation(dn, up);
                }
            }
            if (thermalGroup != null)
            {
                var d = head.position - thermalGroup.position;
                if (d.sqrMagnitude > 0.01f && d.sqrMagnitude < activeRangeSq)
                {
                    thermalGroup.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
                }
            }
        }

        void UpdateSolarRead()
        {
            if (!SolarReading) return;
            if (!CanOperate() || !InSolarReach() || !array.MeetsLoad)
            {
                solarState = SolarState.Waiting;
                solarReadStart = -1f;
                if(wrist) wrist.RefreshAllUI();
                return;
            }
            if (Time.time - solarReadStart < 1.4f) return;
            if(!mission.Shift.VerifySolar())
            {
                solarState=SolarState.Waiting;
                return;
            }
            solarState = SolarState.StableA;
            if(!Complete(1)) solarState=SolarState.Waiting;
            else DawnAudio.PlayAt("relay",solarGroup.position,.48f);
            if (wrist) wrist.RefreshAllUI();
        }

        // ------------------------------------------------------------ thermal
        void BuildThermalControls(EVAInspectController.Checkpoint cp)
        {
            if (thermalRoot == null) return;
            thermalClosed = thermalRoot.localRotation;
            thermalClosedPos = thermalRoot.position;
            thermalButton = cp.interactable;
            if (thermalButton != null)
            {
                ReachGate.EnsureOn(thermalButton, 1.65f);
                thermalButton.activated.AddListener(_ => OnThermalActivate());
            }

            thermalGroup = new GameObject("Stage4_ThermalGroup").transform;
            thermalGroup.SetParent(controlsRoot, false);
            Quaternion face=Quaternion.LookRotation(new Vector3(.65f,.52f,.09f),Vector3.up);
            thermalGroup.SetPositionAndRotation(new Vector3(-2.07f,3.50f,.47f), face);
            Vector3 upF = face * Vector3.up;
            Vector3 panelPos = thermalGroup.position;
            MakeLabel("Stage4_Thermal_Title", panelPos + upF * .15f, face, .54f, .09f, "穹顶隔热盖", 28f, new Color(.8f, .94f, 1f), thermalGroup);
            thermalStatusText = MakeLabel("Stage4_Thermal_Status", panelPos + upF * .05f, face, .54f, .08f, "待打开", 25f, new Color(.7f, .9f, 1f), thermalGroup);
            thermalLamp = MakeLamp("Stage4_Thermal_Lamp", panelPos + upF * .05f + face * Vector3.right * .205f, face, Amber, .032f, .032f, thermalGroup);
            MakePlate("Stage4_ThermalBracket", panelPos + upF * .02f - face * Vector3.forward * .04f, face,
                new Vector3(.50f, .38f, .02f), new Color(.06f, .10f, .13f), thermalGroup);
            Vector3 controlPos = thermalGroup.TransformPoint(OrbitField.Switch);
            thermalControl = MakeButton("Stage4_Thermal_Control", controlPos, face, new Vector3(.188f, .086f, .028f),
                new Color(.22f, .18f, .12f), OnThermalActivate, "打开盖板", thermalGroup, .28f, .08f, 26f);

            thermalAction = thermalGroup.Find("Stage4_Thermal_Control_Label").GetComponentInChildren<TMP_Text>(true);
            thermalMarker = MakePlate("Stage4_Thermal_Marker", panelPos + face * Vector3.right * .34f,
                face, new Vector3(.18f, .16f, .015f), Green, thermalGroup).gameObject;
            thermalMarker.SetActive(false);
            thermalMarkLabel = MakeLabel("Stage4_Thermal_MarkLabel", panelPos + face * Vector3.right * .34f + face * Vector3.forward * .012f,
                face, .18f, .08f, "检查标记", 28f, Color.black, thermalGroup);
            if (thermalMarkLabel) thermalMarkLabel.gameObject.SetActive(false);
        }

        XRSimpleInteractable MakeVentKey(int i)
        {
            var group=thermalGroup;
            var key=MakeButton(i==0?"Stage4_Louvers_Shut":"Stage4_Louvers_Open",
                group.TransformPoint(OrbitField.Pad(i)),group.rotation,
                new Vector3(.118f,.084f,.028f),Off,()=>AdjustLouvers(i==1),null,group);
            key.GetComponent<MeshRenderer>().enabled=false;
            field.Connect(i,key.transform);
            return key;
        }

        XRSimpleInteractable MakeThermalHelpKey()
        {
            var group=thermalGroup;
            var key=MakeButton("Stage4_Thermal_Help",
                group.TransformPoint(OrbitField.HelpPad),group.rotation,
                new Vector3(.092f,.046f,.028f),Off,RequestThermalHelp,null,group);
            key.GetComponent<MeshRenderer>().enabled=false;
            field.ConnectHelp(key.transform);
            return key;
        }

        public void RequestThermalHelp()
        {
            if(!CanOperate() || thermalState!=ThermalState.Open || !field || !field.Opened) return;
            mission.Shift.RequestHelp(4);
            DawnAudio.PlayAt("beep",thermalGroup.position,.24f,1.12f);
        }

        public bool AdjustLouvers(bool open)
        {
            if (!CanOperate() || thermalState!=ThermalState.Open || !field || !field.Opened) return false;
            if(!mission.Shift.TryLouvers(open))
            {
                if(!mission.Shift.TemperatureSafe)
                {
                    field.Interlock(true);
                    DawnAudio.PlayAt("warn",thermalGroup.position,.28f,.92f);
                }
                return false;
            }
            field.ClearInterlock();
            DawnAudio.PlayAt("relay",thermalGroup.position,.32f,open?.89f:1.1f);
            return true;
        }

        TMP_Text thermalAction;
        void OnThermalActivate()
        {
            if (!CanOperate()) return;
            if (thermalState == ThermalState.Done || thermalState == ThermalState.Latching) return;
            if (thermalState == ThermalState.Closed)
            {
                thermalState = ThermalState.Open;
                thermalAction.text = "合盖锁止";
                thermalRoot.localRotation = thermalClosed;
                DawnAudio.PlayAt("relay",thermalGroup.position,.34f);
                thermalRoot.position = thermalClosedPos;
                if (thermalMarker) thermalMarker.SetActive(true);
                if (thermalMarkLabel) thermalMarkLabel.gameObject.SetActive(true);
                if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Amber, 1.4f);
                if (thermalStatusText) thermalStatusText.text = "散热器展开中";
                return;
            }
            if(!mission.Shift.TemperatureSafe || !field || !field.Opened || !field.Settled)
            {
                if(field) field.Interlock();
                DawnAudio.PlayAt("warn",thermalGroup.position,.28f,.92f);
                return;
            }
            DawnAudio.PlayAt("relay",thermalGroup.position,.37f);
            // The cover must latch after a successful heat exchange measurement.
            thermalState = ThermalState.Latching;
            thermalAction.text = "锁止中";
            thermalLatchAt = Time.time;
            thermalRoot.localRotation = thermalClosed;
            thermalRoot.position = thermalClosedPos;
            if (thermalMarker) thermalMarker.SetActive(false);
            if (thermalMarkLabel) thermalMarkLabel.gameObject.SetActive(false);
            if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Amber, 1.2f);
            if (thermalStatusText) thermalStatusText.text = "锁扣合回中";
        }

        void UpdateThermalLatch()
        {
            if (thermalState != ThermalState.Latching) return;
            if (Time.time - thermalLatchAt < .55f || field && !field.Seated) return;
            if (!CanOperate())
            {
                thermalState = ThermalState.Closed;
                if (thermalAction) thermalAction.text = "打开盖板";
                if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Amber, 1.2f);
                if (thermalStatusText) thermalStatusText.text = "锁止中断 · 请重试";
                return;
            }
            thermalState = ThermalState.Done;
            thermalAction.text = "已锁止";
            if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Green, 1.6f);
            if (thermalStatusText) thermalStatusText.text = "隔热盖已复位";
            if (!mission.Shift.ConfirmThermal() || !Complete(2))
            {
                thermalState = ThermalState.Closed;
                if (thermalAction) thermalAction.text = "打开盖板";
                if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Amber, 1.2f);
                if (thermalStatusText) thermalStatusText.text = "锁扣已合回 · 暂未入账，请重试";
            }
            if (wrist) wrist.RefreshAllUI();
        }

        // ------------------------------------------------------------ return prompt
        void BuildReturnControls()
        {
            var rail = FindObjectsOfType<EVAHandrail>(true).FirstOrDefault(h => h != null && h.Role == EVAHandrailRole.AirlockReturn);
            returnRoot = rail != null ? rail.AnchorTransform : null;
            if (returnRoot == null) returnRoot = transform;

            Vector3 toStation = Vector3.zero - returnRoot.position;
            if (toStation.sqrMagnitude < .01f) toStation = Vector3.forward;
            toStation.Normalize();
            Quaternion face = Quaternion.LookRotation(-toStation, Vector3.up);
            Vector3 panelPos = returnRoot.position + toStation * .35f + Vector3.up * .22f;

            returnHighlight = MakeLamp("Stage4_ReturnHighlight", returnRoot.position + Vector3.up * .35f, face, Off).gameObject;
            returnPrompt = new GameObject("Stage4_ReturnPrompt");
            returnPrompt.transform.SetParent(controlsRoot, false);
            returnPrompt.transform.SetPositionAndRotation(panelPos, face);
            var bg = MakePlate("Bg", panelPos, face, new Vector3(.64f, .36f, .02f), new Color(.03f, .07f, .09f), returnPrompt.transform);
            bg.localPosition = Vector3.zero;
            bg.localRotation = Quaternion.identity;
            var titleT = MakeLabel("Title", panelPos, face, .60f, .10f, "提前返航", 29f, new Color(1f, .92f, .65f), returnPrompt.transform, false);
            var titleCanvas = titleT.transform.parent;
            titleCanvas.localPosition = new Vector3(0f, .11f, .025f);
            returnBodyText = MakeLabel("Body", panelPos, face, .60f, .08f, "舱外核查未完成", 24f, new Color(.85f, .95f, 1f), returnPrompt.transform, false);
            var bodyCanvas = returnBodyText.transform.parent;
            bodyCanvas.localPosition = new Vector3(0f, .035f, .025f);
            continueButton = MakeButton("Stage4_ContinueButton", panelPos, face,
                new Vector3(.26f, .09f, .02f), new Color(.15f, .30f, .34f), OnContinueInspection, "继续检查", returnPrompt.transform, .24f, .07f, 24f);
            continueButton.transform.localPosition = new Vector3(.18f, -.08f, .025f);
            continueButton.transform.localRotation = Quaternion.identity;
            returnButton = MakeButton("Stage4_ReturnNowButton", panelPos, face,
                new Vector3(.26f, .09f, .02f), new Color(.36f, .18f, .12f), OnReturnNow, "现在返舱", returnPrompt.transform, .24f, .07f, 24f);
            returnButton.transform.localPosition = new Vector3(-.18f, -.08f, .025f);
            returnButton.transform.localRotation = Quaternion.identity;
            foreach (var t in returnPrompt.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t == null) continue;
                var c = t.transform.parent;
                if (c == null) continue;
                if (t.text.Contains("继续检查"))
                {
                    c.localPosition = new Vector3(.18f, -.08f, .045f);
                    c.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
                else if (t.text.Contains("现在返舱"))
                {
                    c.localPosition = new Vector3(-.18f, -.08f, .045f);
                    c.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
            }
            continueButton.gameObject.SetActive(false);
            returnButton.gameObject.SetActive(false);
            returnPrompt.SetActive(false);
        }

        bool TryRequestNormalReturn()
        {
            if (airlock == null) return true;
            if (!outside) return true;
            int done = inspect != null ? inspect.CompletedCount : 0;
            if (done >= 3) return true;
            ShowReturnPrompt(done);
            return false;
        }

        void ShowReturnPrompt(int done)
        {
            if (returnPrompt == null || promptOpen || OrbitMenu.Blocked || airlock.ReturningToPort) return;
            if (!UnityEngine.XR.XRSettings.isDeviceActive)
            {
                var desktop = FindObjectOfType<EVADesktopPreviewController>();
                if (desktop && desktop.IsDesktopPreviewActive)
                {
                    if (desktop.IsCursorLocked) desktop.ReleaseMenuCursor();
                    if (desktop.WristUp) desktop.SetWristRaised(false);
                }
            }
            SetFirstPersonChestVisible(false);
            promptOpen = true;
            if (head != null)
            {
                bool desktopConfirm = !UnityEngine.XR.XRSettings.isDeviceActive;
                float promptDistance = desktopConfirm ? .25f : .55f;
                float promptScale = desktopConfirm ? .45f : 1f;
                Vector3 front = head.position + head.forward * promptDistance - head.up * .05f * promptScale;
                returnPrompt.transform.SetPositionAndRotation(front,
                    Quaternion.LookRotation(head.position - front, head.up));
                returnPrompt.transform.localScale = Vector3.one * promptScale;
            }
            returnPrompt.SetActive(true);
            continueButton.gameObject.SetActive(true);
            returnButton.gameObject.SetActive(true);
            if (returnBodyText) returnBodyText.text = "还剩 " + (3 - done) + " 项，是否现在返舱？";
            if (wrist) wrist.RefreshAllUI();
        }

        void OnContinueInspection()
        {
            SetFirstPersonChestVisible(true);
            promptOpen = false;
            if (returnPrompt) returnPrompt.SetActive(false);
            if (wrist) wrist.RefreshAllUI();
        }

        void OnReturnNow()
        {
            if (!promptOpen || !airlock || !airlock.BeginConfirmedReturn()) return;
            OnContinueInspection();
        }

        public bool RequestNormalReturn() => airlock && airlock.RequestNormalReturn();

        public void ToggleTourFromShortcut()
        {
            if (arm == null) return;
            if (arm.IsRiding) { arm.AbortTourAndReturn(); return; }
            if (!CanOperate()) return;
            if (ArmLocked)
            {
                if (playerRig == null) playerRig = GameObject.Find("VR_Player_Rig")?.transform;
                if (playerRig != null) arm.StartTour(playerRig);
            }
        }

        // ------------------------------------------------------------ shared
        void SetFirstPersonChestVisible(bool visible)
        {
            if (fpChestRenderers == null) return;
            // A bolted display is part of the new suit. Only hide the old head-relative one.
            if (suit != null && suit.UsesSuitHarness) visible = true;
            if (fpChestHidden == !visible) return;
            fpChestHidden = !visible;
            for (int i = 0; i < fpChestRenderers.Length; i++)
                if (fpChestRenderers[i] != null)
                    fpChestRenderers[i].enabled = visible && (fpChestOriginalEnabled == null || i>=fpChestOriginalEnabled.Length || fpChestOriginalEnabled[i]);
        }

        bool Complete(int index)
        {
            if (inspect == null) return false;
            return inspect.CompleteCheckpoint(index);
        }

        void Update()
        {
            if (!outside || OrbitMenu.Blocked) return;
            UpdateControlGroups();
            if(head && armDockGroup && !UnityEngine.XR.XRSettings.isDeviceActive)
                SetFirstPersonChestVisible(!promptOpen && (head.position-armDockGroup.position).sqrMagnitude>3.6f);
            UpdateArmAlignment();
            UpdateSolarRead();
            UpdateThermalLatch();
            if (promptOpen && returnPrompt != null && head != null)
            {
                bool desktopConfirm = !UnityEngine.XR.XRSettings.isDeviceActive;
                float promptDistance = desktopConfirm ? .25f : .55f;
                float promptScale = desktopConfirm ? .45f : 1f;
                Vector3 front = head.position + head.forward * promptDistance - head.up * .05f * promptScale;
                returnPrompt.transform.SetPositionAndRotation(front,
                    Quaternion.LookRotation(head.position - front, head.up));
                returnPrompt.transform.localScale = Vector3.one * promptScale;
            }
            if (returnHighlight)
            {
                bool ready = inspect != null && inspect.CompletedCount >= 3;
                returnHighlight.GetComponent<Renderer>().sharedMaterial = MakeMat(ready ? Green : Off, ready ? 1.6f : 0f);
            }
            if (armTourText && arm != null)
                armTourText.text = arm.Docking ? "减速回程" : arm.IsRiding ? "中止 · 返回此处" : Freight && Freight.Busy ? "运货中 · 暂停登乘" : "观景一圈，返回此处";
        }

        public void ResetStage()
        {
            StopAllCoroutines();
            armState = ArmState.Idle;
            armAlignStart = -1f;
            solarState = SolarState.Waiting;
            solarReadStart = -1f;
            thermalState = ThermalState.Closed;
            if (thermalAction) thermalAction.text = "打开盖板";
            thermalLatchAt = -1f;
            if(field) field.ResetForShift();
            if(Freight) Freight.ResetForShift();
            promptOpen = false;
            SetFirstPersonChestVisible(true);
            returnInProgress = false;
            resetAt = Time.time;
            if (thermalRoot != null)
            {
                thermalRoot.localRotation = thermalClosed;
                thermalRoot.position = thermalClosedPos;
            }
            if (thermalMarker) thermalMarker.SetActive(false);
            if (thermalMarkLabel) thermalMarkLabel.gameObject.SetActive(false);
            if (returnPrompt) returnPrompt.SetActive(false);
            if (armDockButton) armDockButton.gameObject.SetActive(true);
            if (dockLabel) dockLabel.gameObject.SetActive(true);
            if (armTourButton) armTourButton.gameObject.SetActive(false);
            if (armTourText) armTourText.transform.parent.gameObject.SetActive(false);
            ResetVisualState();
            if (wrist) wrist.RefreshAllUI();
        }

        void ResetVisualState()
        {
            if (armDockLamp) armDockLamp.sharedMaterial = MakeMat(Amber, 1.2f);
            if (armAlignTarget) armAlignTarget.sharedMaterial = MakeMat(Green, 1.2f);
            if (armAlignPlayer)
            {
                armAlignPlayer.sharedMaterial = MakeMat(Amber, 1.2f);
                armAlignPlayer.transform.localPosition = new Vector3(.17f, .112f, .042f);
            }
            if (armDockText) armDockText.text = "脚限位器 · 待停靠";
            if (solarStatusText) solarStatusText.text = "A 路待复核";
            if (thermalLamp) thermalLamp.sharedMaterial = MakeMat(Amber, 1.2f);
            if (thermalStatusText) thermalStatusText.text = "待打开";
            if (returnHighlight) returnHighlight.GetComponent<Renderer>().sharedMaterial = MakeMat(Off, 0f);
        }

        bool CanOperate()
        {
            if (inspect == null || airlock == null || mission == null) return false;
            if (!outside || airlock.IsStaffDemo) return false;
            if (airlock.CurrentState != EVAAirlockState.OutsideEVA) return false;
            if (!mission.FullPatrol || !mission.IsMissionRunning || mission.IsMissionComplete) return false;
            if (returnInProgress || promptOpen || airlock.ReturningToPort || OrbitMenu.Blocked || OrbitTraverse.HasControl) return false;
            if (arm != null && arm.IsRiding) return false;
            if (Time.time - resetAt < .5f) return false;
            return true;
        }

        bool CanComplete(int index)
        {
            if (!CanOperate()) return false;
            if (index == 0) return armState == ArmState.Locked;
            if (index == 1) return solarState == SolarState.StableA && mission.Shift.SolarVerified;
            if (index == 2) return thermalState == ThermalState.Done && mission.Shift.ThermalVerified;
            return false;
        }

        void OnAirlockStateChanged(EVAAirlockState state)
        {
            if (state == EVAAirlockState.OutsideEVA)
            {
                returnInProgress = false;
                return;
            }
            returnInProgress = true;
            if(Freight) Freight.Stow();
            promptOpen = false;
            SetFirstPersonChestVisible(true);
            if (returnPrompt) returnPrompt.SetActive(false);
            if (armState == ArmState.Aligning) armState = ArmState.Idle;
            if (solarState == SolarState.ReadingA) solarState = SolarState.Waiting;
            if (thermalState == ThermalState.Latching)
            {
                thermalState = ThermalState.Closed;
                if (thermalAction) thermalAction.text = "打开盖板";
            }
        }

        void OnDestroy()
        {
            if (mission != null) mission.OnMissionResetEvent.RemoveListener(ResetStage);
            if (airlock != null)
            {
                airlock.SetNormalReturnGate(null);
                airlock.AirlockStateChanged -= OnAirlockStateChanged;
            }
            if (inspect != null) inspect.CompletionGate = null;
            MatCache.Clear();
        }

        bool outside => airlock != null && airlock.IsOutside;

        // ------------------------------------------------------------ primitive helpers
        Transform MakePlate(string name, Vector3 pos, Quaternion rot, Vector3 size, Color color, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) col.enabled = false;
            go.GetComponent<Renderer>().sharedMaterial = MakeMat(color, 0f);
            return go.transform;
        }

        XRSimpleInteractable MakeButton(string name, Vector3 pos, Quaternion rot, Vector3 size, Color color, Action action, string label, Transform parent = null, float labelWidth = .30f, float labelHeight = .06f, float labelFont = 22f, float reachDistance = 1.65f)
        {
            var parentT = parent != null ? parent : controlsRoot;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parentT, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = MakeMat(color, .15f);
            var simple = go.AddComponent<XRSimpleInteractable>();
            simple.interactionManager = xr;
            simple.interactionLayers = -1;
            ReachGate.EnsureOn(simple, reachDistance);
            float lastFire = -1f;
            void Fire()
            {
                if (OrbitMenu.Blocked || Time.unscaledTime - lastFire < .3f) return;
                lastFire = Time.unscaledTime;
                action();
            }
            simple.selectEntered.AddListener(_ => Fire());
            simple.activated.AddListener(_ => Fire());
            if (!string.IsNullOrEmpty(label))
                MakeLabel(name + "_Label", pos + rot * Vector3.forward * .018f, rot, labelWidth, labelHeight, label, labelFont, new Color(.88f, .96f, 1f), parentT);
            return simple;
        }

        TMP_Text MakeLabel(string name, Vector3 pos, Quaternion rot, float widthMeters, float heightMeters, string text, float fontSize, Color color, Transform parent = null, bool billboard = false)
        {
            var parentT = parent != null ? parent : controlsRoot;
            var canvas = DawnFonts.WorldCanvas(parentT, pos, rot, widthMeters * 1000f, heightMeters * 1000f);
            canvas.name = name;
            var t = DawnFonts.Label(canvas.transform, "Text", widthMeters * 1000f - 10f, heightMeters * 1000f - 4f, fontSize);
            t.text = text;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            if (billboard) canvas.gameObject.AddComponent<Billboard>();
            else canvas.transform.rotation = rot * Quaternion.Euler(0f, 180f, 0f);
            return t;
        }

        Renderer MakeLamp(string name, Vector3 pos, Quaternion rot, Color color, float width = .028f, float height = .028f, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent != null ? parent : controlsRoot, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = new Vector3(width, height, width);
            var col = go.GetComponent<Collider>();
            if (col != null) col.enabled = false;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MakeMat(color, 1.2f);
            return r;
        }

        IEnumerator ResetLampLater(Renderer r, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (r != null) r.sharedMaterial = MakeMat(Amber, 1.2f);
        }

        static Material MakeMat(Color c, float emission)
        {
            var key = (c, emission);
            if (MatCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { color = c };
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
            }
            MatCache[key] = m;
            return m;
        }

        sealed class Billboard : MonoBehaviour
        {
            void LateUpdate()
            {
                var cam = Camera.main;
                if (cam == null) return;
                transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            }
        }
    }
}
