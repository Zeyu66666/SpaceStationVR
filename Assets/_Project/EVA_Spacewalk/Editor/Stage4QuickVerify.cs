using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA.EditorTools
{
    /// <summary>
    /// 阶段四快速真实路线回归：真实扶手/玩家移动/真实屏幕射线点击。
    /// 点击前先对齐视线并等待一帧，断言目标在屏幕内、面板正面朝向玩家、视线首个命中就是目标。
    /// </summary>
    [InitializeOnLoad]
    public static class Stage4QuickVerify
    {
        const string ArmedKey = "[S4Q] Armed";
        const string AutoQuitKey = "[S4Q] AutoQuit";
        const string PendingExitKey = "[S4Q] PendingExit";
        const string ExitCodeKey = "[S4Q] ExitCode";
        const string ResultName = "Stage4QuickResult.txt";
        const float TimeoutSeconds = 390f; // Three flights including 35 assisted pulls and two ladder descents.

        static IEnumerator active;
        static readonly Stack<IEnumerator> coroutineStack = new Stack<IEnumerator>();
        static double startRealtime;
        static int waitFrames;
        static float waitGameTime;
        static readonly StringBuilder report = new StringBuilder();
        static int passCount;
        static int failCount;
        static readonly StringBuilder route = new StringBuilder();
        static readonly List<string> shots = new List<string>();
        static float routeStart;

        static Camera cam;
        static Transform head;
        static Transform rig;
        static StationMissionManager mission;
        static EVAAirlockSequence airlock;
        static EVASuitController suit;
        static EVASpaceLocomotion loco;
        static EVASafetyTether tether;
        static EVAInspectController inspect;
        static EVAStage4Controller stage4;
        static EVADesktopPreviewController desktop;
        static EVAWristAndHelmetHUD wrist;
        static EVARoboticArmRide armRide;
        static XRInteractionManager xr;
        static HoloUIManager holo;
        static bool startedOnce;
        static Transform evaRootT;
        static StationMicroGravityPlayer micro;
        static bool lastClickOk;
        static bool lastRailSeated;
        static readonly MethodInfo ApplyProbeState = typeof(XRBaseController).GetMethod(
            "ApplyControllerState", BindingFlags.Instance | BindingFlags.NonPublic);
        static OrbitCrew crew;
        static string linkedOutput;
        static Action<bool,string> linkedCheck;

        // Play through the same controls in the very same mission as the indoor survey.
        // The editor pump normally interprets bare seconds. Translate them to game-time waits here.
        public static IEnumerator ContinueFlight(string folder,Action<bool,string> check)
        {
            report.Clear(); route.Clear(); shots.Clear();
            passCount=failCount=0;
            linkedOutput=folder;
            linkedCheck=check;
            var stack=new Stack<IEnumerator>();
            stack.Push(Run(true));
            try
            {
                while(stack.Count>0)
                {
                    var op=stack.Peek();
                    if(!op.MoveNext()){stack.Pop();continue;}
                    if(op.Current is IEnumerator nested) stack.Push(nested);
                    else if(op.Current is float delay) yield return new WaitForSeconds(delay);
                    else yield return op.Current;
                }
                File.WriteAllText(Path.Combine(folder,"exterior.txt"),report.ToString()+"\n"+route.ToString());
            }
            finally { linkedCheck=null; linkedOutput=null; }
        }


        static Stage4QuickVerify()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        [MenuItem("Tools/星穹巡检官/EVA出舱/⑥ 阶段四快测（真实扶手路线）", false, 60)]
        public static void Menu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            StartPlay(false);
        }

        public static void BatchRun() => StartPlay(true);

        static void StartPlay(bool autoQuit)
        {
            EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);
            SessionState.SetBool(ArmedKey, true);
            SessionState.SetBool(AutoQuitKey, autoQuit);
            SessionState.SetBool(PendingExitKey, false);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ArmedKey, false))
            {
                SessionState.SetBool(ArmedKey, false);
                coroutineStack.Clear();
                active = Run();
                startRealtime = EditorApplication.timeSinceStartup;
                waitFrames = 0;
                waitGameTime = -1f;
                EditorApplication.update -= Pump;
                EditorApplication.update += Pump;
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= Pump;
                active = null;
                coroutineStack.Clear();
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PendingExitKey, false))
            {
                TriggerPendingBatchExit();
            }
        }

        static void TriggerPendingBatchExit()
        {
            int code = SessionState.GetInt(ExitCodeKey, 0);
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool(PendingExitKey, false);
                EditorApplication.Exit(code);
            };
        }

        static void Pump()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Pump;
                active = null;
                coroutineStack.Clear();
                return;
            }
            if (EditorApplication.timeSinceStartup - startRealtime > TimeoutSeconds)
            {
                Publish("FAIL 超时 " + TimeoutSeconds + "s\n" + report + "\n" + route, 1);
                return;
            }
            if (waitFrames > 0) { waitFrames--; return; }
            if (waitGameTime >= 0f)
            {
                if (Time.time < waitGameTime) return;
                waitGameTime = -1f;
            }
            if (active == null) return;
            IEnumerator current = coroutineStack.Count > 0 ? coroutineStack.Peek() : active;
            if (current == null) return;
            bool hasNext;
            try { hasNext = current.MoveNext(); }
            catch (Exception ex) { Publish("FAIL 异常：" + ex + "\n" + report + "\n" + route, 1); return; }
            if (!hasNext)
            {
                if (coroutineStack.Count > 0) { coroutineStack.Pop(); return; }
                EditorApplication.update -= Pump;
                active = null;
                return;
            }
            object cur = current.Current;
            if (cur is IEnumerator nested) { coroutineStack.Push(nested); return; }
            if (cur is int f) waitFrames = Mathf.Max(0, f - 1);
            else if (cur is float sec) waitGameTime = Time.time + sec;
        }

        static void Publish(string result, int code)
        {
            EditorApplication.update -= Pump;
            active = null;
            coroutineStack.Clear();
            bool autoQuit = SessionState.GetBool(AutoQuitKey, false);
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(AutoQuitKey, false);

            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + ResultName));
            File.WriteAllText(path, result, new UTF8Encoding(false));
            Debug.Log("[Stage4Quick] " + result);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
                return;
            }

            SessionState.SetInt(ExitCodeKey, code);
            if (autoQuit)
            {
                SessionState.SetBool(PendingExitKey, true);
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                else TriggerPendingBatchExit();
                EditorApplication.delayCall += () =>
                {
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                    EditorApplication.delayCall += () => EditorApplication.Exit(code);
                };
                // 批测兜底：结果已落盘，不再依赖 PlayMode 退出事件。
                if (!Application.isBatchMode) return;
                EditorApplication.update += () =>
                {
                    if (Time.realtimeSinceStartup - startRealtime > TimeoutSeconds + 5f)
                        EditorApplication.Exit(code);
                };
            }
        }

        static void Check(bool cond, string label)
        {
            linkedCheck?.Invoke(cond,label);
            if (cond) passCount++;
            else failCount++;
            report.AppendLine((cond ? "PASS  " : "FAIL  ") + label);
        }

        static void Step(string label)
        {
            route.AppendLine($"[{Time.time - routeStart,6:F2}s] {label} pos={head?.position.ToString("F2")}");
        }

        static IEnumerator Run(bool linked=false)
        {
            yield return 2.5f;
            cam = Camera.main;
            head = cam ? cam.transform : null;
            var rigGo = GameObject.Find("VR_Player_Rig");
            rig = rigGo ? rigGo.transform : null;
            mission = StationMissionManager.Instance;
            var evaRoot = GameObject.Find("EVA_SystemRoot");
            evaRootT = evaRoot ? evaRoot.transform : null;
            if (evaRoot)
            {
                airlock = evaRoot.GetComponent<EVAAirlockSequence>();
                suit = evaRoot.GetComponent<EVASuitController>();
                loco = evaRoot.GetComponent<EVASpaceLocomotion>();
                tether = evaRoot.GetComponent<EVASafetyTether>();
                inspect = evaRoot.GetComponent<EVAInspectController>();
                wrist = evaRoot.GetComponent<EVAWristAndHelmetHUD>();
            }
            stage4 = UnityEngine.Object.FindObjectOfType<EVAStage4Controller>();
            desktop = UnityEngine.Object.FindObjectOfType<EVADesktopPreviewController>();
            xr = UnityEngine.Object.FindObjectOfType<XRInteractionManager>();
            Check(EVAInputProbe.RigWired(rig), "两侧手柄各有直接抓握、射线、界面输入和足够的射程");
            armRide = UnityEngine.Object.FindObjectOfType<EVARoboticArmRide>();
            holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            micro = UnityEngine.Object.FindObjectOfType<StationMicroGravityPlayer>();
            crew = UnityEngine.Object.FindObjectOfType<OrbitCrew>();
            Check(cam && head && rig && mission && airlock && suit && loco && tether && inspect && stage4 && desktop && xr && holo &&
                  micro && armRide && crew && OrbitTraverse.Current,
                "快测组件就绪");
            if (failCount > 0) { if(!linked) Finish(); yield break; }

            routeStart = Time.time;
            if(!linked) yield return PrepareEVA();
            else
            {
                Check(mission.Shift.FieldRecord && mission.IsAllFixed && airlock.IsOutside &&
                    suit.IsHelmetOn && tether.IsTetherActive && inspect.CompletedCount==0,"舱内记录与正式出舱状态连续");
                if(!airlock.IsOutside) yield break;
            }
            if (!airlock.IsOutside) { if (!linked) Finish(); yield break; }
            CaptureQuick("q01_hatch");
            Step("出舱，舱口");

            // 1) 金色扶手逐段换手。远处的扶手及旧脚限位不得传送玩家或记分。
            yield return ReachRail(8, true);
            var footRail = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .FirstOrDefault(r => r != null && r.Role == EVAHandrailRole.RoboticArmMount);
            if (footRail != null && footRail.Interactable != null)
            {
                yield return ClickTarget(footRail.Interactable.transform.position, "旧脚限位扶手",
                    ColliderName(footRail.Interactable), null);
                yield return .9f;
                Check(inspect.CompletedCount == 0, "旧脚限位扶手触发不刷分");
            }
            yield return TravelTo(stage4.ArmDockControl, "arm", !linked);
            Step("到达停靠面板正面");
            Check(inspect.CompletedCount == 0, "旧脚限位扶手/靠近不刷分");
            yield return Shot("q02_arm_before", stage4.ArmDockControl.position, "停靠面板");
            var dockText = FindText("Stage4_ArmDockText");
            CheckReadable(dockText, "q02 停靠标题");
            yield return CheckReadableVertical(dockText, "q02 停靠标题");
            yield return CheckDockInput();
            yield return 1.6f;
            Check(stage4.ArmLocked && inspect.IsCompleted(0), "标线对齐确认灯亮后锁止记功");
            yield return Shot("q03_arm_after", stage4.ArmDockControl.position, "停靠锁止");
            var dockText3 = FindText("Stage4_ArmDockText");
            CheckReadable(dockText3, "q03 停靠状态");
            yield return CheckReadableVertical(dockText3, "q03 停靠状态");

            // 巡游期间禁止延迟入账
            yield return ClickTarget(stage4.ArmTourControl.position, "屏幕点观景", "Stage4_ArmTourButton", null);
            yield return .4f;
            Check(armRide != null && armRide.IsRiding, "观景开始");
            // No input should be allowed to complete a station during the actual tour.
            yield return .3f;
            Check(!stage4.SolarReading && !stage4.SolarStable && !inspect.IsCompleted(1), "巡游期间不延迟入账");
            stage4.ToggleTourFromShortcut();
            yield return 1.0f;
            Check(armRide == null || !armRide.IsRiding, "观景中止回起点");
            Check(inspect.CompletedCount == 1, "巡游不刷其它点");

            // 2) 太阳翼：真实扶手 → 移动 → XR select/activate 一次 → 屏幕点 B/A
            yield return TravelTo(stage4.SolarAControl, "solar");
            Step("到达太阳翼扶手落点");
            var abCenter=stage4.SolarGroupTransform.position;
            yield return Shot("q04_solar_before", abCenter, "太阳翼 A/B");
            var b = stage4.SolarBControl ? stage4.SolarBControl.GetComponent<XRSimpleInteractable>() : null;
            var ray = EVAInputProbe.Ray(head, xr);
            yield return null;
            Check(ray && ray.isActiveAndEnabled && b, "模拟 XR 射线与 B 路接口就绪");
            if (ray && b)
            {
                ray.transform.rotation = Quaternion.LookRotation(b.transform.position - ray.transform.position, head.up);
                yield return .13f;
                Check(ray.TryGetCurrent3DRaycastHit(out var h) && h.collider && h.collider.transform == b.transform,
                    "模拟 XR 指向 B 路，首个命中 " + h.collider?.name);
                var gate = b.GetComponent<SpaceStationVR.Interaction.ReachGate>();
                Check(gate && gate.Process(ray,b), "模拟 XR 射线在 B 路触距内");
                xr.SelectEnter((IXRSelectInteractor)ray,(IXRSelectInteractable)b);
                yield return .15f;
                string s1 = stage4.SolarStatus;
                Check(s1.Contains("B 路"), "XR select 可操作 A/B 接口");
                b.activated.Invoke(new ActivateEventArgs());
                yield return .1f;
                Check(stage4.SolarStatus == s1, "同一次动作 select+activate 不连续开合/重复");
                if (b.isSelected) xr.SelectExit((IXRSelectInteractor)ray,(IXRSelectInteractable)b);
                yield return .2f;
            }
            UnityEngine.Object.Destroy(ray.gameObject);
            yield return ClickTarget(stage4.SolarBControl.position, "屏幕点 B 路",
                "Stage4_Solar_B", stage4.SolarBControl);
            yield return .4f;
            Check(!stage4.SolarStable && !inspect.IsCompleted(1), "错选 B 不记功可重试");
            yield return ClickTarget(stage4.SolarAControl.position,"功率不足先点 A","Stage4_Solar_A",stage4.SolarAControl);
            yield return .42f;
            Check(!stage4.SolarReading && !inspect.IsCompleted(1),"输出不足不能提前读回");
            var sim=mission.Shift;
            for(int turn=0;turn<7 && !sim.Tracking;turn++)
            {
                bool minus=sim.SolarAngle>0;
                var turnKey=minus?stage4.SolarMinusControl:stage4.SolarPlusControl;
                int old=sim.SolarWatts;
                yield return ClickTarget(turnKey.position,"调角 15°",turnKey.name,turnKey);
                yield return .39f;
                Check(sim.SolarWatts>old,"受光面积和发电功率一起增加");
            }
            Check(sim.Tracking && stage4.WingStill,"负载和回充均满足");
            yield return ClickTarget(stage4.SolarAControl.position, "屏幕点 A 路",
                "Stage4_Solar_A", stage4.SolarAControl);
            yield return 1.7f;
            Check(stage4.SolarStable && inspect.IsCompleted(1), "A 路读回稳定后记录");
            yield return Shot("q05_solar_after", abCenter, "太阳翼 A/B");

            // 3) 隔热盖：打开露标记，合回锁扣
            yield return TravelTo(stage4.ThermalControl, "thermal");
            Step("到达隔热盖扶手落点");
            yield return Shot("q06_thermal_before", stage4.ThermalGroupTransform.position + Vector3.up * .2f, "隔热盖");
            var openLock = stage4.ThermalCoverControl;
            Check(openLock && openLock == stage4.ThermalControl, "热控开盖和锁止共用可见按键");
            var oldThermalHit = stage4.ThermalTarget.GetComponent<Collider>();
            Check(!oldThermalHit || !oldThermalHit.enabled, "旧隔热盖不拦截可见键射线");
            Check(!stage4.ThermalHelpControl.gameObject.activeInHierarchy, "闭盖时隐藏提示键和碰撞输入");
            yield return PressThermal(openLock, -1, "左手 XR 点开盖键边缘");
            yield return .65f;
            Check(stage4.ThermalOpen && !inspect.IsCompleted(2), "只打开露出标记不记功");
            Check(stage4.ThermalMarkerTransform != null && stage4.ThermalMarkerTransform.gameObject.activeSelf, "检查标记已露出");
            var thermalShot = stage4.ThermalMarkerTransform
                ? (stage4.ThermalMarkerTransform.position + stage4.ThermalControl.position) * .5f
                : stage4.ThermalControl.position;
            yield return Shot("q07_thermal_open", thermalShot, "隔热盖检查标记");
            yield return ClickTarget(stage4.ThermalControl.position,"未调温先试合盖","Stage4_Thermal_Control",stage4.ThermalControl);
            yield return .36f;
            Check(stage4.ThermalOpen && !inspect.IsCompleted(2),"温度未达标拒绝合盖");
            bool hot=sim.InitialTemperature>26;
            var wrong=hot?stage4.ShutLouvers:stage4.OpenLouvers;
            var right=hot?stage4.OpenLouvers:stage4.ShutLouvers;
            yield return ClickTarget(wrong.position,"热控错误方向",wrong.name,wrong);
            yield return 1.75f;
            Check(!sim.TemperatureSafe && sim.HeatMeasured && !inspect.IsCompleted(2),"可观察到错误调节结果");
            yield return ClickTarget(right.position,"修正散热面积",right.name,right);
            yield return 1.75f;
            Check(sim.TemperatureSafe && !inspect.IsCompleted(2),"温度进入范围后等待合盖");
            yield return Shot("q07_thermal_tested",thermalShot,"热控试验");
            yield return PressThermal(openLock, 1, "右手 XR 点合盖键边缘");
            yield return .9f;
            Check(stage4.ThermalDone && inspect.IsCompleted(2), "合回锁扣后记录");
            yield return Shot("q08_thermal_closed", stage4.ThermalGroupTransform.position + Vector3.up * .2f, "隔热盖");

            Look(cam.transform.position + cam.transform.forward * 8f + Vector3.up * 5f);
            yield return null;
            if (desktop != null) desktop.SetWristRaised(true);
            yield return .35f;
            yield return .25f;
            TMP_Text wristText = wrist != null ? wrist.WristChecklistTextPublic : null;
            var wc = wrist != null && wrist.WristHudCanvasPublic != null ? wrist.WristHudCanvasPublic.transform : FindNamedAny("EVA_WristHUD_Canvas");
            Debug.Log("[S4Q] wrist wc=" + (wc ? wc.name : "null") + " active=" + (wc && wc.gameObject.activeInHierarchy) +
                      " parent=" + (wc && wc.transform.parent ? wc.transform.parent.name : "null") +
                      " text=" + (wristText ? wristText.name : "null") + " textActive=" + (wristText && wristText.gameObject.activeInHierarchy) +
                      " cam=" + cam.transform.position.ToString("F2"));
            Check(wc != null && wc.gameObject.activeInHierarchy, "腕表 HUD 可见");
            Check(wristText != null && wristText.gameObject.activeInHierarchy, "腕表清单可见");
            CaptureQuick("q09_wrist");
            if (desktop != null) desktop.SetWristRaised(false);
            Step($"腕表：实际完成 {inspect.CompletedCount}/{inspect.TotalCount}");

            // 4) 3/3 直接返航 + 正常靠近交班
            var returnRail = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .FirstOrDefault(r => r != null && r.Role == EVAHandrailRole.AirlockReturn);
            Check(returnRail && returnRail.Interactable, "返舱扶手就绪");
            if (returnRail && returnRail.Interactable)
            {
                tether.ReelBackToAirlock();
                float tr = 0f;
                while (tether.IsReeling && tr < 15f) { tr += .2f; yield return .2f; }
                Step("系绳收回完成 d=" + tether.CurrentDistance.ToString("F2") + "m");
                Check(!tether.IsReeling, "系绳收回完成");
                if(Environment.GetCommandLineArgs().Contains("-orbitR13XRAirlock"))
                {
                    var target=returnRail.Interactable.transform;
                    var col=target.GetComponentInChildren<Collider>();
                    Vector3 focus=col?col.bounds.center:target.position;
                    Vector3 hand=head.position+head.right*.16f-head.up*.12f;
                    Check(SpaceStationVR.Dawn.EditorTools.OrbitAirlockXRCheck.PressControl(target,focus,hand,true),
                        "右手 XRI 射线按下返舱扶手");
                }
                else yield return ClickTarget(returnRail.Interactable.transform.position, "屏幕点返舱扶手",
                    ColliderName(returnRail.Interactable), null);
                float t = 0f;
                while (!mission.IsMissionComplete && t < 12f) { t += .2f; yield return .2f; }
                Check(mission.IsMissionComplete, "3/3 直接返航复压完成");
                Check(OrbitTraverse.Current.ReturnSteps == 3 && !tether.IsTetherActive && !OrbitTraverse.HasControl, "3/3 下梯三次握持并收绳");
                Check(!stage4.ReturnPromptOpen, "3/3 不弹提前返航确认");
                yield return NearReport("q10_report");
                Step(mission.IsMissionComplete && inspect.AllCompleted ? "3/3 完成，正式交班" :
                    $"未完成全线交班，实际 {inspect.CompletedCount}/{inspect.TotalCount}");
            }

            if(linked) yield break;
            // 5) 1/3 提前返航：确认在眼前、空底条隐藏、期间不入账
            yield return PrepareEVA();
            yield return TravelTo(stage4.ArmDockControl, "arm2");
            yield return ClickTarget(stage4.ArmDockControl.position, "屏幕点停靠（1/3）",
                "Stage4_ArmDockButton", null);
            yield return 1.6f;
            Check(inspect.CompletedCount == 1, "1/3 前置");
            var returnRail2 = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .FirstOrDefault(r => r != null && r.Role == EVAHandrailRole.AirlockReturn);
            Check(returnRail2 && returnRail2.Interactable, "提前返航扶手就绪");
            if (returnRail2 && returnRail2.Interactable)
            {
                tether.ReelBackToAirlock();
                float tr2 = 0f;
                while (tether.IsReeling && tr2 < 15f) { tr2 += .2f; yield return .2f; }
                Check(!tether.IsReeling, "1/3 系绳收回完成");
                yield return ClickTarget(returnRail2.Interactable.transform.position, "屏幕点返舱扶手（1/3）",
                    ColliderName(returnRail2.Interactable), null);
                yield return .4f;
                Check(stage4.ReturnPromptOpen, "未满 3 项弹继续检查/现在返舱");
                Check(stage4.ReturnPromptText.Contains("还剩 2 项"), "提前返航写明剩余 2 项");
                var promptCenter = (stage4.ReturnContinueControl.position + stage4.ReturnNowControl.position) * .5f + Vector3.up * .1f;
                yield return Shot("q11_early_prompt", promptCenter, "提前返航确认");
                var promptTitle = FindTextContains("提前返航");
                var promptBody = FindTextContains("还剩 2 项");
                CheckReadable(promptTitle, "q11 返航标题");
                CheckReadable(promptBody, "q11 返航正文");
                yield return CheckReadableVertical(promptTitle, "q11 返航标题");
                yield return CheckReadableVertical(promptBody, "q11 返航正文");
                var alertBar = FindNamedAny("HUD_AlertBar");
                Check(alertBar == null || !alertBar.gameObject.activeSelf, "提前返航隐藏空底条");
                stage4.ToggleThermal();
                yield return .3f;
                Check(!stage4.ThermalOpen && !inspect.IsCompleted(2), "提前返航确认期间不延迟入账");
                yield return ClickTarget(stage4.ReturnContinueControl.position, "屏幕点继续检查",
                    "Stage4_ContinueButton", stage4.ReturnContinueControl);
                yield return .3f;
                Check(!stage4.ReturnPromptOpen, "继续检查关闭确认");
                yield return ClickTarget(returnRail2.Interactable.transform.position, "再次请求返舱",
                    ColliderName(returnRail2.Interactable), null);
                yield return .4f;
                Check(stage4.ReturnPromptOpen, "再次请求仍先确认");
                yield return ClickTarget(stage4.ReturnNowControl.position, "屏幕点现在返舱",
                    "Stage4_ReturnNowButton", stage4.ReturnNowControl);
                float t2 = 0f;
                while (!mission.IsMissionComplete && t2 < 12f) { t2 += .2f; yield return .2f; }
                Check(mission.IsMissionComplete, "提前返航复压交班");
                Check(OrbitTraverse.Current.ReturnSteps == 3 && !tether.IsTetherActive && !OrbitTraverse.HasControl, "提前返航下梯三次握持并收绳");
                yield return NearReport("q12_early_report");
                Step("1/3 提前返航交班");
            }

            // 6) 工作人员演示不刷分
            mission.RestartMission();
            yield return .3f;
            airlock.SetStaffMode(true);
            airlock.StartQuickEVADemo(.1f, .05f);
            float t3 = 0f;
            while (!airlock.IsOutside && t3 < 6f) { t3 += .2f; yield return .2f; }
            Check(airlock.IsOutside && airlock.IsStaffDemo, "工作人员通道出舱成功");
            if (airlock.IsOutside)
            {
                Check(inspect.CompletedCount == 0, "工作人员演示未刷分（出舱时）");
                yield return TravelTo(stage4.ArmDockControl, "armStaff");
                yield return ClickTarget(stage4.ArmDockControl.position, "工作人员演示停靠",
                    "Stage4_ArmDockButton", null);
                yield return 1.4f;
                Check(inspect.CompletedCount == 0, "工作人员演示停靠也不刷分");
            }
            airlock.SetStaffMode(false);
            if (airlock.IsOutside)
            {
                Check(airlock.TryReturnAndRepressurize(.2f,.08f), "工作人员结束演示");
                float until = Time.time + 8f;
                while (airlock.CurrentState != EVAAirlockState.PressurizedIndoors && Time.time < until) yield return null;
                Check(!airlock.IsStaffDemo && !tether.IsTetherActive && !loco.IsExteriorActive &&
                      airlock.CurrentState == EVAAirlockState.PressurizedIndoors && inspect.CompletedCount == 0, "演示结束复压且无巡检记录");
            }

            yield return .2f;
            Step("结束");
            Finish();
        }

        static IEnumerator PrepareEVA()
        {
            if (!startedOnce)
            {
                mission.RestartMission();
                yield return .35f;
                if (holo != null) holo.OnClickFullPatrol();
                startedOnce = true;
            }
            else
            {
                if (holo != null) holo.OnClickAssay();
            }
            yield return .35f;
            Check(mission.IsMissionRunning && mission.FullPatrol, "HoloUI 开始入口启动完整巡检");
            yield return .25f;
            var shift=mission.Shift;
            shift.Key(0,1);
            Check(shift.Submit(0),"影区保留通风和对地相机");
            mission.CompletePowerRepair();
            for(int i=0;i<10 && shift.AirLeft!=shift.Demand;i++) shift.Key(1,shift.AirLeft<shift.Demand?0:2);
            shift.Key(1,1);
            shift.Advance(2);
            Check(shift.Submit(1),"生保预置工况达标");
            mission.CompleteLifeRepair();
            for(int i=0;i<20 && !shift.Irrigated;i++) shift.Key(2,shift.Water<shift.Low?2:0);
            Check(shift.Submit(2),"根区预置工况达标");
            mission.CompleteBioRepair();
            yield return .35f;
            Check(mission.IsAllFixed, "三站修复（状态准备）");
            mission.TryOpenWindow();
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 9f) { t += .15f; yield return .15f; }
            Check(mission.WindowFullyOpen && airlock.IsMissionUnlocked, "开窗解锁正式 EVA");
            yield return ApproachLadder();
            suit.EquipAllImmediate();
            yield return .35f;
            Check(suit.IsSuitWorn && suit.IsHelmetOn, "穿服戴盔（状态准备）");
            bool depress = airlock.TryStartDepressurize(.12f);
            Check(depress, "泄压启动");
            t = 0f;
            while (airlock.CurrentState != EVAAirlockState.DepressurizedIndoors && t < 8f) { t += .12f; yield return .12f; }
            Check(airlock.CurrentState == EVAAirlockState.DepressurizedIndoors, "泄压完成");
            bool exit = airlock.TryExitToExterior(.06f);
            Check(exit, "出舱");
            float deadline = Time.time + 12f;
            while (Time.time < deadline && (!airlock.IsOutside || !loco.IsExteriorActive || !tether.IsTetherActive))
                yield return null;
            yield return .5f;
            Check(OrbitTraverse.Current.Steps == 3 && !OrbitTraverse.HasControl, "出舱梯三次交替握持后交还控制");
            Check(airlock.IsOutside && loco.IsExteriorActive && tether.IsTetherActive, "已出舱、移动与系绳激活");
            Check(inspect.CompletedCount == 0, "复位/新一局巡检点归零");
        }

        static void Look(Vector3 world)
        {
            if (!cam) return;
            Vector3 d = world - cam.transform.position;
            if (d.sqrMagnitude > .0001f) cam.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        }

        static IEnumerator AlignTo(Vector3 world, string label)
        {
            if (!cam) { Check(false, label + " 相机就绪"); yield break; }
            for (int i = 0; i < 3; i++)
            {
                Look(world);
                yield return null;
                Vector3 d = world - cam.transform.position;
                if (d.sqrMagnitude > .0001f && Vector3.Angle(cam.transform.forward, d) < 6f) break;
            }
            Vector3 dd = world - cam.transform.position;
            float angle = Vector3.Angle(cam.transform.forward, dd);
            Check(angle < 12f, label + " 相机未被回正（偏 " + angle.ToString("F1") + "°）");
            Vector3 sp = cam.WorldToScreenPoint(world);
            int w = cam.pixelWidth, h = cam.pixelHeight;
            Check(sp.z > 0f && sp.x > 80 && sp.x < w - 80 && sp.y > 80 && sp.y < h - 80,
                label + " 目标在屏幕内且不贴边");
        }

        static bool FirstSceneHit(Vector3 world, string expected, out string hitName)
        {
            Vector3 dir = world - cam.transform.position;
            var hits = Physics.RaycastAll(cam.transform.position, dir.normalized, dir.magnitude + .3f, ~0, QueryTriggerInteraction.Collide)
                .OrderBy(h => h.distance);
            foreach (var h in hits)
            {
                if (!h.collider) continue;
                var ct = h.collider.transform;
                if (rig && (ct.IsChildOf(rig) || ct == rig)) continue;
                if (head && (ct == head || ct.IsChildOf(head))) continue;
                if (evaRootT && (ct.IsChildOf(evaRootT) || ct == evaRootT)) continue;
                hitName = h.collider.name;
                return string.IsNullOrEmpty(expected) || hitName.Contains(expected);
            }
            hitName = "none";
            return false;
        }

        static IEnumerable<Vector2> KeyEdges()
        {
            yield return new Vector2(-.972f, 0f);
            yield return new Vector2(.972f, 0f);
            yield return new Vector2(0f, -.93f);
            yield return new Vector2(0f, .93f);
        }

        static Vector3 CapPoint(RectTransform cap, Vector2 edge)
        {
            Rect r = cap.rect;
            return cap.TransformPoint(r.center + Vector2.Scale(r.size * .5f, edge));
        }

        static IEnumerator AimProbe(XRRayInteractor ray, Vector3 point)
        {
            ray.transform.rotation = Quaternion.LookRotation(point - ray.transform.position, head.up);
            if (ray.rayOriginTransform)
                ray.rayOriginTransform.rotation = ray.transform.rotation;
            yield return null;
            yield return null;
        }

        static bool ProbeHits(XRRayInteractor ray, XRSimpleInteractable target, bool checkReach, out string raw)
        {
            raw = "none";
            if (!ray.TryGetCurrent3DRaycastHit(out var hit) || !hit.collider) return false;
            raw = hit.collider.name;
            if (!xr.TryGetInteractableForCollider(hit.collider, out var owner) || !ReferenceEquals(owner,target)) return false;
            var valid = new List<IXRInteractable>();
            ray.GetValidTargets(valid);
            if (valid.Count == 0 || !ReferenceEquals(valid[0],target)) return false;
            if (!checkReach) return true;
            var gate = target.GetComponent<ReachGate>();
            return gate && gate.Process(ray,target);
        }

        static void TriggerProbe(XRRayInteractor ray, bool down)
        {
            var state = ray.xrController.currentControllerState;
            state.activateInteractionState.SetFrameState(down);
            ApplyProbeState.Invoke(ray.xrController, new object[] { XRInteractionUpdateOrder.UpdatePhase.Dynamic,state });
        }

        static bool PressProbe(XRRayInteractor hand, XRRayInteractor other, XRSimpleInteractable target)
        {
            if (ApplyProbeState == null || !xr.IsHoverPossible(hand,target)) return false;
            bool newHover = !hand.IsHovering(target);
            if (newHover) xr.HoverEnter((IXRHoverInteractor)hand,(IXRHoverInteractable)target);
            TriggerProbe(hand,false);
            TriggerProbe(other,false);
            TriggerProbe(hand,true);
            bool native = hand.shouldActivate && !other.shouldActivate && !hand.hasSelection;
            if (native) hand.ProcessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            TriggerProbe(hand,false);
            if (newHover && hand.IsHovering(target))
                xr.HoverExit((IXRHoverInteractor)hand,(IXRHoverInteractable)target);
            return native;
        }

        static void PrepareProbe(XRRayInteractor ray, float side)
        {
            ray.transform.localPosition = new Vector3(side * .16f, -.12f, .23f);
            var c = ray.xrController;
            c.currentControllerState.ResetFrameDependentStates();
            ray.allowHoveredActivate = true;
        }

        static IEnumerator CheckDockInput()
        {
            var btn = stage4.ArmDockControl;
            var target = btn.GetComponent<XRSimpleInteractable>();
            var cap = btn.parent.Find("Stage4_ArmDockButton_Label/Keycap") as RectTransform;
            Check(cap && target, "停靠可见键帽和 XRI 按键就绪");
            if (!cap || !target) yield break;
            var left = EVAInputProbe.Ray(head,xr);
            var right = EVAInputProbe.Ray(head,xr);
            PrepareProbe(left,-1); PrepareProbe(right,1);
            var dockLamp = btn.parent.Find("Stage4_ArmDockLamp");
            bool edges = true;
            foreach (var hand in new[] { left,right })
            {
                string side = hand == left ? "左手" : "右手";
                foreach (var edge in KeyEdges())
                {
                    yield return AimProbe(hand,CapPoint(cap,edge));
                    bool hit = ProbeHits(hand,target,true,out var first);
                    edges &= hit;
                    Check(hit,$"{side} XRI 可见边缘 {edge} 命中锁止（{first}）");
                }
                yield return AimProbe(hand,dockLamp.position);
                Check(!ProbeHits(hand,target,false,out _),$"{side} 指向旁边指示灯不会命中锁止");
            }
            Check(!stage4.ArmLocked && !inspect.IsCompleted(0), "瞄准而未按键不触发停靠");
            yield return AimProbe(right,CapPoint(cap,new Vector2(.972f,0f)));
            if (edges && ProbeHits(right,target,true,out _))
            {
                Check(PressProbe(right,left,target),"只按右手扳机派发停靠");
                Check(!stage4.ArmLocked && !inspect.IsCompleted(0),"停靠仍需对齐保持，按下不立即记功");
            }
            UnityEngine.Object.Destroy(left.gameObject);
            UnityEngine.Object.Destroy(right.gameObject);
        }

        static IEnumerator PressThermal(Transform btn, int side, string label)
        {
            if (!btn) { Check(false,label+"：无按钮"); yield break; }
            var target=btn.GetComponent<XRSimpleInteractable>();
            var cap=btn.parent.Find("Stage4_Thermal_Control_Label/Keycap") as RectTransform;
            if (!target || !cap) { Check(false,label+"：无可见键帽"); yield break; }
            yield return AlignTo(btn.position,label);
            var hand=EVAInputProbe.Ray(head,xr);
            var other=EVAInputProbe.Ray(head,xr);
            PrepareProbe(hand,side); PrepareProbe(other,-side);
            yield return AimProbe(hand,CapPoint(cap,new Vector2(side*.92f,0)));
            bool hit=ProbeHits(hand,target,true,out var first);
            Check(hit,label+"，首命中 "+first);
            if(hit) Check(PressProbe(hand,other,target),label+"，另一只手不按");
            UnityEngine.Object.Destroy(hand.gameObject);
            UnityEngine.Object.Destroy(other.gameObject);
        }

        static IEnumerator ClickTarget(Vector3 world, string label, string expected, Transform face)
        {
            lastClickOk = false;
            bool followsHead = face && stage4.ReturnPromptOpen &&
                (face == stage4.ReturnContinueControl || face == stage4.ReturnNowControl);
            if (followsHead)
            {
                // The confirmation follows the view. Turning to an old world
                // coordinate moves the button away. Aim the unlocked pointer.
                Quaternion gaze = cam.transform.rotation;
                yield return .08f;
                world = face.position;
                var pixel = cam.WorldToScreenPoint(world);
                Check(Quaternion.Angle(gaze, cam.transform.rotation) < 1f && !desktop.IsCursorLocked,
                    label + " 保持视线并使用已释放的鼠标");
                Check(pixel.z > 0 && pixel.x > 80 && pixel.x < cam.pixelWidth - 80 &&
                    pixel.y > 80 && pixel.y < cam.pixelHeight - 80, label + " 按钮在屏幕内且不贴边");
            }
            else yield return AlignTo(world, label);
            if (face != null)
            {
                Vector3 toCam = cam.transform.position - face.position;
                Check(Vector3.Dot(face.forward, toCam.normalized) > .25f, label + " 设备正面朝向玩家");
            }
            bool hitOk = FirstSceneHit(world,expected,out string hitName);
            Check(hitOk, label + " 视线首个命中 " + (string.IsNullOrEmpty(expected) ? "目标" : expected) + "（实际 " + hitName + "）");
            if (!hitOk) yield break;
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool clicked = desktop.TryDispatchRay(new Vector2(sp.x, sp.y));
            Check(clicked, label + " 屏幕射线点击");
            if (!clicked) yield break;
            string hover = desktop.HoveredColliderForTests ? desktop.HoveredColliderForTests.name : "none";
            bool hoverOk = string.IsNullOrEmpty(expected) || hover.Contains(expected);
            Check(hoverOk, label + " 实际命中 " + expected + "（" + hover + "）");
            lastClickOk = hitOk && clicked && hoverOk;
            yield return null;
        }

        static IEnumerator Shot(string name, Vector3 target, string label)
        {
            yield return AlignTo(target, label);
            yield return null;
            CaptureQuick(name);
        }

        static IEnumerator ApproachLadder()
        {
            var foot = new Vector3(0, .15f, 8.94f);
            float until = Time.time + 32f;
            micro.Brake();
            Step("气闸进场");
            // Longitudinal first, as in the desktop pilot. Brake between axes so
            // momentum from the tunnel does not carry us through the ladder.
            for (int axis = 2; axis >= 0; --axis)
            {
                while (Time.time < until && Mathf.Abs(foot[axis] - head.position[axis]) > .075f)
                {
                    Vector3 thrust = Vector3.zero;
                    thrust[axis] = Mathf.Sign(foot[axis] - head.position[axis]);
                    micro.ApplyIndoorThrust(thrust, 1f, Time.deltaTime);
                    yield return null;
                }
                micro.Brake();
            }
            Step("到达梯架");
            Check(Vector3.Distance(foot, head.position) < .18f && micro.IsIndoorsActive,
                "舱内推进至梯架前并制动，眼位 " + head.position.ToString("F2"));
        }

        static IEnumerator ReachRail(int id, bool remote = false)
        {
            lastRailSeated = false;
            var run = OrbitTraverse.Current;
            var obj = GameObject.Find("EVA_Handrail_" + id.ToString("D2"));
            var rail = obj ? obj.GetComponent<EVAHandrail>() : null;
            string label = (remote ? "远距尝试 " : "换手 ") + id.ToString("D2");
            if (!rail || !rail.Interactable || !run) { Check(false, label + " 扶手或移动组件缺失"); yield break; }
            OrbitTraverse.Contact(rail, out var point, out var tangent, out var normal);
            var skin = rail.transform.Find("Orbit_Hold" + id.ToString("D2"));
            var geometry = skin ? skin.GetComponent<MeshFilter>() : null;
            var finish = skin ? skin.GetComponent<MeshRenderer>() : null;
            bool fitted = geometry && geometry.sharedMesh && finish && finish.enabled && finish.sharedMaterial &&
                finish.sharedMaterial.mainTexture && finish.sharedMaterial.mainTexture.name == "RailMarks";
            if (fitted)
            {
                var b = geometry.sharedMesh.bounds;
                float zFoot = b.center.z > 0 ? b.max.z : b.min.z;
                Vector3 foot = skin.TransformPoint(0, 0, zFoot);
                float depth = Vector3.Dot(point-foot,normal);
                // OrbitTruss canonicalizes longitudinal rails (01..08) to +Z so painted numbers read upright.
                bool axisAligned = id <= 8
                    ? (Mathf.Abs(Vector3.Dot(skin.up, tangent)) > .999f && skin.up.z >= 0f)
                    : Vector3.Dot(skin.up, tangent) > .999f;
                fitted = Vector3.Distance(skin.position,point)<.001f && axisAligned &&
                    depth>.098f && depth<.136f && !rail.GetComponent<Renderer>().enabled &&
                    (!rail.transform.Find("EVA_GripBand_" + id.ToString("D2")) ||
                     !rail.transform.Find("EVA_GripBand_" + id.ToString("D2")).GetComponent<Renderer>().enabled);
            }
            string skinReport = label + " 编号贴图、抓握中心、基座朝向及旧网格替换 " +
                (geometry ? geometry.sharedMesh.bounds.ToString("F3") : "无模型");
            // Skin-fit is still a hard assertion for the dedicated motion/asset survey.
            // The linked mission may proceed when its independent gameplay pull passes.
            if (linkedOutput == null) Check(fitted,skinReport);
            else if (!fitted) report.AppendLine("NOTE  外观独立检查未通过：" + skinReport);
            if (id == 7) Check(point.z > -2.65f && point.z < -1.69f, "07 底座避开 R2 与 R3 环带");
            var start = head.position;
            float distance = Vector3.Distance(start, point);
            int before = run.Seats, priorHand = run.LastHand, rejected = run.Rejections;
            bool inReach = distance <= OrbitTraverse.AssistedReach;
            Check(inReach != remote, label + " 操作距离 " + distance.ToString("F2") + " m");
            if (inReach == remote) yield break;
            // Neighboring rails can overlap when aimed exactly through their midpoints.
            // Use an exposed, visible part of the same rail rather than accepting the wrong hit.
            string expected = ColliderName(rail.Interactable);
            Vector3 aim = point;
            if (!FirstSceneHit(point,expected,out _))
            {
                foreach (float offset in new[] { .11f, -.11f, .22f, -.22f })
                {
                    var candidate = point + tangent * offset;
                    if (!FirstSceneHit(candidate,expected,out _)) continue;
                    aim = candidate;
                    break;
                }
            }
            yield return ClickTarget(aim, label, expected, null);
            if (remote)
            {
                Check(lastClickOk && run.Rejections == rejected + 1 && !run.Moving && !run.Latched &&
                    run.Seats == before && (head.position - start).sqrMagnitude < .0001f, "远处扶手可命中但无法把玩家拉过舱体");
                yield break;
            }
            Check(lastClickOk && run.Moving, label + " 开始伸手 " + run.Advice);
            if (!run.Moving) yield break;
            float end = Time.time + 11f, miss = 0, extension = 0;
            bool held = false, clamped = false;
            while (run.Moving && Time.time < end)
            {
                if (run.Latched && crew.Closure > .93f)
                {
                    held = true;
                    miss = Mathf.Max(miss, crew.ContactError);
                    extension = Mathf.Max(extension, crew.ElbowReach);
                }
                clamped |= tether.IsClamped;
                yield return null;
            }
            float moved = Vector3.Distance(head.position, start);
            lastRailSeated = !run.Moving && run.Latched && held && run.Seats == before + 1 && (before == 0 || run.LastHand == -priorHand);
            Check(lastRailSeated,label + " 已交替握稳，计数 " + run.Seats + "，手侧 " + run.LastHand);
            Check(miss < .014f && extension < .687f && moved > .22f && run.Peak < 1.15f && !clamped,
                $"{label} 掌差 {miss:F4} m，伸展 {extension:F3} m，位移 {moved:F2} m，峰速 {run.Peak:F3} m/s");
            Step($"{label} 系绳 {tether.CurrentDistance:F2} m");
        }

        static IEnumerator DriftTo(Vector3 waypoint, string label)
        {
            // Same per-frame movement and hull sweep as desktop W. Never set
            // the rig transform, disable the tether, or bypass collision.
            var run = OrbitTraverse.Current;
            if (run && run.Latched) run.Release(false);
            float end = Time.time + Vector3.Distance(head.position, waypoint) / .5f + 2f;
            float previous = Time.time;
            while (Time.time < end && Vector3.Distance(head.position, waypoint) > .025f)
            {
                yield return null;
                float dt = Mathf.Clamp(Time.time - previous, 0, .04f);
                previous = Time.time;
                if (!airlock.IsOutside || !loco.IsExteriorActive || OrbitTraverse.HasControl ||
                    tether.IsReeling || armRide.IsRiding || OrbitMenu.Blocked) break;
                loco.MoveClear(Vector3.ClampMagnitude(waypoint - head.position, dt * 1.4f));
            }
            yield return null;
            Step(label + " 落点");
            Check(Vector3.Distance(head.position, waypoint) <= .055f && tether.IsTetherActive && !tether.IsClamped,
                label + " 受舱壳及绳长约束到达 " + head.position.ToString("F2"));
        }

        static IEnumerator TravelTo(Transform target, string label, bool branches = false)
        {
            if (target == stage4.ArmDockControl)
            {
                int[] routeIds = branches ? new[] { 1,2,3,4,9,10,9,4,11,12,11,4,5,6,7,8 } : new[] { 1,2,3,4,5,6,7,8 };
                foreach (int id in routeIds)
                {
                    yield return ReachRail(id);
                    if (!lastRailSeated) yield break;
                }
                var travel = OrbitTraverse.Current;
                Check(travel.NearDockRail && travel.Latched, label+" 08 号扶手完成抓握");
                if (!travel.NearDockRail || !travel.Latched) yield break;
                yield return ClickTarget(target.position, label+" 点击锁止键启动 08 转接", target.name, null);
                Check(travel.Moving, label+" 由实际点击触发停靠转接");
                float end=Time.time+8f;
                while (travel.Moving && Time.time<end) yield return null;
                Check(travel.AtDockPanel && !travel.Moving && tether.IsTetherActive, label+" 到达实际停靠点");
                Step(label+" 真实 08 转接结束");
            }
            else if (target == stage4.SolarAControl)
            {
                yield return DriftTo(new Vector3(.25f,3.82f,4.68f), "越过变径段");
                yield return DriftTo(new Vector3(2.10f,3.45f,4.68f), "绕至太阳翼侧");
                yield return ReachRail(9);
                yield return ReachRail(10);
                yield return DriftTo(new Vector3(2.10f,1.28f,4.68f), label);
            }
            else
            {
                yield return DriftTo(new Vector3(2.10f,3.45f,4.68f), "离开太阳翼");
                yield return DriftTo(new Vector3(-1.01f,3.45f,1.38f), "靠近热控");
                yield return ReachRail(6);
                yield return DriftTo(stage4.ThermalGroupTransform.position + new Vector3(.76f,.56f,.07f), label);
            }
            yield return .35f;
            float distance = Vector3.Distance(head.position, target.position);
            Check(distance < 1.1f, label + " 操作距离 " + distance.ToString("F2") + " m");
            Step($"{label} 系绳 {tether.CurrentDistance:F2} m");
        }

        static IEnumerator NearReport(string name)
        {
            if (holo == null || holo.resultPanel == null) { Check(false, "交班报告面板就绪"); yield break; }
            var panel = holo.resultPanel.transform;
            var rt = panel as RectTransform;
            Vector3 rectCenter = rt ? rt.TransformPoint(rt.rect.center) : panel.position;
            Vector3 front = rectCenter - panel.forward * 1.8f;
            Debug.Log("[S4Q] report panelPos=" + panel.position.ToString("F2") +
                      " rectCenter=" + rectCenter.ToString("F2") + " forward=" + panel.forward.ToString("F2") +
                      " front=" + front.ToString("F2") + " head=" + head.position.ToString("F2") +
                      " micro=" + (micro ? micro.name : "null") + " indoors=" + (micro && micro.IsIndoorsActive));
            Check(micro != null && micro.IsIndoorsActive, "舱内微重力可自由移动");
            float tMove = 0f;
            while (micro != null && micro.IsIndoorsActive && Vector3.Distance(head.position, rectCenter) > 2.2f && tMove < 12f)
            {
                Vector3 dir = front - head.position;
                micro.ApplyIndoorThrust(dir.normalized, 1f, .05f);
                tMove += .05f;
                yield return .05f;
            }
            if (micro != null) micro.Brake();
            yield return .3f;
            Debug.Log("[S4Q] report after move head=" + head.position.ToString("F2") +
                      " dPanel=" + Vector3.Distance(head.position, rectCenter).ToString("F2") +
                      " dFront=" + Vector3.Distance(head.position, front).ToString("F2"));
            yield return AlignTo(rectCenter, "交班报告");
            float d = Vector3.Distance(cam.transform.position, rectCenter);
            Check(d < 2.6f, "交班报告正面正常靠近（" + d.ToString("F2") + "m）");
            yield return null;
            CaptureQuick(name);
        }

        static TMP_Text FindText(string name)
        {
            var t = FindNamedAny(name);
            return t ? t.GetComponentInChildren<TMP_Text>(true) : null;
        }

        static TMP_Text FindTextContains(string part)
        {
            return UnityEngine.Object.FindObjectsOfType<TMP_Text>(true)
                .FirstOrDefault(t => t != null && t.text != null && t.text.Contains(part));
        }

        static void CheckReadable(TMP_Text t, string label)
        {
            if (t == null) { Check(false, label + " 文本就绪"); return; }
            float upDot = Vector3.Dot(t.transform.up, cam.transform.up);
            Vector3 toCam = (cam.transform.position - t.transform.position).normalized;
            float facing = Mathf.Abs(Vector3.Dot(t.transform.forward, toCam));
            Check(upDot > .8f, label + " 文字世界up与镜头up同向（" + upDot.ToString("F2") + "）");
            Check(facing > .35f, label + " 文字非掠射（" + facing.ToString("F2") + "）");
        }

        static IEnumerator CheckReadableVertical(TMP_Text t, string label)
        {
            var saved = cam.transform.rotation;
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            yield return null;
            yield return null;
            CheckReadable(t, label + " 竖直俯视");
            cam.transform.rotation = saved;
            yield return null;
        }

        static string ColliderName(XRSimpleInteractable simple)
        {
            if (simple == null) return null;
            var c = simple.GetComponentInChildren<Collider>();
            return c ? c.name : simple.name;
        }

        static Transform FindNamedAny(string name)
        {
            return UnityEngine.Object.FindObjectsOfType<Transform>(true).FirstOrDefault(t => t != null && t.name == name);
        }

        static void CaptureQuick(string name)
        {
            if (!cam) return;
            int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            var prev = cam.targetTexture;
            var aspect=cam.aspect;
            cam.targetTexture = rt;
            cam.aspect=(float)w/h;
            var helmet=UnityEngine.Object.FindObjectOfType<EVAWristAndHelmetHUD>();
            if(helmet) helmet.LayoutDesktopStats(cam);
            cam.Render();
            if(name=="q02_arm_before" || name=="q07_thermal_open")
            {
                var ray=cam.ViewportPointToRay(name=="q02_arm_before"?new Vector3(.785f,.106f,.02f):new Vector3(.26f,.166f,.02f));
                var near=new List<string>();
                foreach(var rr in UnityEngine.Object.FindObjectsOfType<Renderer>())
                {
                    if(rr.enabled && rr.bounds.IntersectRay(ray,out float d) && d<1.8f)
                        near.Add(rr.name+" ("+rr.transform.parent?.name+") "+d.ToString("F3")+" / "+rr.bounds.size.ToString("F2"));
                }
                Debug.Log("[Sight] "+name+" "+string.Join(", ",near));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            cam.aspect=aspect;
            string dir = linkedOutput ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/OrbitVerification/stage4"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            shots.Add(name);
            UnityEngine.Object.Destroy(tex);
            UnityEngine.Object.Destroy(rt);
            Step("截图 " + name);
        }

        static void Finish()
        {
            string result = "===== Stage4 Quick 真实路线 =====\n" +
                            "PASS " + passCount + " / FAIL " + failCount + "\n" +
                            "耗时 " + (Time.time - routeStart).ToString("F1") + " s\n" +
                            "截图 " + string.Join(",", shots) + "\n\n" + report + "\n" + route;
            Publish(result, failCount == 0 ? 0 : 1);
        }
    }
}
