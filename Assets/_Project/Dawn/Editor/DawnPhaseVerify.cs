using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

namespace SpaceStationVR.Dawn.EditorTools
{
    public static class DawnPhaseVerify
    {
        const string Key = "DawnPhase.Armed";

        public static void BatchColdStart() => StartRun(true);
        public static void BatchRun() => StartRun(false);

        static void StartRun(bool coldOnly)
        {
            SessionState.SetBool("DawnPhase.ColdOnly", coldOnly);
            if (!Application.isBatchMode) return;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            SessionState.SetBool(Key, true);
            EditorApplication.playModeStateChanged -= OnState;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void Init()
        {
            if (!SessionState.GetBool(Key, false)) return;
            EditorApplication.playModeStateChanged -= OnState;
            EditorApplication.playModeStateChanged += OnState;
        }

        public static void BatchVerifyStatic()
        {
            var log = new StringBuilder();
            int fail = 0;
            void Check(bool ok, string message)
            {
                log.AppendLine((ok ? "PASS  " : "FAIL  ") + message);
                if (!ok)
            {
                fail++;
                Debug.Log("[DawnPhase] FAIL "+message);
            }
            }

            var manifest = Resources.Load<TextAsset>("FlightControl/manifest");
            Check(manifest != null, "飞控语音清单 manifest 已导入");
            int lines = 0;
            if (manifest)
            {
                foreach (var raw in manifest.text.Split('\n'))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    var parts = line.Split('|');
                    if (parts.Length < 3) continue;
                    lines++;
                    var clip = Resources.Load<AudioClip>("FlightControl/" + parts[0]);
                    bool audible = false;
                    float rms = 0f;
                    if (clip && clip.samples > 0)
                    {
                        var buffer = new float[clip.samples * clip.channels];
                        if (clip.GetData(buffer, 0))
                        {
                            double sum = 0;
                            for (int i = 0; i < buffer.Length; i++) sum += buffer[i] * buffer[i];
                            rms = (float)Math.Sqrt(sum / buffer.Length);
                            audible = rms > .005f;
                        }
                    }
                    Check(clip != null && clip.length > .8f && audible,
                        "语音片段 " + parts[0] + " 时长 " + (clip ? clip.length.ToString("F2") : "缺失") + " RMS " + rms.ToString("F3"));
                }
            }
            Check(lines >= 30, "中文语音条目数 >= 30（实际 " + lines + "）");
            Check(File.Exists(Path.Combine(Application.dataPath, "_Project", "Dawn", "Resources", "FlightControl", "window_guide.wav")),
                "开窗引导语音已生成");

            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            var stations = UnityEngine.Object.FindObjectsOfType<RepairStation>(true);
            Check(stations.Length == 3, "MainStation 存在 3 个 RepairStation（实际 " + stations.Length + "）");
            foreach (var id in new[] { "Power", "LifeSupport", "BioLab" })
            {
                var st = stations.FirstOrDefault(s => s.StationId == id);
                Check(st != null, "站点 " + id + " 存在");
                if (!st) continue;
                Check(st.GetComponentInChildren<XRSocketInteractor>(true) != null, "站点 " + id + " 有插槽");
                var restart = st.GetComponentsInChildren<XRBaseInteractable>(true)
                    .FirstOrDefault(x => x.name.Contains("Restart") || x.name.Contains("Launch"));
                Check(restart != null, "站点 " + id + " 有重启/启动控件");
            }
            var mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            Check(mission != null && mission.shutters != null && mission.shutters.Length == 2, "舷窗上下遮板已序列化");
            Check(mission != null && mission.cabinLights != null && mission.cabinLights.Count == 4, "4 盏舱灯已序列化");
            Check(mission != null && mission.GetType().GetMethod("TryOpenWindow") != null, "整局只开一次窗的入口存在");
            Check(mission != null && mission.GetType().GetMethod("GetStage") != null, "站点阶段（故障/已接入/在线）接口存在");
            foreach (var prop in new[] { "Prop_BatteryCell", "Prop_O2Filter", "Prop_SpacePlantBox" })
            {
                var go = GameObject.Find(prop);
                Check(go != null && go.GetComponent<ZeroGProp>() != null, "道具 " + prop + " 带 ZeroGProp");
            }
            var eva = GameObject.Find("EVA_SystemRoot");
            Check(eva != null && eva.GetComponent<EVAInspectController>() != null, "EVA 巡检控制器仍在场景中");
            Check(eva != null && eva.GetComponent<EVAAirlockSequence>() != null, "气闸序列仍在场景中");
            Check(typeof(EVADesktopPreviewController).GetMethod("TryDispatchRay") != null, "桌面控制器提供真实射线分发入口");
            foreach (var script in new[] { "PhaseBinder.cs", "StationOps.cs", "GuidanceDirector.cs", "ViewAndReturnDirector.cs", "CabinPowerCascade.cs", "FlightControlVoice.cs", "DawnAudio.cs", "DawnFonts.cs" })
                Check(File.Exists(Path.Combine(Application.dataPath, "_Project", "Dawn", script)), "脚本存在：" + script);
            Check(GameObject.Find("VR_Player_Rig") != null, "玩家出生载体存在");
            Check(scene.IsValid(), "MainStation 场景可打开");

            log.AppendLine(fail == 0 ? "结论：静态检查全部通过 ✔" : "结论：" + fail + " 项失败 ✘");
            Debug.Log("[DawnPhase] 静态检查\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(fail == 0 ? 0 : 1);
        }

        static void OnState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            var host = new GameObject("DawnPhaseVerifyDriver");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<DawnPhaseVerifyDriver>().Begin();
        }

        internal static void Finish(bool ok)
        {
            SessionState.SetBool(Key, false);
            EditorApplication.playModeStateChanged -= OnState;
            Debug.Log("[DawnPhase] PHASE PASS=" + ok);
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }

    public sealed class DawnPhaseVerifyDriver : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        readonly List<string> errors = new List<string>();
        int fail;
        int shots;
        PhaseBinder binder;
        StationMissionManager mission;
        HoloUIManager holo;
        EVADesktopPreviewController desktop;
        EVAAirlockSequence airlock;
        EVAInspectController inspect;
        EVASuitController suit;
        EVARoboticArmRide arm;
        PatrolRoute patrol;
        XRInteractionManager xr;
        Transform rig;
        Transform eye;

        public void Begin() => StartCoroutine(Run());

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;

        void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(type + ": " + condition);
        }

        void Check(bool ok, string message)
        {
            log.AppendLine((ok ? "PASS  " : "FAIL  ") + message);
            if(!ok)
            {
                fail++;
                Debug.Log("[PhaseMismatch] "+message);
            }
        }

