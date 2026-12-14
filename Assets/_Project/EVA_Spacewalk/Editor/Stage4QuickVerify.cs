using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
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
        const float TimeoutSeconds = 240f;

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
        static XRRayInteractor ray;
        static HoloUIManager holo;
        static bool startedOnce;
        static Transform evaRootT;
        static StationMicroGravityPlayer micro;
        static bool lastClickOk;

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
            if (cond) passCount++;
            else failCount++;
            report.AppendLine((cond ? "PASS  " : "FAIL  ") + label);
        }

        static void Step(string label)
        {
            route.AppendLine($"[{Time.time - routeStart,6:F2}s] {label} pos={head?.position.ToString("F2")}");
        }

        static IEnumerator Run()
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
            ray = UnityEngine.Object.FindObjectOfType<XRRayInteractor>();
            armRide = UnityEngine.Object.FindObjectOfType<EVARoboticArmRide>();
            holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            micro = UnityEngine.Object.FindObjectOfType<StationMicroGravityPlayer>();
            Check(cam && head && rig && mission && airlock && suit && loco && tether && inspect && stage4 && desktop && xr && holo,
                "快测组件就绪");
            if (failCount > 0) { Finish(); yield break; }

            routeStart = Time.time;
            yield return PrepareEVA();
            CaptureQuick("q01_hatch");
            Step("出舱，舱口");

            // 1) 机械臂脚限位：旧扶手只跃迁；停靠面板在玩家侧
            var footRail = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .FirstOrDefault(r => r != null && r.Role == EVAHandrailRole.RoboticArmMount);
            if (footRail != null && footRail.Interactable != null)
            {
                yield return ClickTarget(footRail.Interactable.transform.position, "旧脚限位扶手",
                    ColliderName(footRail.Interactable), null);
                yield return .9f;
                Check(inspect.CompletedCount == 0, "旧脚限位扶手触发不刷分");
            }
            Vector3 dockFront = stage4.ArmDockControl.position + stage4.ArmDockControl.forward * .55f;
            yield return TravelTo(stage4.ArmDockControl.position, .55f, "arm");
            Step("到达停靠面板正面");
            Check(inspect.CompletedCount == 0, "旧脚限位扶手/靠近不刷分");
            yield return Shot("q02_arm_before", stage4.ArmDockControl.position, "停靠面板");
            var dockText = FindText("Stage4_ArmDockText");
            CheckReadable(dockText, "q02 停靠标题");
            yield return CheckReadableVertical(dockText, "q02 停靠标题");
            yield return ClickTarget(stage4.ArmDockControl.position, "屏幕点停靠",
                "Stage4_ArmDockButton", null);
            yield return 1.6f;
            Check(stage4.ArmLocked && inspect.IsCompleted(0), "标线对齐确认灯亮后锁止记功");
            yield return Shot("q03_arm_after", stage4.ArmDockControl.position, "停靠锁止");
            var dockText3 = FindText("Stage4_ArmDockText");
            CheckReadable(dockText3, "q03 停靠状态");
            yield return CheckReadableVertical(dockText3, "q03 停靠状态");

            // 巡游期间禁止延迟入账
            stage4.ToggleTourFromShortcut();
            yield return .4f;
            Check(armRide != null && armRide.IsRiding, "观景开始");
            stage4.SelectSolarA();
            yield return .3f;
            Check(!stage4.SolarReading && !stage4.SolarStable && !inspect.IsCompleted(1), "巡游期间不延迟入账");
            stage4.ToggleTourFromShortcut();
            yield return 1.0f;
            Check(armRide == null || !armRide.IsRiding, "观景中止回起点");
            Check(inspect.CompletedCount == 1, "巡游不刷其它点");

            // 2) 太阳翼：真实扶手 → 移动 → XR select/activate 一次 → 屏幕点 B/A
            yield return TravelTo(stage4.SolarAControl.position, .8f, "solar");
            Step("到达太阳翼扶手落点");
            var abCenter = (stage4.SolarAControl.position + stage4.SolarBControl.position) * .5f + Vector3.up * .25f;
            yield return Shot("q04_solar_before", abCenter, "太阳翼 A/B");
            var b = stage4.SolarBControl ? stage4.SolarBControl.GetComponent<XRSimpleInteractable>() : null;
            if (ray && b)
            {
                xr.SelectEnter(ray, b);
                yield return .15f;
                string s1 = stage4.SolarStatus;
                Check(s1.Contains("B 路"), "XR select 可操作 A/B 接口");
                b.activated.Invoke(new ActivateEventArgs());
                yield return .1f;
                Check(stage4.SolarStatus == s1, "同一次动作 select+activate 不连续开合/重复");
                if (b.isSelected) xr.SelectExit(ray, b);
                yield return .2f;
            }
            yield return ClickTarget(stage4.SolarBControl.position, "屏幕点 B 路",
                "Stage4_Solar_B", stage4.SolarBControl);
            yield return .4f;
            Check(!stage4.SolarStable && !inspect.IsCompleted(1), "错选 B 不记功可重试");
            yield return ClickTarget(stage4.SolarAControl.position, "屏幕点 A 路",
                "Stage4_Solar_A", stage4.SolarAControl);
            yield return 1.7f;
            Check(stage4.SolarStable && inspect.IsCompleted(1), "A 路读回稳定后记录");
            yield return Shot("q05_solar_after", abCenter, "太阳翼 A/B");

            // 3) 隔热盖：打开露标记，合回锁扣
            yield return TravelTo(stage4.ThermalControl.position, .8f, "thermal");
            Step("到达隔热盖扶手落点");
            yield return Shot("q06_thermal_before", stage4.ThermalGroupTransform.position + Vector3.up * .2f, "隔热盖");
            yield return ClickTarget(stage4.ThermalCoverControl.position, "屏幕点打开隔热盖",
                "EVA_ExtInspect_Thermal", stage4.ThermalGroupTransform);
            yield return .45f;
            Check(stage4.ThermalOpen && !inspect.IsCompleted(2), "只打开露出标记不记功");
            Check(stage4.ThermalMarkerTransform != null && stage4.ThermalMarkerTransform.gameObject.activeSelf, "检查标记已露出");
            var thermalShot = stage4.ThermalMarkerTransform
                ? (stage4.ThermalMarkerTransform.position + stage4.ThermalControl.position) * .5f + Vector3.up * .12f
                : stage4.ThermalControl.position;
            yield return Shot("q07_thermal_open", thermalShot, "隔热盖检查标记");
            yield return ClickTarget(stage4.ThermalCoverControl.position, "屏幕点合回锁扣",
                "EVA_ExtInspect_Thermal", stage4.ThermalGroupTransform);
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
            Step("三处完成，腕表");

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
                yield return ClickTarget(returnRail.Interactable.transform.position, "屏幕点返舱扶手",
                    ColliderName(returnRail.Interactable), null);
                float t = 0f;
                while (!mission.IsMissionComplete && t < 12f) { t += .2f; yield return .2f; }
                Check(mission.IsMissionComplete, "3/3 直接返航复压完成");
                Check(!stage4.ReturnPromptOpen, "3/3 不弹提前返航确认");
                yield return NearReport("q10_report");
                Step("3/3 交班");
            }

            // 5) 1/3 提前返航：确认在眼前、空底条隐藏、期间不入账
            yield return PrepareEVA();
            yield return TravelTo(stage4.ArmDockControl.position, .45f, "arm2");
            yield return ClickTarget(stage4.ArmDockControl.position, "屏幕点停靠（1/3）",
                "Stage4_ArmDockButton", null);
            yield return 1.6f;
            Check(inspect.CompletedCount == 1, "1/3 前置");
            var returnRail2 = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .FirstOrDefault(r => r != null && r.Role == EVAHandrailRole.AirlockReturn);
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
            if (airlock.IsOutside)
            {
                Check(inspect.CompletedCount == 0, "工作人员演示未刷分（出舱时）");
                yield return TravelTo(stage4.ArmDockControl.position, .45f, "armStaff");
                yield return ClickTarget(stage4.ArmDockControl.position, "工作人员演示停靠",
                    "Stage4_ArmDockButton", null);
                yield return 1.4f;
                Check(inspect.CompletedCount == 0, "工作人员演示停靠也不刷分");
            }
            airlock.SetStaffMode(false);
            if (airlock.IsOutside && !airlock.IsStaffDemo)
            {
                airlock.TryReturnAndRepressurize();
                yield return 1.0f;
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
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            yield return .35f;
            Check(mission.IsAllFixed, "三站修复（状态准备）");
            mission.TryOpenWindow();
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 9f) { t += .15f; yield return .15f; }
            Check(mission.WindowFullyOpen && airlock.IsMissionUnlocked, "开窗解锁正式 EVA");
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
            t = 0f;
            while (!airlock.IsOutside && t < 8f) { t += .12f; yield return .12f; }
            yield return .5f;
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

        static IEnumerator ClickTarget(Vector3 world, string label, string expected, Transform face)
        {
            lastClickOk = false;
            yield return AlignTo(world, label);
            if (face != null)
            {
                Vector3 toCam = cam.transform.position - face.position;
                Check(Vector3.Dot(face.forward, toCam.normalized) > .25f, label + " 设备正面朝向玩家");
            }
            Vector3 dir = world - cam.transform.position;
            var hits = Physics.RaycastAll(cam.transform.position, dir.normalized, dir.magnitude + .3f, ~0, QueryTriggerInteraction.Collide)
                .OrderBy(h => h.distance).ToArray();
            string hitName = "none";
            bool hitOk = false;
            foreach (var h in hits)
            {
                if (h.collider == null) continue;
                var ct = h.collider.transform;
                if (rig != null && (ct.IsChildOf(rig) || ct == rig)) continue;
                if (head != null && (ct == head || ct.IsChildOf(head))) continue;
                if (evaRootT != null && (ct.IsChildOf(evaRootT) || ct == evaRootT)) continue;
                hitName = h.collider.name;
                hitOk = string.IsNullOrEmpty(expected) || hitName.Contains(expected);
                break;
            }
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

        static IEnumerator TravelTo(Vector3 target, float stopDistance, string label)
        {
            var rails = UnityEngine.Object.FindObjectsOfType<EVAHandrail>()
                .Where(r => r != null && r.Role == EVAHandrailRole.ExteriorHandrail)
                .OrderBy(r => Vector3.Distance(r.AnchorTransform.position, target)).ToArray();
            bool clickedRail = false;
            foreach (var rail in rails)
            {
                if (rail.Interactable == null) continue;
                var rc = rail.Interactable.GetComponentInChildren<Collider>();
                Vector3 rp = rc ? rc.transform.position : rail.Interactable.transform.position;
                Look(rp);
                yield return null;
                if (!LineOfSightFirst(rp, rc ? rc.name : null)) continue;
                Step(label + " 点扶手 " + rail.DisplayLabel + " d=" + Vector3.Distance(head.position, rp).ToString("F2"));
                yield return ClickTarget(rp, label + " 真实点扶手 " + rail.DisplayLabel, rc ? rc.name : null, null);
                clickedRail = true;
                yield return .7f;
                yield return .7f;
                break;
            }
            if (!clickedRail) Step(label + " 无可见扶手，直接玩家移动");
            loco.SetJetpackEnabled(true);
            float t = 0f;
            while (Vector3.Distance(head.position, target) > stopDistance && t < 10f)
            {
                Look(target);
                Vector3 d = target - head.position;
                loco.ApplyJetpackThrust(new Vector3(0f, Mathf.Clamp(d.y, -.3f, .3f), 1f), .05f);
                t += .05f;
                yield return .05f;
            }
            loco.SetJetpackEnabled(false);
            var v = loco.CurrentVelocity;
            if (v.magnitude > .03f)
            {
                var b = cam.transform;
                var local = new Vector3(Vector3.Dot(-v.normalized, b.right), Vector3.Dot(-v.normalized, Vector3.up), Vector3.Dot(-v.normalized, b.forward));
                loco.SetJetpackEnabled(true);
                loco.ApplyJetpackThrust(local.normalized, .3f);
                loco.SetJetpackEnabled(false);
                yield return .35f;
            }
            yield return .25f;
            float finalDist = Vector3.Distance(head.position, target);
            Step(label + " 落点 d=" + finalDist.ToString("F2") + " t=" + t.ToString("F2"));
            Check(finalDist <= stopDistance + 1.0f, label + " 可达（真实移动后距离 " + finalDist.ToString("F2") + "）");
            Step(label + " 系绳 " + tether.CurrentDistance.ToString("F2") + "m");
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

        static bool LineOfSightFirst(Vector3 world, string expected)
        {
            if (!cam) return false;
            Vector3 dir = world - cam.transform.position;
            var hits = Physics.RaycastAll(cam.transform.position, dir.normalized, dir.magnitude + .3f, ~0, QueryTriggerInteraction.Collide)
                .OrderBy(h => h.distance).ToArray();
            foreach (var h in hits)
            {
                if (h.collider == null) continue;
                var ct = h.collider.transform;
                if (rig != null && (ct.IsChildOf(rig) || ct == rig)) continue;
                if (head != null && (ct == head || ct.IsChildOf(head))) continue;
                if (evaRootT != null && (ct.IsChildOf(evaRootT) || ct == evaRootT)) continue;
                return string.IsNullOrEmpty(expected) || h.collider.name.Contains(expected);
            }
            return false;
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
            cam.targetTexture = rt;
            cam.Render();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Docs/verify/stage4_quick"));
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