        IEnumerator WaitFor(Func<bool> condition, float timeout, string label)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition() && Time.realtimeSinceStartup - start < timeout) yield return null;
            if (!condition()) Check(false, label + "（超时 " + timeout + "s）");
        }

        IEnumerator Run()
        {
            StartCoroutine(Watchdog(1140f));
            yield return new WaitForSeconds(1.5f);
            binder = PhaseBinder.Instance;
            Check(binder != null, "PhaseBinder 已安装");
            if (!binder) { Finish(false); yield break; }
            yield return WaitFor(() => binder.Ready, 15f, "三阶段增强装配完成");
            mission = StationMissionManager.Instance;
            holo = FindObjectOfType<HoloUIManager>();
            desktop = FindObjectOfType<EVADesktopPreviewController>();
            suit = FindObjectOfType<EVASuitController>();
            arm = FindObjectOfType<EVARoboticArmRide>();
            xr = FindObjectOfType<XRInteractionManager>();
            patrol = FindObjectOfType<PatrolRoute>();
            var evaRoot = GameObject.Find("EVA_SystemRoot");
            airlock = evaRoot ? evaRoot.GetComponent<EVAAirlockSequence>() : null;
            inspect = evaRoot ? evaRoot.GetComponent<EVAInspectController>() : null;
            var rigGo = GameObject.Find("VR_Player_Rig");
            rig = rigGo ? rigGo.transform : null;
            eye = Camera.main ? Camera.main.transform : null;
            Check(mission && holo && desktop && airlock && inspect && suit && arm && xr && rig && eye, "任务/UI/桌面输入/EVA/相机引用齐全");
            if (!mission || !holo || !desktop || !rig || !eye) { Finish(false); yield break; }

            var dawn = FindObjectOfType<DawnSequence>();
            yield return WaitFor(() => dawn == null || !dawn.Opening, 20f, "睡眠舱打开并恢复站位");
            yield return new WaitForSeconds(.8f);

            Check(!mission.openWindowOnAllFixed, "完整模式关闭了“全修复即自动开窗”");
            Check(!mission.IsMissionRunning && !mission.CanOpenWindow, "开局未计时且舷窗不可开");
            Check(binder.Voice && binder.Voice.ClipCount >= 32, "飞控语音片段已加载（" + (binder.Voice ? binder.Voice.ClipCount : 0) + " 条）");
            Check(binder.Ops && binder.Ops.Stations.Count == 3, "三个站点操作实例就绪");
            Check(binder.Cascade && binder.Cascade.SectionCount == 3, "复电序列分为三段");
            Check(GameObject.Find("Btn_ShortPatrol") != null, "欢迎页双入口已生成");
            Check(!binder.Ops.RestartEnabled("Power") && !binder.Ops.RestartEnabled("LifeSupport") && !binder.Ops.RestartEnabled("BioLab"),
                "开局三站重启按钮均被前置条件锁住");
            Check(typeof(EVADesktopPreviewController).GetMethod("TryDispatchRay") != null, "射线分发入口可调用");
            Capture("01_wake", new Vector3(0f, .35f, 2.1f), new Vector3(1.5f, .1f, .4f));

            VerifyIgnitionCaps();
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"-phaseShort") >= 0)
            {
                yield return ShortContract();
                Check(errors.Count == 0,"短版 Console 无 Error/Exception");
                var target=Path.Combine(ProjectRoot,"Builds","OrbitVerification","phase","short-mode.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllText(target,log.ToString(),new UTF8Encoding(false));
                Debug.Log("[DawnPhase] Short contract\n"+log);
                Finish(fail==0);
                yield break;
            }
            bool skipCold=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-phaseWarm")>=0;
            if(!skipCold) yield return ColdStartBattery();
            else log.AppendLine("Warm test only. The separate four cold-start waits were skipped.");
            if (SessionState.GetBool("DawnPhase.ColdOnly", false))
            {
                SessionState.EraseBool("DawnPhase.ColdOnly");
                Check(errors.Count == 0, "冷启动 Console 无 Error/Exception");
                Debug.Log("[DawnPhase] ColdStart\n" + log);
                Finish(fail == 0);
                yield break;
            }
            Debug.Log("[PhaseSuite] guidance and interactions");
            yield return GuidanceTargeting();
            yield return FeedbackRegression();
            yield return InterruptAndRemove();
            yield return RayOperations();
            yield return WindowContract();
            yield return MidWindowReset();
            yield return EvaResetScenarios();
            Debug.Log("[PhaseSuite] six orders");
            yield return SixOrders();
            yield return ShortContract();
            yield return EarlyReturnRound(0);
            yield return EarlyReturnRound(1);
            yield return EarlyReturnRound(2);
            yield return StaffDemoIsolation();
            yield return HeldPropResetCheck();
            Debug.Log("[PhaseSuite] ten rounds");
            yield return TenConsecutiveRuns();

            Check(errors.Count == 0, "全程 Console 无 Error/Exception（实际 " + errors.Count + "）");
            foreach (var error in errors.Take(8)) log.AppendLine("  错误：" + error);
            log.AppendLine("截图 " + shots + " 张");
            log.AppendLine(fail == 0 ? "结论：三阶段 PlayMode 全部通过 ✔" : "结论：" + fail + " 项失败 ✘");
            Debug.Log("[DawnPhase] PlayMode\n" + log);
            var report = Path.Combine(ProjectRoot, "Builds", "OrbitVerification", "phase", "dawn_phase_report.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllText(report, log.ToString(), new UTF8Encoding(false));
            Finish(fail == 0);
        }

        // ================================================================ 0b) 真人反馈回归
        IEnumerator FeedbackRegression()
        {
            var power = binder.Ops.Find("Power");
            var battery = GameObject.Find("Prop_BatteryCell").GetComponent<XRGrabInteractable>();
            var batteryStand = new Vector3(.5f, -1.55f, -1.2f);
            var powerFront = new Vector3(.1f, -1.55f, .285f);
            var powerLook = new Vector3(1.42f, -.2f, .285f);
            var breakerFront = new Vector3(.1f, -1.55f, 1.02f);
            var breakerLook = new Vector3(1.42f, -.25f, 1.02f);
            var breaker = binder.Ops.ExtraTransform("Power").position;
            var redButton = power.restart.transform.position;

            // A. 正面机位：未插入时按合闸/红钮只提示，不推进、不丢件
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            mission.RestartMission();
            yield return new WaitForSeconds(.25f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            Stand(breakerFront, breakerLook);
            Check(ClickScreenAt(breaker), "正面：未插入时点到合闸手柄");
            yield return new WaitForSeconds(.45f);
            Check(!mission.IsPowerFixed && !binder.Ops.IsStandby("Power"), "未插入合闸不推进修复");
            Check(!binder.Voice.LastSubtitle.Contains("先接入") && !mission.IsPowerFixed, "未插入合闸静默不推进（无自动提示）");
            ClickScreenAt(redButton);
            yield return new WaitForSeconds(.45f);
            Check(!mission.IsPowerFixed && !binder.Ops.IsStandby("Power"), "未插入按红钮不推进");
            Check(!mission.IsPowerFixed, "未插入按红钮不推进（无自动提示）");
            Capture("14b_front_controls", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);
            var wrench = GameObject.Find("Ambient_Wrench_Power");
            if (wrench)
            {
                Stand(new Vector3(.1f, -1.55f, .3f), wrench.transform.position);
                Check(ClickCenterAt(wrench.transform.position), "杂物扳手：真实悬停/轻拨命中");
                yield return new WaitForSeconds(.2f);
            }

            // B. 同一正面机位：抓电池 → 持件误按红钮 → 插入 → 红钮等效合闸
            Stand(batteryStand, battery.transform.position);
            yield return null;
            Check(ClickCenterAt(battery.transform.position), "正面：真实鼠标抓起电池");
            Check(desktop.HoveredColliderForTests != null, "电池悬停命中");
            yield return new WaitForSeconds(.2f);
            Check(desktop.HeldProp == battery, "电池在桌面手中");
            Stand(powerFront, powerLook);
            ClickScreenAt(redButton);
            yield return new WaitForSeconds(.45f);
            Check(!mission.IsPowerFixed && desktop.HeldProp == battery, "持件误按红钮不推进也不丢件");
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(power.socket.transform.position), "正面：真实鼠标点能源插槽");
            yield return new WaitForSeconds(.4f);
            for (int i = 0; i < 5; i++) yield return null;
            Check(battery.GetComponent<ZeroGProp>().IsInserted && binder.Ops.IsStandby("Power"), "电池真正入槽并稳定保持");
            Check(power.socket.firstInteractableSelected != null &&
                  power.socket.firstInteractableSelected.transform == battery.transform, "插槽选中的是这枚电池");
            Capture("13_insert_success", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);

            Stand(powerFront, powerLook);
            yield return TuneDevice(power,true);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(redButton), "正面：点显眼红钮");
            yield return WaitFor(() => mission.IsPowerFixed, 4f, "红钮等效合闸");
            Check(mission.IsPowerFixed && mission.FixedCount == 1, "红钮走同一合闸/复电流程并完成");
            Check(binder.Cascade.Running || binder.Cascade.Done, "红钮合闸也触发逐舱复电");
            Capture("14_red_button_close", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);

            // C. 重置后同一正面机位：插入 → 合闸手柄
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            Stand(batteryStand, battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "手柄路径：抓起电池");
            yield return new WaitForSeconds(.2f);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(power.socket.transform.position), "手柄路径：插入电池");
            yield return new WaitForSeconds(.4f);
            yield return TuneDevice(power,true);
            Stand(breakerFront, breakerLook);
            Check(ClickScreenAt(breaker), "手柄路径：正面点合闸手柄");
            yield return WaitFor(() => mission.IsPowerFixed, 3.5f, "手柄合闸完成");
            Check(mission.IsPowerFixed, "正面手柄合闸无需侧移");

            // D. 反向自动转正；拔出再插
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            Stand(batteryStand, battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "反向测试：抓起电池");
            yield return new WaitForSeconds(.2f);
            var attach = power.socket.attachTransform ? power.socket.attachTransform : power.socket.transform;
            battery.transform.rotation = attach.rotation * Quaternion.Euler(0f, 0f, 180f);
            var brb = battery.GetComponent<Rigidbody>();
            if (brb) { if (!brb.isKinematic) { brb.velocity = Vector3.zero; brb.angularVelocity = Vector3.zero; } brb.rotation = battery.transform.rotation; }
            Check(desktop.TryInsertHeldPropIntoSocket(power.socket) && battery.GetComponent<ZeroGProp>().IsInserted, "反向自动转正并一次插入成功");
            Check(desktop.LastInsertAutoTurned && desktop.HeldProp == null, "反向自动转正且零件离手");
            Check(!binder.Voice.LastSubtitle.Contains("装反") && !binder.Voice.LastSubtitle.Contains("先接入"),
                "自动纠正后不显示装反/步骤提示");
            Capture("12_insert_reverse", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);
            xr.SelectExit((IXRSelectInteractor)power.socket, (IXRSelectInteractable)battery);
            var away = power.socket.transform.position + new Vector3(-.6f, 0f, -.7f);
            if (brb) { if (!brb.isKinematic) { brb.velocity = Vector3.zero; brb.angularVelocity = Vector3.zero; } brb.position = away; }
            battery.transform.position = away;
            yield return new WaitForSeconds(.4f);
            Stand(new Vector3(away.x, -1.55f, away.z - .8f), battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "拔出后重新抓起");
            yield return new WaitForSeconds(.2f);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(power.socket.transform.position), "拔出后重新插入");
            yield return new WaitForSeconds(.4f);
            Check(battery.GetComponent<ZeroGProp>().IsInserted && binder.Ops.IsStandby("Power"), "拔出再插仍然成功");

            // E. 触及范围：近可用、远不可、边界、遮挡
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            Stand(breakerFront, breakerLook);
            Check(ClickScreenAt(breaker), "近距离操作允许");
            yield return new WaitForSeconds(.4f);
            Check(!desktop.LastActionBlockedByReach && !mission.IsPowerFixed, "近距离操作被接受（无自动提示）");

            Stand(new Vector3(0f, -1.55f, 5.2f), breaker);
            bool farHit = ClickScreenAt(breaker);
            yield return new WaitForSeconds(.4f);
            Check(!mission.IsPowerFixed && !binder.Ops.IsStandby("Power") && desktop.HeldProp == null,
                "远距离/隔墙不能操作工位");
            Check(!farHit || desktop.LastActionBlockedByReach, "远距离命中时被触及范围拦截");
            Capture("11_reach_too_far", new Vector3(0f, -.15f, 5.2f), breaker, 62f);

            var breakerCol = power.extra.interactable.GetComponentInChildren<Collider>();
            var probeEye = new GameObject("ReachProbeEye").transform;
            probeEye.position = breakerCol.bounds.center + Vector3.forward * 1.2f;
            Check(PhysicalReach.DesktopCanReach(probeEye, breakerCol), "1.2 米边界内允许");
            probeEye.position = breakerCol.bounds.center + Vector3.forward * 1.6f;
            Check(!PhysicalReach.DesktopCanReach(probeEye, breakerCol), "1.6 米边界外拒绝");
            Destroy(probeEye.gameObject);

            // F. VR 射线：左右手近/远、物理按钮/召回/扶手拦截；零件过滤器
            var rayL = new GameObject("ReachRayL").AddComponent<XRRayInteractor>();
            var rayR = new GameObject("ReachRayR").AddComponent<XRRayInteractor>();
            rayL.interactionLayers = battery.interactionLayers;
            rayR.interactionLayers = battery.interactionLayers;
            var propFilter = battery.GetComponent<IXRSelectFilter>();
            rayL.transform.position = battery.transform.position + Vector3.forward * 4f;
            Check(propFilter != null && !propFilter.Process(rayL, battery), "VR 左手 4 米外不能抓件");
            rayL.transform.position = battery.transform.position + Vector3.forward * .5f;
            Check(propFilter != null && propFilter.Process(rayL, battery), "VR 左手臂长内可抓件");
            rayR.transform.position = battery.transform.position + Vector3.left * 2.0f;
            Check(propFilter != null && !propFilter.Process(rayR, battery), "VR 右手 1.4 米外不能抓件");
            rayR.transform.position = battery.transform.position + Vector3.right * .5f;
            Check(propFilter != null && propFilter.Process(rayR, battery), "VR 右手臂长内可抓件");

            var breakerGate = power.extra.interactable.GetComponent<ReachGate>();
            var restartGate = power.restart.GetComponent<ReachGate>();
            var recallGate = power.recall.GetComponent<ReachGate>();
            Check(breakerGate != null && restartGate != null && recallGate != null, "合闸/红钮/召回都挂了触及拦截");
            rayL.transform.position = breakerCol.bounds.center + Vector3.forward * 4f;
            Check(!breakerGate.Process(rayL, power.extra.interactable), "VR 远处不能按合闸");
            rayL.transform.position = breakerCol.bounds.center + Vector3.forward * .5f;
            Check(breakerGate.Process(rayL, power.extra.interactable), "VR 近处可合闸");
            var restartCol = power.restart.GetComponentInChildren<Collider>();
            rayR.transform.position = restartCol.bounds.center + Vector3.forward * 4f;
            Check(!restartGate.Process(rayR, power.restart), "VR 远处不能按红钮");
            rayR.transform.position = restartCol.bounds.center + Vector3.forward * .5f;
            Check(restartGate.Process(rayR, power.restart), "VR 近处可按红钮");
            var rail = FindObjectOfType<StationInteriorHandrail>(true);
            Check(rail != null && rail.Interactable != null && rail.Interactable.GetComponent<ReachGate>() != null, "室内扶手挂了触及拦截");
            if (rail != null && rail.Interactable != null)
            {
                var railGate = rail.Interactable.GetComponent<ReachGate>();
                var railCol = rail.Interactable.GetComponentInChildren<Collider>();
                rayR.transform.position = railCol.bounds.center + Vector3.forward * 4f;
                Check(!railGate.Process(rayR, rail.Interactable), "VR 远处不能抓室内扶手");
                rayR.transform.position = railCol.bounds.center + Vector3.forward * .5f;
                Check(railGate.Process(rayR, rail.Interactable), "VR 近处可抓室内扶手");
            }
            Destroy(rayL.gameObject);
            Destroy(rayR.gameObject);
            Check(FindObjectsOfType<XRDirectInteractor>(true).Length >= 2, "VR 双手直接交互器存在");

            // G. 键盘：远处泄压/穿服被拒，走近后允许
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            suit.EquipAllImmediate();
            yield return new WaitForSeconds(.2f);
            Check(!desktop.TryDepressurizeHotkey(), "键盘：远处泄压被拒");
            Check(airlock.CurrentState == EVAAirlockState.PressurizedIndoors, "键盘：远处泄压未改变状态");
            Stand(new Vector3(-.65f, -1.55f, 6.48f), new Vector3(-1.22f, -.14f, 7.68f));
            Check(desktop.IsAirlockAnchorInReach(airlock.DepressurizeButtonTransform), "键盘：气闸旁触及允许");
            Check(!desktop.IsAirlockAnchorInReach(new GameObject("FarAnchor").transform), "键盘：远锚点不可达");
            yield return new WaitForSeconds(.2f);
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            Stand(new Vector3(0f, -1.55f, 8.15f), new Vector3(0f, -.3f, 8.9f));
            Check(desktop.TryEquipSuitHotkey(), "键盘：整备架旁穿服允许");
            suit.UnequipAll();
            mission.RestartMission();

            // I. VR 路径：泄压按钮 activated、穿服架/头盔、舱壁遮挡
            var depBtn = airlock.DepressurizeButtonTransform ? airlock.DepressurizeButtonTransform.GetComponent<XRBaseInteractable>() : null;
            var depGate = depBtn ? depBtn.GetComponent<ReachGate>() : null;
            Check(depBtn != null && depGate != null, "泄压按钮挂了触及拦截");
            var airRay = new GameObject("AirlockReachRay").AddComponent<XRRayInteractor>();
            airRay.transform.position = airlock.DepressurizeButtonTransform.position + Vector3.forward * 3f;
            Check(depGate != null && !depGate.Process(airRay, depBtn), "VR 远处泄压按钮被拒");
            airRay.transform.position = airlock.DepressurizeButtonTransform.position + Vector3.forward * .4f;
            Check(depGate != null && depGate.Process(airRay, depBtn), "VR 近处泄压按钮允许");
            airRay.transform.position = airlock.DepressurizeButtonTransform.position + Vector3.forward * 3f;
            depBtn.activated.Invoke(new ActivateEventArgs { interactorObject = airRay });
            yield return null;
            Check(airlock.CurrentState == EVAAirlockState.PressurizedIndoors, "远处 activated 泄压不改变状态");
            Destroy(airRay.gameObject);

            bool suitGate = false, helmetGate = false;
            foreach (var t in FindObjectsOfType<Transform>(true))
            {
                if (t.name == "EVA_Suit_Equip_Trigger" || t.name == "EVA_Suit_Display")
                    foreach (var i in t.GetComponentsInChildren<XRBaseInteractable>(true))
                        if (i.GetComponent<ReachGate>()) suitGate = true;
                if (t.name == "EVA_Helmet_Prop" || t.name == "EVA_Helmet_Grab_Attach")
                    foreach (var i in t.GetComponentsInChildren<XRBaseInteractable>(true))
                        if (i.GetComponent<ReachGate>()) helmetGate = true;
            }
            Check(suitGate && helmetGate, "穿服架与头盔都挂了触及拦截");

            var wallGate = power.extra.interactable.GetComponent<ReachGate>();
            var wallCol = power.extra.interactable.GetComponentInChildren<Collider>();
            var wallRay = new GameObject("WallReachRay").AddComponent<XRRayInteractor>();
            wallRay.transform.position = wallCol.bounds.center + Vector3.forward * .5f;
            var targetPoint = wallCol.ClosestPoint(wallRay.transform.position);
            var mid = Vector3.Lerp(wallRay.transform.position, targetPoint, .5f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestCabinWall"; wall.layer = 2;
            wall.transform.position = mid;
            wall.transform.localScale = new Vector3(.25f, .25f, .06f);
            Physics.SyncTransforms();
            Check(wallGate != null && !wallGate.Process(wallRay, power.extra.interactable), "同距离有舱壁时拒绝");
            wall.GetComponent<Collider>().enabled = false;
            Physics.SyncTransforms();
            var cabinet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabinet.name = "TestCabinet"; cabinet.layer = 0;
            cabinet.transform.position = mid;
            cabinet.transform.localScale = new Vector3(.25f, .25f, .06f);
            Physics.SyncTransforms();
            Check(wallGate != null && wallGate.Process(wallRay, power.extra.interactable), "同距离柜体不误挡");
            Destroy(wall); Destroy(cabinet); Destroy(wallRay.gameObject);

            // H. 短版：插入即就绪，红钮重启
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickStart();
            yield return new WaitForSeconds(.4f);
            Stand(batteryStand, battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "短版：抓起电池");
            yield return new WaitForSeconds(.2f);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(power.socket.transform.position), "短版：插入电池");
            yield return new WaitForSeconds(.4f);
            Check(binder.Ops.IsStandby("Power") && mission.GetStage(0) == StationMissionManager.StationStage.Ready,
                "短版插入即就绪");
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(power.restart.transform.position), "短版：同一机位屏幕坐标点红钮");
            yield return WaitFor(() => mission.IsPowerFixed, 2.5f, "短版红钮重启");
            Check(mission.IsPowerFixed, "短版红钮完成重启");

            mission.RestartMission();
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            yield return new WaitForSeconds(.25f);
        }

        // ================================================================ 0c) 冷启动/开场等待/电池停靠
        void VerifyIgnitionCaps()
        {
            Physics.SyncTransforms();
            foreach (var rs in FindObjectsOfType<RepairStation>(true))
            {
                var btn = rs.GetComponentsInChildren<XRBaseInteractable>(true)
                    .FirstOrDefault(x => x && (x.name.Contains("Restart") || x.name.Contains("Launch")));
                var station = binder.Ops.Find(rs.StationId);
                var hardware = FindObjectOfType<OrbitHardware>();
                var cap = hardware && station != null ? hardware.IgnitionCap(station.index) : null;
                var face = cap ? cap.GetComponent<MeshRenderer>() : null;
                var hit = btn ? btn.GetComponent<Collider>() : null;
                bool visible = face && face.enabled && face.gameObject.activeInHierarchy && face.bounds.size.sqrMagnitude > .01f;
                bool aligned = visible && hit && hit.enabled && hit.gameObject.activeInHierarchy
                    && Vector3.Distance(hit.bounds.center, face.bounds.center) < .015f
                    && hit.bounds.Contains(face.bounds.center);
                bool reachable = aligned && hit.Raycast(new Ray(face.bounds.center + cap.forward * .35f, -cap.forward), out _, .38f);
                Check(visible, rs.StationId + " 立体启动键已显示");
                Check(aligned, rs.StationId + " 启动键中心在交互区内且偏差小于 15 mm");
                Check(reachable, rs.StationId + " 启动键正面射线命中交互体");
            }
        }

        IEnumerator ColdStartBattery()
        {
            var battery = GameObject.Find("Prop_BatteryCell").GetComponent<XRGrabInteractable>();
            var filter = GameObject.Find("Prop_O2Filter").GetComponent<XRGrabInteractable>();
            var box = GameObject.Find("Prop_SpacePlantBox").GetComponent<XRGrabInteractable>();
            var batteryStand = new Vector3(.5f, -1.55f, -1.2f);
            var powerFront = new Vector3(.1f, -1.55f, .285f);
            var powerLook = new Vector3(1.42f, -.2f, .285f);
            var powerStation = FindObjectsOfType<RepairStation>(true).FirstOrDefault(r => r.StationId == "Power");
            var powerSocket = powerStation ? powerStation.GetComponentInChildren<XRSocketInteractor>(true) : null;
            var powerRestart = powerStation
                ? powerStation.GetComponentsInChildren<XRBaseInteractable>(true)
                    .FirstOrDefault(x => x && (x.name.Contains("Restart") || x.name.Contains("Launch")))
                : null;
            Check(powerStation && powerSocket && powerRestart, "冷启动：能源站实体控件可用");
            Check(!desktop.isActiveAndEnabled || desktop.GetType().GetMethod("ShowToast") == null, "无自动悬停/顶部提示实现");
            Check(!holo.powerStateText.text.Contains("靠近") && !holo.powerStateText.text.Contains("取电池"),
                "HUD 只显示状态，无手把手提示");
            if (powerStation == null || powerSocket == null || powerRestart == null)
            {
                Finish(false);
                yield break;
            }

            // 冷启动：先不启动任务，等 61 秒，零件必须仍停在可见出生点，不漂走/不入槽。
            yield return new WaitForSeconds(61f);
            Check(!mission.IsMissionRunning, "开场等待期间未启动任务");
            foreach (var pair in new[] { ("电池", battery), ("滤芯", filter), ("培养盒", box) })
            {
                var zg = pair.Item2.GetComponent<ZeroGProp>();
                var rend = pair.Item2.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r && r.enabled && r.bounds.size.sqrMagnitude>.0025f);
                Check(pair.Item2.gameObject.activeInHierarchy && rend && rend.enabled, pair.Item1 + " 开局可见（渲染开启）");
                Check(zg.IsDocked && !zg.IsInserted && !zg.IsRecalling, pair.Item1 + " 首次抓取前停靠、未入槽、未召回");
                Check(Vector3.Distance(pair.Item2.transform.position, zg.SpawnPosition) < .05f, pair.Item1 + " 61 秒后仍在出生点");
            }

            Stand(batteryStand, battery.transform.position);
            var vp = Camera.main.WorldToViewportPoint(battery.transform.position);
            Check(vp.z > 0f && vp.x > .05f && vp.x < .95f && vp.y > .05f && vp.y < .95f, "电池在玩家正面视野内");
            Capture("15_cold_battery_spawn", new Vector3(.5f, -.19f, -1.2f), battery.transform.position, 60f);

            // 完整版：进入任务后再等 61 秒，仍从同一正面机位真实抓取/插入/红钮。
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            yield return new WaitForSeconds(61f);
            Stand(batteryStand, battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "冷启动完整版：真实鼠标抓起电池");
            yield return new WaitForSeconds(.2f);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(powerSocket.transform.position), "冷启动完整版：屏幕坐标点插槽插入");
            yield return new WaitForSeconds(.4f);
            Check(!mission.IsPowerFixed && powerSocket.hasSelection, "冷启动完整版：电池在插槽中");
            Check(binder.Ops.Find("Power").console.Metric.Contains("负载") && mission.Shift.Consumption>mission.Shift.Capacity, "读数屏说明电池超载");
            var deck = binder.Ops.Find("Power").console;
            Check(ClickScreenAt(powerRestart.transform.position), "超载时点击红钮");
            yield return new WaitForSeconds(.48f);
            Check(!mission.IsPowerFixed && !powerStation.OperationReady, "不能越过限供保护");
            Check(ClickScreenAt(deck.Key(2).position), "点击相机开关卸载");
            yield return new WaitForSeconds(.3f);
            Check(mission.Shift.Powered && !mission.Shift.EarthMission, "保留风机和补光后满足上限");
            Capture("16_cold_full_front_ready", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);
            Check(ClickScreenAt(powerRestart.transform.position), "冷启动完整版：同一机位屏幕坐标点原圆座红钮");
            Check(desktop.HoveredColliderForTests && desktop.HoveredColliderForTests.name.Contains("Restart"),
                "红钮指针命中（不被电池/插槽截走）");
            yield return WaitFor(() => mission.IsPowerFixed, 4f, "冷启动完整版：红钮合闸完成");
            Check(mission.IsPowerFixed, "冷启动完整版：能源修复");
            Capture("17_cold_full_front_closed", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);

            // 短版：跨局后重新冷启动等待，电池仍可见可抓，插入即就绪，红钮重启。
            mission.RestartMission();
            yield return new WaitForSeconds(61f);
            Stand(batteryStand, battery.transform.position);
            Check(battery.GetComponent<ZeroGProp>().IsDocked &&
                  Vector3.Distance(battery.transform.position, battery.GetComponent<ZeroGProp>().SpawnPosition) < .05f,
                "跨局后电池仍停在出生点");
            holo.OnClickStart();
            yield return new WaitForSeconds(.4f);
            yield return new WaitForSeconds(61f);
            Stand(batteryStand, battery.transform.position);
            Check(ClickCenterAt(battery.transform.position), "冷启动短版：真实鼠标抓起电池");
            yield return new WaitForSeconds(.2f);
            Stand(powerFront, powerLook);
            Check(ClickScreenAt(powerSocket.transform.position), "冷启动短版：屏幕坐标点插槽插入");
            yield return new WaitForSeconds(.4f);
            Check(powerStation.IsModuleInserted && mission.GetStage(0) == StationMissionManager.StationStage.Ready, "冷启动短版：插入即就绪");
            Capture("18_cold_short_front_ready", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);
            Check(ClickScreenAt(powerRestart.transform.position), "冷启动短版：同一机位屏幕坐标点红钮");
            yield return WaitFor(() => mission.IsPowerFixed, 2.5f, "冷启动短版：红钮重启完成");
            Check(mission.IsPowerFixed, "冷启动短版：能源修复");
            Capture("19_cold_short_front_closed", new Vector3(.1f, -.19f, .285f), new Vector3(1.42f, -.2f, .285f), 70f);

            mission.RestartMission();
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            yield return new WaitForSeconds(.25f);
        }

        // ================================================================ 0a) 选站/召回/换站
        IEnumerator GuidanceTargeting()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.25f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return null;
            Check(binder.Guidance.TargetId == "Power" && binder.Guidance.TargetStep == "observe", "默认目标仍是能源站");

            // 跳站取滤芯：未读能源屏、直接抓生保滤芯
            var filter = GameObject.Find("Prop_O2Filter").GetComponent<XRGrabInteractable>();
            Check(desktop.TryDesktopGrabProp(filter), "跳站测试：抓起滤芯");
            yield return new WaitForSeconds(.1f);
            Check(binder.Guidance.TargetId == "LifeSupport", "手持滤芯时引导切到生保站（不再指能源站）");
            Check(!binder.Voice.HasQueued("power_00") && binder.Voice.CurrentId != "power_00", "换站后清掉能源站旧播报");

            // 失手：松开但未插入
            desktop.ReleaseHeldProp(true);
            yield return new WaitForSeconds(.35f);
            var lifeSt = binder.Ops.Find("LifeSupport");
            Check(lifeSt.recall.activeSelf && lifeSt.console.KeyText(1).Contains("召回"), "失手未插入时召回按钮与标签恢复");
            Check(binder.Guidance.TargetId == "LifeSupport", "失手后仍指向生保站");

            // 重新拿起并插入
            Stand(new Vector3(-.5f, -1.55f, -1.55f), filter.transform.position);
            Check(desktop.TryDesktopGrabProp(filter), "跳站测试：再次抓起滤芯");
            yield return null;
            Check(binder.Guidance.TargetStep == "insert", "手持时引导指向插槽");
            Check(ClickCenterAt(SocketAim(lifeSt)), "跳站测试：插入生保滤芯");
            yield return new WaitForSeconds(.35f);
            Check(lifeSt.recall.activeSelf && lifeSt.console.KeyText(1) == "试吹", "插入后中键从召回改为试吹");
            Check(binder.Guidance.TargetId == "LifeSupport" && binder.Guidance.TargetStep == "tune", "插入后指向风量调节");

            // 拔出恢复
            lifeSt.socket.enabled = false;
            if (lifeSt.socket.hasSelection && filter.isSelected) xr.SelectExit((IXRSelectInteractor)lifeSt.socket, (IXRSelectInteractable)filter);
            filter.GetComponent<ZeroGProp>().ReleaseSelection();
            var away = lifeSt.socket.transform.position + new Vector3(-.5f, 0f, -.5f);
            var rb = filter.GetComponent<Rigidbody>();
            if (rb) { if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } rb.position = away; }
            filter.transform.position = away;
            yield return new WaitForSeconds(.45f);
            Check(lifeSt.recall.activeSelf && lifeSt.console.KeyText(1).Contains("召回"), "拔出未插入后召回按钮恢复");
            Check(binder.Guidance.TargetStep == "fetch" || binder.Guidance.TargetStep == "observe", "拔出后引导回到取件/读屏");
            lifeSt.socket.enabled = true;

            // 跳站取培养盒
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            var box = GameObject.Find("Prop_SpacePlantBox").GetComponent<XRGrabInteractable>();
            Check(desktop.TryDesktopGrabProp(box), "跳站测试：抓起培养盒");
            yield return new WaitForSeconds(.1f);
            Check(binder.Guidance.TargetId == "BioLab", "手持培养盒时引导切到实验舱");
            Check(!binder.Voice.HasQueued("power_00") && !binder.Voice.HasQueued("life_00"), "换站后不排队其他站播报");
            desktop.ReleaseHeldProp(true);

            // 同阶段跨站：读生保屏 → 读实验舱屏
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            Stand(new Vector3(-.3f, -1.55f, -1.15f), lifeSt.panel.transform.position);
            yield return LookAt(lifeSt.panel.transform.position, .8f);
            yield return null;
            Check(binder.Guidance.TargetId == "LifeSupport" && binder.Guidance.TargetStep == "fetch", "读生保屏后指向生保");
            var bioSt = binder.Ops.Find("BioLab");
            Stand(new Vector3(.2f, -1.55f, -5.8f), bioSt.panel.transform.position);
            yield return LookAt(bioSt.panel.transform.position, .8f);
            yield return null;
            Check(binder.Guidance.TargetId == "BioLab" && binder.Guidance.TargetStep == "fetch", "同阶段跨站：读实验舱屏后切到实验舱");
            Check(!binder.Voice.HasQueued("life_01") && binder.Voice.CurrentId != "life_01", "同阶段换站清掉生保播报");

            // 重开清干净
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            Check(string.IsNullOrEmpty(binder.Guidance.TargetId) && string.IsNullOrEmpty(binder.Guidance.TargetStep), "重开后引导目标清空");
            Check(binder.Ops.Find("Power").recall.activeSelf && binder.Ops.Find("LifeSupport").recall.activeSelf &&
                  binder.Ops.Find("BioLab").recall.activeSelf, "重开后三站召回按钮恢复");
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return null;
            Check(binder.Guidance.TargetId == "Power", "新一局默认回到能源站");
            mission.RestartMission();
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            yield return new WaitForSeconds(.25f);
        }

        // ================================================================ 0) 动画中断 / 拔出
        IEnumerator InterruptAndRemove()
        {
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            mission.RestartMission();
            yield return new WaitForSeconds(.25f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            var filter = GameObject.Find("Prop_O2Filter").GetComponent<XRGrabInteractable>();
            var st = binder.Ops.Find("LifeSupport");
            Check(desktop.TryDesktopGrabProp(filter), "中断测试：抓起滤芯");
            yield return null;
            Check(desktop.TryInsertHeldPropIntoSocket(st.socket), "中断测试：装入滤芯");
            yield return new WaitForSeconds(.35f);
            Check(binder.Ops.IsStandby("LifeSupport"), "中断测试：进入待机");
            yield return TuneDevice(st,false);
            Stand(new Vector3(-.5f, -1.55f, -1.55f), binder.Ops.ExtraTransform("LifeSupport").position);
            yield return null;
            bool interruptRing = ClickCenterAt(binder.Ops.ExtraTransform("LifeSupport").position);
            yield return new WaitForSeconds(.12f);
            Debug.Log("[FeedbackDbg] ring click=" + interruptRing + " hover=" + (desktop.HoveredColliderForTests ? desktop.HoveredColliderForTests.name : "null") +
                      " standby=" + binder.Ops.IsStandby("LifeSupport") + " animating=" + st.extra.animating);
            Check(st.extra.animating, "锁环动画进行中");
            mission.RestartMission();
            yield return new WaitForSeconds(.5f);
            Check(!st.extra.animating && !binder.Ops.IsStandby("LifeSupport"), "重开中止锁环动画并回到未接入");
            Check(st.extra.pivot.localRotation == st.extra.open, "重开后锁环复位");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Fault, "重开后现场阶段回到故障");
            Check(!binder.Ops.RestartEnabled("LifeSupport"), "重开后重启锁定");

            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            Check(desktop.TryDesktopGrabProp(filter), "拔出测试：抓起滤芯");
            yield return null;
            Check(desktop.TryInsertHeldPropIntoSocket(st.socket), "拔出测试：装入滤芯");
            yield return new WaitForSeconds(.4f);
            if (st.socket.hasSelection && filter.isSelected) xr.SelectExit((IXRSelectInteractor)st.socket, (IXRSelectInteractable)filter);
            st.socket.enabled = false;
            var away = st.socket.transform.position + new Vector3(-.55f, 0f, -.55f);
            var body = filter.GetComponent<Rigidbody>();
            if (body) { if (!body.isKinematic) { body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero; } body.position = away; }
            filter.transform.position = away;
            yield return new WaitForSeconds(.45f);
            st.socket.enabled = true;
            Check(!binder.Ops.IsStandby("LifeSupport"), "拔出后回到未接入");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Fault, "拔出后现场阶段回到故障");
            Check(!binder.Ops.RestartEnabled("LifeSupport"), "拔出后重启锁定");
            Check(mission.FixedCount == 0, "拔出不会误判修复");
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
        }

        // ================================================================ 1) 射线操作 + 误操作
        IEnumerator RayOperations()
        {
            Stand(new Vector3(0f, -1.55f, 2.2f), new Vector3(0f, -.2f, -1.5f));
            mission.RestartMission();
            yield return new WaitForSeconds(.25f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.4f);
            Check(mission.FullPatrol && mission.IsMissionRunning, "完整巡检模式开始计时");
            Check(!mission.IsDiagnosed(0), "未读屏时不记录观察");
            yield return new WaitForSeconds(.2f);
            Check(binder.Guidance.TargetId == "Power" && binder.Guidance.TargetStep == "observe", "引导从读屏开始（不指向未装入的零件）");

            // 未插电池先合闸：不完成，给出“先接电池”提示
            Stand(new Vector3(.85f, -1.55f, 1.85f), new Vector3(1.45f, -.1f, .4f));
            Capture("02b_power_recall", new Vector3(.3f, .38f, 2.1f), new Vector3(1.16f, .1f, 1.3f), 55f);
            bool earlyBreaker = ClickCenterAt(binder.Ops.ExtraTransform("Power").position);
            yield return new WaitForSeconds(.45f);
            Check(!mission.IsPowerFixed && !binder.Ops.IsStandby("Power"), "提前合闸不会完成能源修复");
            Check(!binder.Voice.LastSubtitle.Contains("先接入") && !mission.IsPowerFixed, "提前合闸静默不推进（无自动引导）");

            // 错误零件：氧滤芯对准能源插槽，桌面射线走同一条防呆
            var filter = GameObject.Find("Prop_O2Filter").GetComponent<XRGrabInteractable>();
            var battery = GameObject.Find("Prop_BatteryCell").GetComponent<XRGrabInteractable>();
            Stand(new Vector3(-.35f, -1.55f, -1.55f), filter.transform.position);
            Check(desktop.TryDesktopGrabProp(filter), "桌面控制器抓起氧滤芯");
            Stand(new Vector3(.85f, -1.55f, 1.85f), new Vector3(1.45f, -.1f, .4f));
            ClickCenterAt(new Vector3(1.45f, -.15f, .45f));
            yield return new WaitForSeconds(.2f);
            Check(!binder.Ops.IsStandby("Power") && !mission.IsPowerFixed, "错误零件插入被防呆拦截");
            desktop.ReleaseHeldProp(true);
            filter.GetComponent<ZeroGProp>().ResetProp();

            // Remove the battery from its spawn cradle first. A stowed part is deliberately
            // excluded from proximity sensing, even when a test changes its transform.
            var powerSt = binder.Ops.Find("Power");
            var attach = powerSt.socket.attachTransform ? powerSt.socket.attachTransform : powerSt.socket.transform;
            Stand(new Vector3(.45f,-1.55f,-1.18f),battery.transform.position);
            Check(ClickCenterAt(battery.transform.position) && desktop.HeldProp==battery,"反向安装试验前先抓取电池");
            yield return new WaitForSeconds(.24f);
            desktop.ReleaseHeldProp(true);
            yield return new WaitForSeconds(.16f);
            var rb=battery.GetComponent<Rigidbody>();
            Check(rb && !rb.isKinematic && !powerSt.zeroG.IsDocked,"离手后脱离运输固定座，可自由漂移");
            var target=powerSt.socket.transform.position+Vector3.left*.56f;
            var reversed=attach.rotation*Quaternion.Euler(0f,0f,180f);
            if(rb)
            {
                if(!rb.isKinematic){rb.velocity=rb.angularVelocity=Vector3.zero;}
                rb.position=target;
                rb.rotation=reversed;
            }
            battery.transform.SetPositionAndRotation(target,reversed);
            yield return new WaitForSeconds(1.7f);
            Check(!xr.CanSelect((IXRSelectInteractor)powerSt.socket, (IXRSelectInteractable)battery), "反向时插槽选择被过滤器拒绝");
            Check(binder.Ops.IsSocketSuppressed("Power"), "反向放置时插槽被锁住，松手也不会吸附");
            Check(!binder.Voice.LastSubtitle.Contains("装反"), "反向不显示装反提示");
            battery.transform.rotation = attach.rotation;
            if (rb) rb.rotation = attach.rotation;
            var spawn = battery.GetComponent<ZeroGProp>().SpawnPosition;
            if (rb) { if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } rb.position = spawn; }
            battery.transform.position = spawn;
            yield return new WaitForSeconds(1.4f);
            Check(!binder.Ops.IsSocketSuppressed("Power"), "换向并离开插槽后恢复可用");

            // 零件召回：把电池丢远，点“召回配件”，应回到手前
            desktop.ReleaseHeldProp(true);
            battery.transform.position = new Vector3(0f, 2.4f, 9.5f);
            yield return new WaitForSeconds(.2f);
            Stand(new Vector3(.34f, -1.48f, .32f), binder.Ops.RecallTransform("Power").position);
            bool recalled = ClickCenterAt(binder.Ops.RecallTransform("Power").position);
            yield return new WaitForSeconds(.25f);
            Check(recalled && desktop.HoveredColliderForTests && desktop.HoveredColliderForTests.transform==powerSt.console.Key(1)
                && Vector3.Distance(battery.transform.position, eye.position) < .88f && !powerSt.socket.hasSelection, "召回回到玩家手前且不自动入槽");

            // 正常插入：待机但未完成
            Check(desktop.TryDesktopGrabProp(battery), "召回后重新抓取电池");
            Stand(new Vector3(.85f, -1.55f, 1.85f), new Vector3(1.45f, -.1f, .4f));
            int diagnosedBeforeInsert = mission.Diagnosed;
            bool insertClick = ClickCenterAt(SocketAim(powerSt));
            Check(insertClick, "准星对准能源插槽完成插入");
            yield return new WaitForSeconds(.35f);
            Check(binder.Ops.IsStandby("Power") && !mission.IsPowerFixed, "插入后进入待机但不判定修复");
            Check(!powerSt.repair.OperationReady && !mission.IsPowerFixed && mission.GetStage(0) == StationMissionManager.StationStage.Inserted,
                "待机时红钮只合闸，不直接完成修复");
            Check(powerSt.console.Metric.Contains("负载") && !powerSt.repair.OperationReady,
                "现场读数待机，等待调校后合闸");
            Check(mission.GetStage(0) == StationMissionManager.StationStage.Inserted, "能源阶段=已接入");
            Check(patrol.Message(0).Contains("已接入"), "能源故障屏同步已接入");
            Check(holo.powerStateText.text.Contains("已接入"), "能源 HoloUI 同步已接入");
            yield return null;
            Check(binder.Guidance.TargetStep == "tune", "电池装入后指向电力调校");
            Check(mission.Diagnosed == diagnosedBeforeInsert, "插入本身不新增观察");
            Capture("02_power_standby", new Vector3(0f, .28f, 1.55f), new Vector3(1.72f, -.4f, .35f));

            // 观察：走到读数屏前并保持注视，才记一条
            Stand(new Vector3(0f, -1.55f, 1.2f), binder.Ops.Find("Power").panel.transform.position);
            yield return LookAt(binder.Ops.Find("Power").panel.transform.position, 1f);
            Check(mission.IsDiagnosed(0), "停留读屏后才记录观察（" + DbgObserve() + "）");
            yield return null;
            Check(binder.Guidance.TargetStep == "tune" && !binder.Voice.HasQueued("power_01"), "读屏后不会再催促取电池");

            // 合闸：真实射线点击手柄
            Stand(new Vector3(.33f,-1.55f,.493f),powerSt.panel.transform.position);
            yield return TuneDevice(powerSt,true);
            Check(binder.Guidance.TargetStep=="extra","功率满足后引导合闸");
            Check(ClickCenterAt(binder.Ops.ExtraTransform("Power").position), "准星命中合闸手柄");
            yield return WaitFor(() => mission.IsPowerFixed, 3f, "合闸完成");
            yield return null;
            Check(mission.IsPowerFixed && binder.Ops.IsCompleted("Power"), "合闸后能源记为已修复");
            Check(mission.GetStage(0) == StationMissionManager.StationStage.Online, "能源阶段=在线");
            Check(patrol.Message(0).Contains("ONLINE"), "能源故障屏同步在线");
            Check(holo.powerStateText.text.Contains("运行正常"), "能源 HoloUI 同步运行正常");
            Check(!binder.Ops.RestartEnabled("Power"), "修复后重启再次锁定，防重复提交");
            Check(binder.Cascade.Running || binder.Cascade.Done, "合闸触发逐舱复电");
            yield return WaitFor(() => binder.Cascade.Done, 8f, "复电序列跑完");
            Check(binder.Cascade.LitSections == 3, "三段舱灯依次点亮（" + binder.Cascade.LitSections + "/3）");
            Check(mission.cabinLights.All(l => l && l.intensity > .5f), "复电后舱灯达到正常亮度");
            Capture("03_breaker_closed", new Vector3(0f, .28f, 1.55f), new Vector3(1.72f, -.35f, .35f));
            Capture("04_cascade_lit", new Vector3(0f, .3f, 3.4f), new Vector3(0f, .2f, -.5f));
            Capture("04b_hud_science_hint", new Vector3(0f, .35f, 2.1f), new Vector3(0f, .1f, -.4f));

            // 生保：滤芯 + 锁环；拔出时中断动画
            var lifeSt = binder.Ops.Find("LifeSupport");
            Stand(new Vector3(-.3f, -1.55f, -1.15f), lifeSt.panel.transform.position);
            yield return LookAt(lifeSt.panel.transform.position, .9f);
            Check(mission.IsDiagnosed(1), "生保读屏观察");
            yield return null;
            Check(binder.Guidance.TargetId == "LifeSupport" && binder.Guidance.TargetStep == "fetch", "诊断后引导指向未装入的滤芯");
            Check(Near(binder.Guidance.TargetPoint, filter.transform.position, .6f), "引导点落在滤芯上");
            Stand(new Vector3(-.5f, -1.55f, -1.55f), filter.transform.position);
            bool lifeGrab = ClickCenterAt(filter.transform.position);
            Check(lifeGrab && desktop.HeldProp == filter, "准星抓起滤芯");
            yield return null;
            Check(binder.Guidance.TargetStep == "insert", "手持滤芯时引导改为插槽");
            Stand(new Vector3(-.5f, -1.55f, -1.55f), new Vector3(-1.45f, -.1f, -2.1f));
            Check(ClickCenterAt(SocketAim(lifeSt)), "准星对准生保插槽完成插入");
            yield return new WaitForSeconds(.3f);
            Check(binder.Ops.IsStandby("LifeSupport") && !mission.IsLifeFixed, "滤芯就位但未锁环不算修复");
            Check(!lifeSt.repair.OperationReady && !mission.IsLifeFixed, "未锁环时红钮只锁环，不直接完成");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Inserted, "生保阶段=已接入");
            Check(patrol.Message(1).Contains("已接入"), "故障屏同步已接入");
            Check(holo.lifeStateText.text.Contains("已接入"), "HoloUI 同步已接入");
            yield return null;
            Check(binder.Guidance.TargetStep == "tune", "滤芯装入后引导指向风量调校");
            Check(!binder.Voice.HasQueued("life_00") && !binder.Voice.HasQueued("life_01"), "已插入后不再排队取件提示");
            Stand(new Vector3(-.36f,-1.55f,-2.15f),lifeSt.panel.transform.position);
            yield return TuneDevice(lifeSt,true);
            Check(binder.Guidance.TargetStep=="extra","试吹通过后引导锁环");
            bool ringClick = ClickCenterAt(binder.Ops.ExtraTransform("LifeSupport").position);
            yield return WaitFor(() => binder.Ops.IsExtraDone("LifeSupport"), 2.5f, "锁环闭合");
            yield return null;
            Check(binder.Ops.RestartEnabled("LifeSupport"), "锁环到位后开放重启");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Ready, "生保阶段=就绪");
            Check(patrol.Message(1).Contains("锁环到位"), "故障屏同步锁环到位");
            Check(holo.lifeStateText.text.Contains("就绪"), "HoloUI 同步就绪");
            Check(binder.Guidance.TargetStep == "ready", "就绪后引导指向重启（不再要求锁环）");
            Check(Near(binder.Guidance.TargetPoint, lifeSt.restart.transform.position, .6f), "引导点落在重启按钮");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Ready && lifeSt.repair.OperationReady && !mission.IsLifeFixed,
                "锁环到位后红钮可提交重启（无副说明）");
            Check(!mission.IsLifeFixed, "锁环本身不直接完成修复");
            Check(binder.Ops.Find("LifeSupport").extra.flowFloat.transform.localPosition.y > 0f, "流量浮标随锁环上升");
            Capture("05_life_lockring", new Vector3(-.2f, .5f, -2.6f), new Vector3(-1.35f, -.2f, -2.1f), 80f);
            Capture("05b_life_readout", new Vector3(-.62f, .3f, -1.02f), new Vector3(-1.16f, .1f, -1.62f), 50f);
            bool lifeConfirm = ClickCenterAt(binder.Ops.ExtraTransform("LifeSupport").position);
            Check(lifeConfirm, "再次按锁环确认重启（可达辅助）");
            yield return WaitFor(() => mission.IsLifeFixed, 2.5f, "生保重启完成");
            yield return null;
            Check(lifeSt.console.Metric.Contains("住舱 "+mission.Shift.Demand+" 格") && mission.Shift.Ventilated, "复检显示本局实测的住舱风量");
            Check(mission.GetStage(1) == StationMissionManager.StationStage.Online, "生保阶段=在线");
            Check(patrol.Message(1).Contains("ONLINE"), "生保故障屏同步在线");
            Check(holo.lifeStateText.text.Contains("运行正常"), "生保 HoloUI 同步运行正常");
            Check(binder.Guidance.TargetId == "BioLab", "生保完成后引导转向实验舱");
            Check(!binder.Ops.RestartEnabled("LifeSupport") && lifeSt.console.Metric.Contains("住舱 "+mission.Shift.Demand+" 格") && mission.Shift.Ventilated, "修复后重启锁定，读数显示复检值");

            // 实验舱：培养盒 + 探头自检
            var box = GameObject.Find("Prop_SpacePlantBox").GetComponent<XRGrabInteractable>();
            Stand(new Vector3(.2f, -1.55f, -5.9f), box.transform.position);
            Check(desktop.TryDesktopGrabProp(box), "桌面控制器抓起培养盒");
            Stand(new Vector3(.2f, -1.55f, -5.9f), new Vector3(.45f, -.3f, -6.7f));
            Check(ClickCenterAt(SocketAim(binder.Ops.Find("BioLab"))), "准星对准实验舱滑轨完成插入");
            yield return new WaitForSeconds(.3f);
            Check(binder.Ops.IsStandby("BioLab") && !mission.IsBioFixed, "培养盒就位但未自检不算修复");
            Check(binder.Ops.IsStandby("BioLab") && !binder.Ops.Find("BioLab").repair.OperationReady, "培养盒就位待自检");
            Stand(new Vector3(0,-1.55f,-5.55f),binder.Ops.Find("BioLab").panel.transform.position);
            yield return TuneDevice(binder.Ops.Find("BioLab"),true);
            Check(ClickCenterAt(binder.Ops.ExtraTransform("BioLab").position), "准星命中探头自检");
            yield return WaitFor(() => binder.Ops.IsExtraDone("BioLab"), 2f, "探头自检完成");
            yield return null;
            Check(binder.Ops.RestartEnabled("BioLab"), "探头在线后开放启动");
            Check(mission.GetStage(2) == StationMissionManager.StationStage.Ready, "实验舱阶段=就绪");
            Check(patrol.Message(2).Contains("探头在线"), "故障屏同步探头在线");
            Check(holo.bioStateText.text.Contains("就绪"), "HoloUI 同步就绪");
            Check(binder.Guidance.TargetStep == "ready", "实验舱就绪后引导指向启动");
            Check(binder.Ops.RestartEnabled("BioLab") && mission.GetStage(2) == StationMissionManager.StationStage.Ready, "探头在线后可启动");
            Capture("06_bio_probe", new Vector3(.28f, .22f, -5.72f), new Vector3(.45f, -.28f, -6.7f));
            yield return new WaitForSeconds(.4f);
            bool bioConfirm = ClickCenterAt(binder.Ops.ExtraTransform("BioLab").position);
            Check(bioConfirm, "再次按探头确认启动（可达辅助）");
            yield return WaitFor(() => mission.IsBioFixed, 2.5f, "实验舱启动完成");
            yield return null;
            Check(mission.IsAllFixed, "三站全部修复（射线输入路径）");
            Check(mission.GetStage(2) == StationMissionManager.StationStage.Online, "实验舱阶段=在线");
            Check(holo.bioStateText.text.Contains("运行正常"), "实验舱 HoloUI 同步运行正常");
        }

        // ================================================================ 2) 开窗契约
        IEnumerator WindowContract()
        {
            var view = binder.View;
            Check(!mission.WindowOpenedThisRun && !mission.IsWindowOpening, "三站修复后不自动开窗（完整模式）");
            Check(view && !view.SideScreenVisible && !view.PucksVisible, "开窗前没有侧屏/灯带抢跑");
            yield return WaitFor(() => view.DomeGuidanceVisible, 3f, "穹顶信标出现");
            Check(view && view.DomeGuidanceVisible, "引导玩家去穹顶（信标可见）");
            Check(view.OpenPlateVisible == view.OpenPlateLabelVisible, "开窗板与标签同显隐");
            Check(view.OpenPlateLabelFacesPlayer(eye.position), "开窗标签正面朝向玩家（非镜像）");
            Capture("07c_open_plate", new Vector3(0f, -.19f, -6.95f), new Vector3(-1.15f, .2f, -7.47f), 62f);
            var plateInteractable = view.OpenPlateTransform ? view.OpenPlateTransform.GetComponent<XRBaseInteractable>() : null;
            var plateGate = plateInteractable ? plateInteractable.GetComponent<ReachGate>() : null;
            Check(plateInteractable != null && plateGate != null, "开窗板挂了触及拦截");
            var plateRay = new GameObject("PlateReachRay").AddComponent<XRRayInteractor>();
            plateRay.transform.position = view.OpenPlateTransform.position + Vector3.forward * 3f;
            Check(plateGate != null && !plateGate.Process(plateRay, plateInteractable), "VR 远处开窗板被拒");
            plateRay.transform.position = view.OpenPlateTransform.position + Vector3.forward * .4f;
            Check(plateGate != null && plateGate.Process(plateRay, plateInteractable), "VR 近处开窗板允许");
            plateRay.transform.position = view.OpenPlateTransform.position + Vector3.forward * 3f;
            plateInteractable.activated.Invoke(new ActivateEventArgs { interactorObject = plateRay });
            yield return null;
            Check(!mission.WindowOpenedThisRun && !mission.IsWindowOpening, "远处 activated 也不能开窗");
            Destroy(plateRay.gameObject);
            yield return new WaitForSeconds(.4f);
            Check(!binder.Voice.HasLine("window_guide") && !binder.Voice.HasQueued("window_guide") && view.WaitingForWindow,
                "去穹顶只保留视觉引导，不再语音催促");
            Capture("07_dome_wait", new Vector3(0f, .3f, -6.4f), new Vector3(0f, .25f, -8.2f));
            Capture("07b_dome_affordance", new Vector3(0f, .35f, -5.55f), new Vector3(-.4f, .35f, -7.6f), 85f);

            // 远处主动调用不算玩家操作；这里只验证“远处不会开”
            yield return new WaitForSeconds(1.2f);
            Check(!mission.WindowOpenedThisRun, "远处停留不会开窗");
            suit.EquipAllImmediate();
            yield return new WaitForSeconds(.2f);
            Check(!airlock.TryStartDepressurize(), "未开窗时禁止正式泄压");
            Check(airlock.StatusBanner.Contains("开窗"), "未开窗的界面提示与语音同源");
            suit.UnequipAll();

            // 抵近穹顶并面向窗
            Stand(new Vector3(0f, -1.55f, -6.95f), new Vector3(0f, .2f, -8.02f));
            yield return LookAt(new Vector3(0f, .2f, -8.02f), 1.2f);
            yield return WaitFor(() => mission.WindowOpenedThisRun, 3f, "抵近穹顶触发开窗");
            Check(mission.IsWindowOpening || mission.WindowOpenedThisRun, "开窗协程已启动");
            Check(!mission.TryOpenWindow(), "开窗中再次请求被拒绝");
            yield return WaitFor(() => !mission.IsWindowOpening, 6f, "遮板开完");
            Check(mission.WindowOpenedThisRun, "开窗完成并记为已开");
            Check(!view.OpenPlateVisible && !view.OpenPlateLabelVisible, "开窗后板与标签一起隐藏");
            Check(!mission.TryOpenWindow(), "本局第二次开窗被拒绝");
            yield return new WaitForSeconds(3.7f);
            Check(view.SideScreenVisible, "开完后才出现太阳翼侧屏");
            Check(!binder.Voice.SubtitlesEnabled, "留白期间字幕关闭，观景不被字幕遮挡（音频继续）");
            yield return new WaitForSeconds(3.3f);
            Check(view.PucksVisible, "开完后才点亮返程灯带");
            Check(holo.hudPanel.activeSelf, "留白结束后 HUD 恢复");
            Capture("08_window_open", new Vector3(0f, .28f, -7.05f), new Vector3(0f, .2f, -9f));
            Capture("08b_side_screen", new Vector3(-.1f, .3f, -6.2f), new Vector3(1.02f, .18f, -7.9f));
            Capture("08c_return_path", new Vector3(0f, .4f, -4.2f), new Vector3(0f, .25f, 6.5f));

            // 完整模式交班报告：走真实穿服/泄压/出舱/三点/返舱复压
            yield return FullEVARound(3);
            Check(binder.Voice.CountInHistory("window_00") == 0, "不再播放开窗过场语音");
            Check(binder.Voice.CountInHistory("window_01") == 1, "开窗后只播一次出舱目的");
            Check(binder.Voice.CountInHistory("return_00") == 1, "返舱播报一次");
            Check(binder.Voice.History.All(id => id == "wake_00" || id == "window_01" || id == "return_00"),
                "整局只保留开场/出舱目的/返航三句（实际：" + string.Join(",", binder.Voice.History) + "）");
            Check(binder.Voice.History.Count <= 3, "整局播报不超过三句");
            Check(!binder.Voice.HasLine("power_00") && !binder.Voice.HasLine("life_00") && !binder.Voice.HasLine("bio_00") && !binder.Voice.HasLine("error_00"),
                "取件/诊断/简单错误播报已移除");
            Capture("09_full_report", new Vector3(0f, .35f, 2.1f), new Vector3(0f, .1f, -.4f));
        }

        // ================================================================ 3) 开窗中重开
        IEnumerator MidWindowReset()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            Check(!mission.WindowOpenedThisRun, "重开后开窗标记清零");
            Check(!airlock.IsMissionUnlocked, "重开后正式出舱重新上锁");
            Check(mission.GetStage(0) == StationMissionManager.StationStage.Fault && string.IsNullOrEmpty(binder.Ops.LastHint) &&
                  string.IsNullOrEmpty(binder.Guidance.TargetStep), "重开清空阶段/提示/引导目标");
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return CompleteAllDirect();
            Check(mission.IsAllFixed && !mission.WindowOpenedThisRun, "再次全修复仍不自动开窗");
            // 站在穹顶触发区外，只靠“主动开窗”板，验证另一条合法路径
            Stand(new Vector3(-.5f, -1.55f, -6.5f), new Vector3(0f, .2f, -8.02f));
            yield return new WaitForSeconds(.2f);
            yield return WaitFor(() => binder.View.OpenPlateVisible, 3f, "开窗板出现");
            var plate = binder.View.OpenPlateTransform;
            Check(plate && binder.View.OpenPlateVisible, "开窗板在等待时可见");
            Check(ClickCenterAt(plate.position), "准星命中开窗板");
            yield return WaitFor(() => mission.IsWindowOpening, 2f, "主动开窗启动");
            yield return new WaitForSeconds(.5f);
            mission.RestartMission();
            yield return new WaitForSeconds(.4f);
            Check(!mission.IsWindowOpening && !mission.WindowOpenedThisRun, "开窗中重开会中止并清零");
            Check(!mission.HasReachedOpenMarker(0) && !mission.HasReachedOpenMarker(1), "开窗中重开后遮板回到关闭位");
            Check(!binder.View.SideScreenVisible && !binder.View.PucksVisible, "开窗中重开后侧屏与灯带隐藏");
            Check(!airlock.IsMissionUnlocked, "开窗中重开后出舱仍上锁");
        }

        // ================================================================ 4) EVA 中途复位
        IEnumerator EvaResetScenarios()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return CompleteAllDirect();
            mission.TryOpenWindow();
            yield return WaitFor(() => !mission.IsWindowOpening, 6f, "气闸场景准备开窗");

            // 泄压中重开
            suit.EquipAllImmediate();
            yield return new WaitForSeconds(.2f);
            Check(suit.IsSuitWorn, "穿服完成");
            var depress = FindNamedExact("EVA_Btn_Depressurize");
            Stand(new Vector3(-.9f, -1.55f, 6.45f), depress ? ColliderCenter(depress) : new Vector3(-1.22f, -.78f, 7.45f));
            yield return new WaitForSeconds(.3f);
            bool resetClick = depress != null && ClickCenterAt(ColliderCenter(depress) + new Vector3(-.02f, 0f, 0f));
            Debug.Log("[PhaseEVA] reset-scenario click=" + resetClick + " hit=" + (desktop.HoveredColliderForTests ? desktop.HoveredColliderForTests.name : "null") +
                      " eye=" + eye.position.ToString("F2") + " target=" + (depress ? ColliderCenter(depress).ToString("F2") : "-") +
                      " open=" + mission.WindowFullyOpen + " unlocked=" + airlock.IsMissionUnlocked + " banner=" + airlock.StatusBanner);
            Check(resetClick, "射线命中泄压按钮");
            yield return new WaitForSeconds(.45f);
            Check(airlock.CurrentState == EVAAirlockState.Depressurizing || airlock.CurrentState == EVAAirlockState.DepressurizedIndoors,
                "泄压已开始");
            mission.RestartMission();
            yield return new WaitForSeconds(.5f);
            Check(airlock.CurrentState == EVAAirlockState.PressurizedIndoors && Mathf.Abs(airlock.AirlockPressureKpa - 101.3f) < 1f,
                "泄压中重开：气闸回到常压");
            Check(!suit.IsSuitWorn, "泄压中重开：服装卸下");
            Check(!airlock.IsMissionUnlocked, "泄压中重开：出舱重新上锁");

            // 机械臂巡游中重开（工作人员演示通道，仅测试使用）
            airlock.SetStaffMode(true);
            airlock.StartQuickEVADemo(.1f, .05f);
            yield return WaitFor(() => airlock.IsOutside, 6f, "快速出舱");
            arm.StartTour(rig);
            yield return new WaitForSeconds(.5f);
            Check(arm.IsRiding, "机械臂巡游已开始");
            mission.RestartMission();
            yield return new WaitForSeconds(.5f);
            Check(!arm.IsRiding, "巡游中重开：巡游停止");
            Check(!airlock.IsOutside, "巡游中重开：回到舱内");
            Check(!airlock.IsMissionUnlocked, "巡游中重开：出舱重新上锁");

            // 复压中重开
            airlock.StartQuickEVADemo(.1f, .05f);
            yield return WaitFor(() => airlock.IsOutside, 6f, "再次快速出舱");
            Check(airlock.TryReturnAndRepressurize(.8f, .1f), "触发返舱复压");
            yield return new WaitForSeconds(.25f);
            mission.RestartMission();
            yield return new WaitForSeconds(.6f);
            Check(airlock.CurrentState == EVAAirlockState.PressurizedIndoors, "复压中重开：气闸回到常压");
            Check(!arm.IsRiding, "复压中重开：无巡游残留");
            airlock.SetStaffMode(false);
        }

        // ================================================================ 5) 六种顺序
        IEnumerator SixOrders()
        {
            var orders = new[]
            {
                new[] { "Power", "LifeSupport", "BioLab" },
                new[] { "Power", "BioLab", "LifeSupport" },
                new[] { "LifeSupport", "Power", "BioLab" },
                new[] { "LifeSupport", "BioLab", "Power" },
                new[] { "BioLab", "Power", "LifeSupport" },
                new[] { "BioLab", "LifeSupport", "Power" }
            };
            for (int o = 0; o < orders.Length; o++)
            {
                mission.RestartMission();
                yield return new WaitForSeconds(.25f);
                holo.OnClickFullPatrol();
                yield return new WaitForSeconds(.25f);
                foreach (var id in orders[o])
                {
                    yield return CompleteOne(id);
                }
                Check(mission.IsAllFixed && mission.FixedCount == 3, "顺序 " + (o + 1) + "：" + string.Join("→", orders[o]) + " 全部完成");
                Check(!mission.WindowOpenedThisRun, "顺序 " + (o + 1) + "：远处完成不自动开窗");
                if (orders[o].Last() == "Power") // 能源最后：复电与开窗等待不冲突
                {
                    Check(binder.Cascade.Done || binder.Cascade.Running, "顺序 " + (o + 1) + "：能源最后仍触发复电");
                    Check(!mission.IsWindowOpening && !mission.WindowOpenedThisRun, "顺序 " + (o + 1) + "：能源最后不会绕过穹顶开窗");
                }
            }
        }

        // Both the mixed-order and repeated-shift tests use the real controls.
        // Avoid writing mission state or assuming a single shift's load/air/water targets.
        IEnumerator TuneDevice(StationOps.StationView st,bool ray)
        {
            if(!mission.FullPatrol) yield break;
            var model=mission.Shift;
            if(st==null || !st.console || !st.standby)
            {
                Check(false,"调校前需装入部件");
                yield break;
            }
            for(int tries=0;tries<20 && !model.Ready(st.index);tries++)
            {
                int key;
                if(st.index==0) key=2; // keep the fan and grow light
                else if(st.index==1)
                {
                    if(model.Testing) { yield return WaitFor(()=>!model.Testing,3f,"气流试验完成"); continue; }
                    key=model.AirLeft<model.Demand?0:model.AirLeft>model.Demand?2:1;
                }
                else key=model.Water<model.Low?2:0;
                var cap=st.console.Key(key);
                int before=model.Revision;
                if(ray)
                {
                    bool hit=ClickCenterAt(cap.position);
                    if(!hit || !desktop.HoveredColliderForTests || desktop.HoveredColliderForTests.transform!=cap || desktop.LastActionBlockedByReach)
                    {
                        Check(false,"调校按键命中 "+cap.name+"，实际 "+desktop.HoveredColliderForTests?.name);
                        yield break;
                    }
                }
                else cap.GetComponent<XRSimpleInteractable>().activated.Invoke(new ActivateEventArgs());
                yield return new WaitForSeconds(.16f);
                if(model.Revision==before)
                {
                    Check(false,"按钮必须改变工况 "+cap.name);
                    yield break;
                }
            }
            Check(model.Ready(st.index) && !model.Locked(st.index),st.id+" 完成调校且未提前计分");
            yield return null;
        }

        IEnumerator CompleteOne(string id)
        {
            var st = binder.Ops.Find(id);
            var grab = st.prop.GetComponent<XRGrabInteractable>();
            if (desktop.HeldProp != null) desktop.ReleaseHeldProp(true);
            if (!desktop.TryDesktopGrabProp(grab)) { Check(false, "顺序：抓取 " + id); yield break; }
            yield return null;
            if (!desktop.TryInsertHeldPropIntoSocket(st.socket)) { Check(false, "顺序：插入 " + id); yield break; }
            yield return new WaitForSeconds(.3f);
            yield return TuneDevice(st,false);
            if (!mission.FullPatrol)
            {
                // Short mode already latched on insertion. Its auxiliary switch forwards
                // to restart immediately and clears OperationReady, so check before pressing.
                bool ready=st.extra.done && st.repair.OperationReady && st.restartEnabled;
                Check(ready,"短版自动调校就绪 "+id);
                if(ready) st.restart.activated.Invoke(new ActivateEventArgs());
            }
            else if (id == "Power")
            {
                st.extra.interactable.activated.Invoke(new ActivateEventArgs());
            }
            else
            {
                st.extra.interactable.activated.Invoke(new ActivateEventArgs());
                // Wait for the actual latch. A slow frame may delay the last coroutine
                // resume until after a fixed-length timer would have fired.
                yield return WaitFor(() => st.extra.done && st.repair.OperationReady && st.restartEnabled,
                    2.5f, id + " 锁环或自检完成后才允许确认");
                if (st.restartEnabled) st.restart.activated.Invoke(new ActivateEventArgs());
            }
            yield return WaitFor(() => binder.Ops.IsCompleted(id), 4f, "顺序：完成 " + id);
        }

        // ================================================================ 6) 短版契约
        IEnumerator ShortContract()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickStart();
            yield return new WaitForSeconds(.3f);
            Check(mission.IsMissionRunning && !mission.FullPatrol, "舱内演示模式开始");
            var shortPower = binder.Ops.Find("Power");
            var shortBattery = GameObject.Find("Prop_BatteryCell").GetComponent<XRGrabInteractable>();
            Check(desktop.TryDesktopGrabProp(shortBattery) && desktop.TryInsertHeldPropIntoSocket(shortPower.socket), "短版：插入能源电池");
            yield return new WaitForSeconds(.35f);
            Check(mission.GetStage(0) == StationMissionManager.StationStage.Ready && shortPower.restartEnabled, "短版插入即就绪");
            Check(shortPower.readout.text.Contains("待重启"), "短版读数屏同步待重启");
            Check(holo.powerStateText.text.Contains("就绪"), "短版 HoloUI 同步就绪");
            yield return null;
            Check(binder.Guidance.TargetStep == "ready", "短版引导指向重启");
            shortPower.restart.activated.Invoke(new ActivateEventArgs());
            yield return new WaitForSeconds(.35f);
            Check(mission.IsPowerFixed, "短版能源修复");
            yield return CompleteOne("LifeSupport");
            yield return CompleteOne("BioLab");
            Check(!holo.ScienceHintVisible && !holo.IsScienceOpen(0) && !holo.IsScienceOpen(1) && !holo.IsScienceOpen(2),
                "默认不弹科普提示，不阻塞视野");
            Check(mission.IsAllFixed, "短版三站修复完成");
            yield return WaitFor(() => mission.WindowOpenedThisRun, 2f, "短版自动开窗");
            Check(mission.IsWindowOpening || mission.WindowOpenedThisRun, "短版无需抵近穹顶");
            yield return new WaitForSeconds(4.2f);
            Check(mission.IsMissionComplete && holo.resultPanel.activeSelf, "短版结算面板已显示");
            Check(holo.resultDetailText && !holo.resultDetailText.text.Contains("舱外"), "短版报告不出现 EVA 项");
            Check(holo.resultDetailText && holo.resultDetailText.text.Contains("用时"), "短版保留用时记录");
            Check(!holo.resultDetailText.text.Contains("120"), "短版去掉限时文案");
            Check(!binder.View.SideScreenVisible, "短版无侧屏");
            Check(!binder.View.PucksVisible, "短版无返程灯带");
            Check(!binder.Voice.HasLine("window_01") && !binder.Voice.HasLine("return_00") &&
                  !binder.Voice.HasLine("short_00") && !binder.Voice.HasLine("short_01"), "短版只有开场，无开窗/返航/演示播报");
            Check(binder.Voice.History.All(id => id == "wake_00") && binder.Voice.History.Count <= 1,
                "短版播报至多开场一句（实际：" + string.Join(",", binder.Voice.History) + "）");
            suit.EquipAllImmediate();
            yield return new WaitForSeconds(.2f);
            Check(!airlock.TryStartDepressurize(), "短版禁止正式出舱");
            Check(airlock.StatusBanner.Contains("演示"), "短版界面提示与语音同源");
            suit.UnequipAll();
            Capture("10_short_report", new Vector3(0f, .35f, 2.1f), new Vector3(0f, .1f, -.4f));
        }

        // ================================================================ 6b) 真实 EVA 路径与门禁
        IEnumerator FullEVARound(int expected)
        {
            var console = FindNamedExact("EVA_Btn_Depressurize");
            Stand(new Vector3(-.9f, -1.55f, 6.45f), console ? ColliderCenter(console) : new Vector3(-1.22f, -.78f, 7.45f));
            suit.EquipAllImmediate();
            yield return new WaitForSeconds(.25f);
            Check(suit.IsSuitWorn, "正式出舱：已穿服");
            Debug.Log("[PhaseEVA] gate full=" + mission.FullPatrol + " open=" + mission.WindowFullyOpen + " unlocked=" + airlock.IsMissionUnlocked +
                      " helmet=" + suit.IsHelmetOn + " state=" + airlock.CurrentState + " banner=" + airlock.StatusBanner);
            Check(console != null && ClickCenterAt(ColliderCenter(console) + new Vector3(-.02f, 0f, 0f)), "正式出舱：射线命中泄压按钮");
            Debug.Log("[PhaseEVA] click hit=" + (desktop.HoveredColliderForTests ? desktop.HoveredColliderForTests.name : "null") +
                      " banner=" + airlock.StatusBanner + " state=" + airlock.CurrentState +
                      " eye=" + eye.position.ToString("F2") + " target=" + ColliderCenter(console).ToString("F2") +
                      " active=" + console.activeInHierarchy + " rig=" + rig.position.ToString("F2"));
            yield return WaitFor(() => airlock.CurrentState == EVAAirlockState.DepressurizedIndoors, 12f, "正式出舱：泄压完成");
            Check(airlock.TryExitToExterior(.12f), "正式出舱：开舱门");
            yield return WaitFor(() => airlock.IsOutside, 8f, "正式出舱：到达舱外");
            // 真实舱外停留，保证分段计时来自实际出舱时段（不是瞬间往返）。
            yield return new WaitForSeconds(1.25f);
            if (expected >= 1) yield return VisitCheckpoint("EVA_ArmFootRestraint", "机械臂脚限位器", 0);
            if (expected == 2) yield return VisitCheckpoint("EVA_ExtInspect_Thermal", "穹顶隔热盖板", 2);
            else if (expected >= 2) yield return VisitCheckpoint("Solar_Gimbal_Port", "太阳翼供电根部", 1);
            if (expected >= 3) yield return VisitCheckpoint("EVA_ExtInspect_Thermal", "穹顶隔热盖板", 2);
            Check(inspect.CompletedCount == expected, "舱外核查 " + inspect.CompletedCount + "/3（期望 " + expected + "）");
            var stage4 = FindObjectOfType<EVAStage4Controller>();
            Check(stage4 != null, "阶段四控制器在线");
            if (expected < 3)
            {
                if (stage4 != null && stage4.ReturnTarget != null)
                {
                    rig.position = stage4.ReturnTarget.position - Vector3.up * 1.2f + Vector3.forward * .35f;
                    yield return new WaitForSeconds(.2f);
                }
                Check(!airlock.RequestNormalReturn(), "不足 3 项正常返舱先确认");
                Check(stage4 != null && stage4.ReturnPromptOpen, "提前返航显示继续检查/现在返舱");
                Check(stage4 != null && stage4.ReturnPromptText.Contains("还剩 " + (3 - expected) + " 项"), "提前返航写明剩余数量");
                if (stage4 != null && stage4.ReturnNowControl != null)
                {
                    var rn = stage4.ReturnNowControl.position;
                    Capture("27_stage4_early_return", Camera.main.transform.position, (rn + stage4.ReturnTarget.position) * .5f + Vector3.up * .05f, 52f);
                }
                if (stage4 != null) stage4.ContinueInspection();
                Check(stage4 == null || !stage4.ReturnPromptOpen, "可以继续检查");
                Check(!airlock.RequestNormalReturn(), "再次返航仍先确认");
                if (expected == 2)
                {
                    Check(airlock.TryReturnAndRepressurize(.35f, .1f), "紧急返舱始终可用（2/3 直接返航）");
                }
                else if (stage4 != null) stage4.ReturnNow();
            }
            else
            {
                Check(stage4 != null && stage4.RequestNormalReturn(), "3/3 直接返航");
                Check(!airlock.RequestNormalReturn(), "返航中不重复启动收绳与复压");
            }
            if (airlock.ReturningToPort)
                yield return WaitFor(() => !airlock.ReturningToPort && !airlock.IsOutside, 15f, "收绳靠近气闸后再进舱");
            yield return WaitFor(() => airlock.CurrentState == EVAAirlockState.PressurizedIndoors, 12f, "返舱复压完成");
            yield return new WaitForSeconds(.35f);
            Check(mission.IsMissionComplete && holo.resultPanel.activeSelf, "交班报告已显示");
            if (holo.resultPanel)
            {
                var rp = holo.resultPanel.transform;
                Capture("28_stage4_handover", rp.position + rp.up * .1f - rp.forward * .7f, rp.position, 55f);
            }
            Check(mission.IndoorTime > 0f && mission.EvaTime > 0f,
                "分段计时均有值（舱内 " + mission.IndoorTime.ToString("F1") + " s / 舱外 " + mission.EvaTime.ToString("F1") + " s）");
            Check(mission.TotalTime >= mission.IndoorTime + mission.EvaTime - .25f, "分段时长不超过总时长");
            Check(mission.TotalTime <= mission.IndoorTime + mission.EvaTime + 120f, "总时长在分段与转场的合理范围");
            Check(mission.EvaTime >= 1f, "舱外计时来自真实出舱时段");
            Check(holo.resultDetailText && holo.resultDetailText.text.Contains("舱内修复"), "报告含舱内/舱外分段时间");
            bool hasCount = holo.resultDetailText && (holo.resultDetailText.text.Contains("舱外核查 " + expected + "/3") ||
                (expected < 3 && holo.resultDetailText.text.Contains("待交接 " + (3 - expected) + " 项")));
            Check(hasCount, "报告列出舱外核查 " + expected + "/3");
            if (expected < 3)
            {
                Check(holo.resultDetailText && holo.resultDetailText.text.Contains("待交接 " + (3 - expected) + " 项"), "报告写出待交接项数量");
                var term = holo.GetComponent<OrbitTerminal>();
                bool hasSolar = (holo.resultDetailText && holo.resultDetailText.text.Contains("太阳翼")) ||
                    (term && term.PlanText.Contains("太阳翼"));
                Check(hasSolar, "报告含太阳翼 A 路状态");
            }
            else
            {
                var term = holo.GetComponent<OrbitTerminal>();
                Check(holo.resultDetailText && (holo.resultDetailText.text.Contains("舱外核查 3/3") ||
                      (holo.resultDetailText.text.Contains("机械臂脚限位器") && holo.resultDetailText.text.Contains("穹顶隔热盖板"))),
                      "3/3 报告列出具体完成设备");
                Check((holo.resultDetailText && holo.resultDetailText.text.Contains("P-01 已复电") &&
                       holo.resultDetailText.text.Contains("A 路供电稳定")) ||
                      (term && term.PlanText.Contains("太阳翼") && term.PlanText.Contains("回充")),
                      "报告把 A 路与舱内复电连在一起");
            }
            Check(mission.Grade == (expected >= 3 ? "S" : expected > 0 ? "A" : "B"), expected + "/3 返舱评级正确");
        }

        IEnumerator VisitCheckpoint(string name, string label, int index)
        {
            var go = FindNamed(name);
            if (!go) { Check(false, "巡检点存在：" + label); yield break; }
            Vector3 target = go.transform.position;
            var s4pre = FindObjectOfType<EVAStage4Controller>();
            if (index == 0 && s4pre != null && s4pre.ArmDockControl != null) target = s4pre.ArmDockControl.position;
            rig.position = target - Vector3.up * 1.2f + Vector3.forward * .15f;
            yield return new WaitForSeconds(.3f);
            Check(!inspect.IsCompleted(index), label + " 到达/靠近不自动完成");
            var s4 = FindObjectOfType<EVAStage4Controller>();
            Check(s4 != null, label + " 阶段四控制器就绪");
            if (s4 == null) yield break;
            Vector3 lookTarget = index == 0 && s4.ArmDockControl ? s4.ArmDockControl.position
                : index == 1 && s4.SolarAControl ? s4.SolarAControl.position
                : s4.ThermalControl ? s4.ThermalControl.position : target;
            var capRail = FindObjectsOfType<EVAHandrail>()
                .Where(r => r != null && r.Role == EVAHandrailRole.ExteriorHandrail)
                .OrderBy(r => Vector3.Distance(r.AnchorTransform.position, lookTarget)).FirstOrDefault();
            Vector3 capEye = capRail != null ? capRail.AnchorTransform.position + Vector3.up * .65f : Camera.main.transform.position;
            Vector3 capClose = lookTarget + (capEye - lookTarget).normalized * .95f;
            if (index == 0) Capture("20_stage4_arm_before", capClose, lookTarget, 50f);
            if (index == 1) Capture("22_stage4_solar_before", capClose, lookTarget, 46f);
            if (index == 2) Capture("24_stage4_thermal_before", capClose, lookTarget, 46f);
            if (index == 0)
            {
                Check(s4.TryDock(), label + " 手动停靠开始");
                yield return new WaitForSeconds(1.35f);
                Check(s4.ArmLocked && s4.ArmStatus.Contains("已锁止"), "标线对齐、确认灯亮后锁止");
            }
            else if (index == 1)
            {
                s4.SelectSolarB();
                yield return new WaitForSeconds(.2f);
                Check(!s4.SolarStable && !inspect.IsCompleted(1), "错选 B 不记功且可重试");
                s4.SelectSolarA();
                Check(!s4.SolarReading && !inspect.IsCompleted(1),"功率不足拒绝读回");
                for(int step=0;step<6 && !mission.Shift.Tracking;step++)
                {
                    s4.TurnSolar(mission.Shift.SolarAngle>0?-1:1);
                    yield return new WaitForSeconds(.34f);
                }
                Check(s4.WingStill && mission.Shift.Tracking,"翼面停止并提供回充余量");
                s4.SelectSolarA();
                yield return new WaitForSeconds(1.7f);
                Check(s4.SolarStable && s4.SolarStatus.Contains("A 路稳定"), "选 A 并读回稳定后记录");
            }
            else
            {
                s4.ToggleThermal();
                var field = FindObjectOfType<OrbitField>();
                yield return WaitFor(() => field == null || field.Opened, 1.5f, "热控盖板展开完成");
                Check(s4.ThermalOpen && !inspect.IsCompleted(2), "只打开露出标记不记功");
                Check(s4.AdjustLouvers(mission.Shift.InitialTemperature>26),"调节散热百叶");
                yield return new WaitForSeconds(1.75f);
                Check(mission.Shift.TemperatureSafe && !inspect.IsCompleted(2),"热控调节正确，等待合盖");
                s4.ToggleThermal();
                yield return new WaitForSeconds(.9f);
                Check(s4.ThermalDone && !s4.ThermalOpen, "合回锁扣后才记录");
            }
            Check(inspect.IsCompleted(index), "完成巡检：" + label);
            if (index == 0) Capture("21_stage4_arm_after", capClose, lookTarget, 50f);
            if (index == 1) Capture("23_stage4_solar_after", capClose, lookTarget, 46f);
            if (index == 2)
            {
                Capture("25_stage4_thermal_after", capClose, lookTarget, 46f);
                var wc = FindNamed("EVA_WristHUD_Canvas");
                if (wc) { var wt = wc.transform; Capture("26_stage4_wrist", wt.position - wt.forward * .45f, wt.position, 32f); }
            }
        }

        IEnumerator EarlyReturnRound(int expected)
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return CompleteAllDirect();
            mission.TryOpenWindow();
            yield return WaitFor(() => mission.WindowFullyOpen && !mission.IsWindowOpening, 8f, "提前返舱：开窗完成");
            yield return FullEVARound(expected);
            Check(holo.resultDetailText && holo.resultDetailText.text.Contains("待交接 " + (3 - expected) + " 项"), expected + "/3 提前返舱报告写明待交接项");
            Check(mission.CheckpointsCompleted == expected, expected + "/3 提前返舱不虚增舱外核查");
        }

        IEnumerator StaffDemoIsolation()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            holo.OnClickFullPatrol();
            yield return new WaitForSeconds(.3f);
            yield return CompleteAllDirect();
            mission.TryOpenWindow();
            yield return WaitFor(() => mission.WindowFullyOpen && !mission.IsWindowOpening, 8f, "演示前开窗完成");
            airlock.SetStaffMode(false);
            airlock.StartQuickEVADemo(.1f, .05f);
            yield return new WaitForSeconds(.35f);
            Check(!airlock.IsOutside && airlock.StatusBanner.Contains("工作人员"), "普通玩家使用快速出舱被拒绝");
            airlock.SetStaffMode(true);
            airlock.StartQuickEVADemo(.1f, .05f);
            yield return WaitFor(() => airlock.IsOutside, 6f, "工作人员演示出舱");
            Check(airlock.IsStaffDemo, "演示标记生效");
            Check(airlock.TryReturnAndRepressurize(.3f, .1f), "演示返舱复压");
            yield return WaitFor(() => airlock.CurrentState == EVAAirlockState.PressurizedIndoors, 8f, "演示复压完成");
            Check(!mission.IsMissionComplete && mission.CheckpointsCompleted == 0, "工作人员演示不提交正式成绩");
            Check(!airlock.IsStaffDemo, "演示结束后标记清除");
            airlock.SetStaffMode(false);
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
        }

        IEnumerator HeldPropResetCheck()
        {
            mission.RestartMission();
            yield return new WaitForSeconds(.2f);
            holo.OnClickStart();
            yield return new WaitForSeconds(.3f);
            var batteryGo = GameObject.Find("Prop_BatteryCell");
            var grab = batteryGo.GetComponent<XRGrabInteractable>();
            var prop = batteryGo.GetComponent<ZeroGProp>();
            var parent = batteryGo.transform.parent;
            Check(desktop.TryDesktopGrabProp(grab) && desktop.HeldProp == grab, "手持中重开：已手持电池");
            yield return new WaitForSeconds(.25f);
            mission.RestartMission();
            yield return new WaitForSeconds(.5f);
            Check(desktop.HeldProp == null, "手持中重开：桌面手持已清空");
            Check(batteryGo.transform.parent == parent, "手持中重开：零件父级未被改写");
            Check(Vector3.Distance(batteryGo.transform.position, prop.SpawnPosition) < .2f, "手持中重开：零件回到出生点");
        }

        // ================================================================ 7) 连续十局（长短交替）
        IEnumerator TenConsecutiveRuns()
        {
            int bad = 0;
            for (int run = 0; run < 10; run++)
            {
                bool longRun = run % 2 == 0;
                mission.RestartMission();
                yield return new WaitForSeconds(.15f);
                if (longRun) holo.OnClickFullPatrol(); else holo.OnClickStart();
                yield return new WaitForSeconds(.2f);
                yield return CompleteAllDirect();
                if (longRun)
                {
                    mission.TryOpenWindow();
                    yield return WaitFor(() => mission.WindowFullyOpen && !mission.IsWindowOpening, 8f, "第 " + (run + 1) + " 局开窗");
                    yield return FullEVARound(3);
                }
                else
                {
                    yield return new WaitForSeconds(3.2f);
                }
                bool stagesOnline = mission.GetStage(0) == StationMissionManager.StationStage.Online &&
                                    mission.GetStage(1) == StationMissionManager.StationStage.Online &&
                                    mission.GetStage(2) == StationMissionManager.StationStage.Online;
                bool ok = mission.FixedCount == 3 && mission.IsMissionComplete && holo.resultPanel.activeSelf &&
                          mission.WindowOpenedThisRun && !mission.IsWindowOpening && stagesOnline &&
                          mission.Diagnosed == 0 && mission.CardsRead == 0;
                if (longRun) ok &= mission.CheckpointsCompleted == 3;
                if (!ok)
                {
                    bad++;
                    log.AppendLine("  第 " + (run + 1) + " 局（" + (longRun ? "长" : "短") + "）异常：fixed=" + mission.FixedCount +
                        " diag=" + mission.Diagnosed + " cards=" + mission.CardsRead + " complete=" + mission.IsMissionComplete +
                        " window=" + mission.WindowOpenedThisRun + " cps=" + mission.CheckpointsCompleted);
                }
                mission.RestartMission();
                yield return new WaitForSeconds(.3f);
                bool clean = !mission.IsMissionRunning && !mission.IsMissionComplete && mission.FixedCount == 0 &&
                             !mission.WindowOpenedThisRun && !mission.WindowFullyOpen && !airlock.IsMissionUnlocked &&
                             airlock.CurrentState == EVAAirlockState.PressurizedIndoors && !suit.IsSuitWorn &&
                             inspect.CompletedCount == 0 && mission.Diagnosed == 0 && mission.CardsRead == 0 &&
                             binder.Voice.History.Count == 0;
                if (!clean)
                {
                    bad++;
                    log.AppendLine("  第 " + (run + 1) + " 局复位残留：run=" + mission.IsMissionRunning + " complete=" + mission.IsMissionComplete +
                        " window=" + mission.WindowOpenedThisRun + "/" + mission.WindowFullyOpen + " locked=" + airlock.IsMissionUnlocked +
                        " state=" + airlock.CurrentState + " suit=" + suit.IsSuitWorn + " cps=" + inspect.CompletedCount +
                        " diag=" + mission.Diagnosed + " cards=" + mission.CardsRead + " voice=" + binder.Voice.History.Count);
                }
            }
            Check(bad == 0, "长短交替 10 局无残留/无重复播报（异常 " + bad + " 局）");
            mission.RestartMission();
            yield return new WaitForSeconds(.3f);
            Check(!mission.IsMissionRunning && !mission.IsMissionComplete && mission.FixedCount == 0 &&
                  !mission.WindowOpenedThisRun && !mission.WindowFullyOpen && !airlock.IsMissionUnlocked,
                "十局后整局重置干净");
        }

        // ================================================================ helpers
        IEnumerator CompleteAllDirect()
        {
            foreach (var id in new[] { "Power", "LifeSupport", "BioLab" })
                yield return CompleteOne(id);
        }

        void Stand(Vector3 position, Vector3 lookAt)
        {
            if (!rig || !eye) return;
            rig.position = position;
            Physics.SyncTransforms();
            var to = lookAt - eye.position;
            to.y = 0f;
            if (to.sqrMagnitude > .0001f)
            {
                float desired = Quaternion.LookRotation(to.normalized).eulerAngles.y;
                float current = eye.eulerAngles.y;
                rig.rotation = Quaternion.Euler(0f, rig.eulerAngles.y + Mathf.DeltaAngle(current, desired), 0f);
            }
            Physics.SyncTransforms();
        }

        IEnumerator LookAt(Vector3 point, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (eye)
                {
                    var to = point - eye.position;
                    if (to.sqrMagnitude > .0001f) eye.rotation = Quaternion.LookRotation(to);
                }
                yield return null;
            }
        }

        string DbgObserve()
        {
            var st = binder.Ops.Find("Power");
            var to = st.panel.transform.position - eye.position;
            return "dist=" + to.magnitude.ToString("F2") + " dot=" + Vector3.Dot(eye.forward, to.normalized).ToString("F2") +
                   " diagnosed=" + mission.IsDiagnosed(0) + " full=" + mission.FullPatrol;
        }

        static Vector3 SocketAim(StationOps.StationView st)
        {
            var col = st.socket.GetComponentInChildren<Collider>();
            return col ? col.bounds.center : st.socket.transform.position;
        }

        static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude <= radius * radius;

        bool ClickCenterAt(Vector3 worldPoint)
        {
            if (!desktop || !eye) return false;
            var to = worldPoint - eye.position;
            if (to.sqrMagnitude < .0001f) return false;
            eye.rotation = Quaternion.LookRotation(to);
            return desktop.TryDispatchViewportCenter();
        }

        bool ClickScreenAt(Vector3 worldPoint)
        {
            if (!desktop) return false;
            var cam = Camera.main;
            if (!cam) return false;
            var sp = cam.WorldToScreenPoint(worldPoint);
            if (sp.z <= 0f) return false;
            return desktop.TryDispatchRay(new Vector2(sp.x, sp.y));
        }

        static Vector3 ColliderCenter(GameObject go)
        {
            if (!go) return Vector3.zero;
            var col = go.GetComponentInChildren<Collider>();
            return col ? col.bounds.center : go.transform.position;
        }

        static GameObject FindNamedExact(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t.gameObject;
            return null;
        }

        static GameObject FindNamed(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t.gameObject;
            return null;
        }

        static GameObject FindNamedContains(string part)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return t.gameObject;
            return null;
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            var path = Path.Combine(ProjectRoot,"Builds","OrbitVerification","phase");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path,"incomplete.txt"),log.ToString(),new UTF8Encoding(false));
            Debug.LogError("[DawnPhase] 看门狗超时");
            Finish(false);
        }

        void Finish(bool ok)
        {
            StopAllCoroutines();
            DawnPhaseVerify.Finish(ok);
        }

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        void Capture(string name, Vector3 position, Vector3 lookAt, float fov = 58f)
        {
            var main = Camera.main;
            if (!main || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("DawnPhaseShot");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.fieldOfView = fov;
            cam.transform.position = position;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - position).normalized, Vector3.up);
            var rt = RenderTexture.GetTemporary(1280, 720, 24);
            cam.targetTexture = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                var dir = Path.Combine(ProjectRoot, "Builds", "OrbitVerification", "phase", SessionState.GetBool("DawnPhase.ColdOnly", false) ? "opening" : "screenshots");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                shots++;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(tex);
                Destroy(go);
            }
        }
    }
}
