using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceStationVR.Interaction;
using SpaceStationVR.MemberD;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace SpaceStationVR.Integration.EditorTools
{
    /// <summary>
    /// 《星穹巡检官》主场景自动化验证工具：
    ///   ② 静态结构自检（Static）
    ///   ③ 两轮端到端 PlayMode 联调冒烟测试
    ///   ④ 渲染 3 角度主场景核查截图
    /// </summary>
    [InitializeOnLoad]
    public static class MainStationVerify
    {
        private const string MainScenePath = MainStationAssembler.MainScenePath;
        private const string ArmedKey = "[Integration] SmokeArmed";
        private const string AutoQuitKey = "[Integration] SmokeAutoQuit";
        private const string PendingExitKey = "[Integration] SmokePendingExit";
        private const string ExitCodeKey = "[Integration] SmokeExitCode";
        private const string ResultFileName = "MainStationSmokeResult.txt";
        private const string StaticFileName = "MainStationStaticCheck.txt";
        private const string VerifyScreenshotDir =
            @"C:\Users\zeyu\.gemini\antigravity\brain\7dc159f8-23a0-4016-9ea1-65d872ac4c63\scratch\unity_verify";

        private static IEnumerator _activeSmokeRoutine;
        private static double _smokeStartRealtime;
        private static int _waitRemainingFrames;
        private static float _waitTargetGameTime = -1f;

        static MainStationVerify()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            if (EditorApplication.isPlaying && SessionState.GetBool(ArmedKey, false))
            {
                StartSmokeCoroutine();
            }
            else if (!EditorApplication.isPlaying && SessionState.GetBool(PendingExitKey, false))
            {
                TriggerPendingBatchExit();
            }
        }

        // ------------------------------------------------------------------
        // ② 静态结构自检
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/总装/② 静态结构自检", false, 20)]
        public static void VerifyStaticMenu()
        {
            RunStaticChecks(showDialog: !Application.isBatchMode);
        }

        public static void BatchVerifyStatic()
        {
            bool passed = false;
            try
            {
                passed = RunStaticChecks(showDialog: false);
            }
            catch (Exception ex)
            {
                Debug.LogError("[MainStationVerify] 静态自检异常：\n" + ex);
            }
            EditorApplication.Exit(passed ? 0 : 1);
        }

        private static bool RunStaticChecks(bool showDialog)
        {
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            var pass = new List<string>();
            var fail = new List<string>();

            void Check(bool cond, string msg)
            {
                if (cond) pass.Add("PASS  " + msg);
                else fail.Add("FAIL  " + msg);
            }

            // 1. Missing Script 检查
            int missingScripts = 0;
            foreach (var go in UnityEngine.Object.FindObjectsOfType<GameObject>(true))
            {
                missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            }
            Check(missingScripts == 0, $"全场景 0 个 Missing Script（当前 {missingScripts}）");

            // 2. 唯一核心管理器与相机/音频监听器
            var managers = UnityEngine.Object.FindObjectsOfType<StationMissionManager>(true);
            Check(managers.Length == 1, $"StationMissionManager 唯一（{managers.Length}）");
            var mission = managers.Length > 0 ? managers[0] : null;

            var cams = UnityEngine.Object.FindObjectsOfType<Camera>(true);
            var mainCams = new List<Camera>();
            foreach (var c in cams)
            {
                if (c != null && c.gameObject.activeInHierarchy && c.CompareTag("MainCamera")) mainCams.Add(c);
            }
            Check(mainCams.Count == 1, $"激活 MainCamera 唯一（{mainCams.Count}）");
            if (mainCams.Count == 1)
            {
                var uac = mainCams[0].GetComponent<UniversalAdditionalCameraData>();
                Check(uac != null && uac.renderPostProcessing && uac.allowXRRendering,
                    "Main Camera 已挂载 UniversalAdditionalCameraData 且启用 PostProcessing + XR");
            }

            var listeners = UnityEngine.Object.FindObjectsOfType<AudioListener>(true);
            int activeListeners = 0;
            foreach (var l in listeners) if (l != null && l.enabled && l.gameObject.activeInHierarchy) activeListeners++;
            Check(activeListeners == 1, $"激活 AudioListener 唯一（{activeListeners}）");

            var xrMgrs = UnityEngine.Object.FindObjectsOfType<XRInteractionManager>(true);
            Check(xrMgrs.Length == 1, $"XRInteractionManager 唯一（{xrMgrs.Length}）");

            var eventSystems = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
            Check(eventSystems.Length == 1, $"EventSystem 唯一（{eventSystems.Length}）");
            if (eventSystems.Length == 1)
            {
                var xrui = eventSystems[0].GetComponent<XRUIInputModule>();
                var legacy = eventSystems[0].GetComponent<StandaloneInputModule>();
                Check(xrui != null && xrui.enableXRInput && xrui.enableMouseInput && legacy == null,
                    "EventSystem 已配置 XRUIInputModule（XR + 鼠标）且无冲突 StandaloneInputModule");
            }

            // 3. SpaceStation_Exterior 初始禁用 & Cabin_Floor 瞬移
            var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");
            Check(exterior != null && !exterior.activeSelf, "SpaceStation_Exterior 已加载且默认隐藏");

            var interior = FindSceneRoot(scene, "SpaceStation_Interior");
            Check(interior != null && interior.activeInHierarchy, "SpaceStation_Interior 存在且激活");
            if (interior != null)
            {
                var floor = FindDescendant(interior.transform, "Cabin_Floor");
                var tpArea = floor != null ? floor.GetComponent<TeleportationArea>() : null;
                var floorCol = floor != null ? floor.GetComponent<Collider>() : null;
                Check(floor != null && floorCol != null && tpArea != null && tpArea.interactionLayers.value == (1 << 31),
                    "Cabin_Floor 具备碰撞体与 TeleportationArea（第 31 层掩码）");
            }

            // 4. 3 道具 + 3 工位
            var expectedProps = new[] { ("Prop_BatteryCell", "PowerPart"), ("Prop_O2Filter", "LifePart"), ("Prop_SpacePlantBox", "BioPart") };
            var props = UnityEngine.Object.FindObjectsOfType<ZeroGProp>(true);
            Check(props.Length == 3, $"ZeroGProp 数量 = 3（实际 {props.Length}）");
            foreach (var (pName, lName) in expectedProps)
            {
                var go = GameObject.Find(pName);
                var rb = go != null ? go.GetComponent<Rigidbody>() : null;
                var grab = go != null ? go.GetComponent<XRGrabInteractable>() : null;
                int expectedMask = 1 << InteractionLayerMask.NameToLayer(lName);
                bool ok = go != null && rb != null && !rb.useGravity &&
                          Mathf.Approximately(rb.drag, 1.2f) && Mathf.Approximately(rb.angularDrag, 0.8f) &&
                          grab != null && grab.attachTransform != null && (grab.interactionLayers.value & expectedMask) != 0;
                Check(ok, $"道具 {pName} 物理参数与交互层 {lName} 就绪");
            }

            var stations = UnityEngine.Object.FindObjectsOfType<RepairStation>(true);
            Check(stations.Length == 3, $"RepairStation 数量 = 3（实际 {stations.Length}）");
            for (int i = 0; i < stations.Length; i++)
            {
                var st = stations[i];
                var so = new SerializedObject(st);
                var sock = so.FindProperty("socket").objectReferenceValue as XRSocketInteractor;
                var btn = so.FindProperty("restartButton").objectReferenceValue as XRBaseInteractable;
                var anchor = so.FindProperty("moduleAttachAnchor").objectReferenceValue as Transform;
                bool hasListener = st.OnStationRepaired.GetPersistentEventCount() >= 1;
                Check(sock != null && btn != null && anchor != null && hasListener,
                    $"工位 {st.StationId} 的插槽/按钮/锚点与 OnStationRepaired 持久化监听已绑");
            }

            // 5. 状态机灯光、遮光板、D 模块与事件校验
            if (mission != null)
            {
                var holo = mission.GetComponent<HoloUIManager>();
                Check(holo != null && holo.mission == mission, "Station_HoloTerminal 上 HoloUIManager 已关联状态机");

                var canvas = mission.GetComponent<Canvas>();
                Check(canvas != null && canvas.worldCamera != null, "全息终端 Canvas.worldCamera 已绑定主相机");
                Check(Mathf.Abs(mission.transform.position.y - 0.00f) <= 0.05f,
                    $"Station_HoloTerminal 高度已对齐玩家视线（y={mission.transform.position.y:F2}）");

                Check(mission.cabinLights != null && mission.cabinLights.Count == 4,
                    $"StationMissionManager.cabinLights = 4 盏舱灯（实际 {mission.cabinLights?.Count ?? 0}）");

                bool shutterOk = mission.shutters != null && mission.shutters.Length == 2;
                if (shutterOk)
                {
                    foreach (var s in mission.shutters)
                    {
                        if (s == null || s.board == null || s.closedMarker == null || s.openMarker == null)
                        {
                            shutterOk = false;
                            break;
                        }
                    }
                }
                Check(shutterOk, "舷窗 Top/Bottom 遮光板及 4 个 Closed/Open 标记已序列化");

                // 验证 OnPowerFixedEvent 绑定的是 Deactivate 而不是 OnSystemFixed
                Check(HasPersistentMethod(mission.OnPowerFixedEvent, "Deactivate") &&
                      !HasPersistentMethod(mission.OnPowerFixedEvent, "OnSystemFixed"),
                    "OnPowerFixedEvent 已绑定 VFX_PowerSparks.Deactivate（修好熄灭火花）");
                Check(HasPersistentMethod(mission.OnPowerFixedEvent, "HandlePowerFixed"),
                    "OnPowerFixedEvent 已绑定 HandlePowerFixed");
                Check(HasPersistentMethod(mission.OnLifeFixedEvent, "OnSystemFixed") &&
                      HasPersistentMethod(mission.OnLifeFixedEvent, "HandleLifeFixed"),
                    "OnLifeFixedEvent 已绑定气泡激活与音效");
                Check(HasPersistentMethod(mission.OnBioFixedEvent, "OnSystemFixed") &&
                      HasPersistentMethod(mission.OnBioFixedEvent, "HandleBioFixed"),
                    "OnBioFixedEvent 已绑定植物补光与音效");
                Check(HasPersistentMethod(mission.OnAllFixedEvent, "HandleAllFixed"),
                    "OnAllFixedEvent 已绑定 HandleAllFixed");
                Check(mission.OnMissionResetEvent.GetPersistentEventCount() >= 5,
                    $"OnMissionResetEvent 已绑定 3 特效 + 音效 + 地球复位（共 {mission.OnMissionResetEvent.GetPersistentEventCount()} 个监听）");

                var grow = GameObject.Find("VFX_BioGrowLight");
                var growLight = grow != null ? grow.GetComponentInChildren<Light>(true) : null;
                Check(growLight != null && (mission.cabinLights == null || !mission.cabinLights.Contains(growLight)),
                    "VFX_BioGrowLight 补光灯独立控制，未混入 cabinLights 红光警报组");
            }

            var audioMgrs = UnityEngine.Object.FindObjectsOfType<StationAudioManager>(true);
            var perfs = UnityEngine.Object.FindObjectsOfType<StationPerformanceSettings>(true);
            var bridges = UnityEngine.Object.FindObjectsOfType<StationAudioBridge>(true);
            var earth = GameObject.Find("Exterior_Earth");
            var rotator = earth != null ? earth.GetComponent<EarthRotator>() : null;
            Check(audioMgrs.Length == 1 && perfs.Length == 1 && bridges.Length == 1 && rotator != null,
                "StationAudioManager、StationPerformanceSettings(72FPS)、StationAudioBridge、EarthRotator 均就位");

            var sb = new StringBuilder();
            sb.AppendLine("===== MainStation 静态结构自检 =====");
            foreach (var p in pass) sb.AppendLine(p);
            foreach (var f in fail) sb.AppendLine(f);
            sb.AppendLine(fail.Count == 0 ? "结论：全部通过 ✔" : $"结论：{fail.Count} 项失败 ✘");

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + StaticFileName));
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));

            if (fail.Count == 0) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());

            if (showDialog)
            {
                EditorUtility.DisplayDialog("MainStation 静态结构自检", sb.ToString(), "确定");
            }
            return fail.Count == 0;
        }

        // ------------------------------------------------------------------
        // ③ 两轮端到端 PlayMode 冒烟测试
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/总装/③ 两轮全链路 PlayMode 冒烟测试", false, 30)]
        public static void PlayModeSmokeMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            StartPlayModeSmoke(autoQuit: false);
        }

        public static void BatchPlayModeSmoke()
        {
            StartPlayModeSmoke(autoQuit: true);
        }

        private static void StartPlayModeSmoke(bool autoQuit)
        {
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + ResultFileName));
            if (File.Exists(reportPath)) File.Delete(reportPath);

            SessionState.SetBool(PendingExitKey, false);
            SessionState.SetBool(ArmedKey, true);
            SessionState.SetBool(AutoQuitKey, autoQuit);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ArmedKey, false))
            {
                StartSmokeCoroutine();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= PumpSmokeCoroutine;
                _activeSmokeRoutine = null;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PendingExitKey, false))
            {
                TriggerPendingBatchExit();
            }
        }

        private static void TriggerPendingBatchExit()
        {
            int code = SessionState.GetInt(ExitCodeKey, 0);
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool(PendingExitKey, false);
                EditorApplication.Exit(code);
            };
        }

        private static void StartSmokeCoroutine()
        {
            EditorApplication.update -= PumpSmokeCoroutine;
            _smokeStartRealtime = EditorApplication.timeSinceStartup;
            _waitRemainingFrames = 0;
            _waitTargetGameTime = -1f;
            _activeSmokeRoutine = RunPlayModeSmokeRoutine();
            EditorApplication.update += PumpSmokeCoroutine;
        }

        private static void PumpSmokeCoroutine()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= PumpSmokeCoroutine;
                _activeSmokeRoutine = null;
                return;
            }

            if (EditorApplication.timeSinceStartup - _smokeStartRealtime > 120.0)
            {
                PublishSmokeResult("===== MainStation PlayMode 两轮联调 =====\nFAIL  冒烟测试超时 120 秒\n结论：失败 ✘", 1);
                return;
            }

            if (_waitRemainingFrames > 0)
            {
                _waitRemainingFrames--;
                return;
            }

            if (_waitTargetGameTime >= 0f)
            {
                if (Time.time < _waitTargetGameTime) return;
                _waitTargetGameTime = -1f;
            }

            if (_activeSmokeRoutine == null) return;

            bool hasNext;
            try
            {
                hasNext = _activeSmokeRoutine.MoveNext();
            }
            catch (Exception ex)
            {
                PublishSmokeResult("===== MainStation PlayMode 两轮联调 =====\nFAIL  测试脚本异常：" + ex + "\n结论：失败 ✘", 1);
                return;
            }

            if (!hasNext)
            {
                EditorApplication.update -= PumpSmokeCoroutine;
                _activeSmokeRoutine = null;
                return;
            }

            object current = _activeSmokeRoutine.Current;
            if (current is int frames)
            {
                _waitRemainingFrames = Mathf.Max(0, frames - 1);
            }
            else if (current is float waitSeconds)
            {
                _waitTargetGameTime = Time.time + waitSeconds;
            }
        }

        private static IEnumerator RunPlayModeSmokeRoutine()
        {
            // 等 5 帧确保 Awake/Start 完成
            yield return 5;

            var log = new StringBuilder();
            int failCount = 0;

            void Assert(bool cond, string msg)
            {
                if (cond) log.AppendLine("PASS  " + msg);
                else { failCount++; log.AppendLine("FAIL  " + msg); }
            }

            var mission = StationMissionManager.Instance;
            var holoUI = mission != null ? mission.GetComponent<HoloUIManager>() : null;
            var xrMgr = UnityEngine.Object.FindObjectOfType<XRInteractionManager>();
            var sparks = GameObject.Find("VFX_PowerSparks")?.GetComponent<VfxStateController>();
            var bubbles = GameObject.Find("VFX_OxygenBubbles")?.GetComponent<VfxStateController>();
            var grow = GameObject.Find("VFX_BioGrowLight")?.GetComponent<VfxStateController>();
            var earthTf = GameObject.Find("Exterior_Earth")?.transform;

            var powerStation = GameObject.Find("Station_Power")?.GetComponent<RepairStation>();
            var lifeStation = GameObject.Find("Station_LifeSupport")?.GetComponent<RepairStation>();
            var bioStation = GameObject.Find("Station_BioLab")?.GetComponent<RepairStation>();

            var batteryProp = GameObject.Find("Prop_BatteryCell")?.GetComponent<ZeroGProp>();
            var o2Prop = GameObject.Find("Prop_O2Filter")?.GetComponent<ZeroGProp>();
            var plantProp = GameObject.Find("Prop_SpacePlantBox")?.GetComponent<ZeroGProp>();

            Assert(mission != null && holoUI != null && xrMgr != null, "核心管理器 Instance 均就绪");
            Assert(sparks != null && bubbles != null && grow != null && earthTf != null, "3 特效与地球节点就绪");
            Assert(powerStation != null && lifeStation != null && bioStation != null, "3 工位 RepairStation 就绪");
            Assert(batteryProp != null && o2Prop != null && plantProp != null, "3 失重道具 ZeroGProp 就绪");

            if (failCount > 0)
            {
                FinishSmoke(log, failCount);
                yield break;
            }

            var powerSocket = GameObject.Find("Socket_Power").GetComponent<XRSocketInteractor>();
            var lifeSocket = GameObject.Find("Socket_LifeSupport").GetComponent<XRSocketInteractor>();
            var bioSocket = GameObject.Find("Socket_BioLab").GetComponent<XRSocketInteractor>();

            var powerButton = GameObject.Find("Power_Restart_Button").GetComponent<XRSimpleInteractable>();
            var lifeButton = GameObject.Find("LifeSupport_Restart_Button").GetComponent<XRSimpleInteractable>();
            var bioButton = GameObject.Find("BioLab_Launch_Button").GetComponent<XRSimpleInteractable>();

            var batteryGrab = batteryProp.GetComponent<XRGrabInteractable>();
            var o2Grab = o2Prop.GetComponent<XRGrabInteractable>();
            var plantGrab = plantProp.GetComponent<XRGrabInteractable>();

            Vector3 closedTop = mission.shutters[0].closedMarker.position;
            Vector3 closedBottom = mission.shutters[1].closedMarker.position;
            Quaternion earthStartRot = earthTf.rotation;

            // 1. 初始状态核验
            Assert(!mission.IsMissionRunning, "开局未点开始前 IsMissionRunning == false");
            Assert(sparks.IsActive && !bubbles.IsActive && !grow.IsActive, "开局特效状态正确：火花亮、气泡与补光灭");
            AssertLightsColor(mission, mission.alarmColor, "开局 4 盏舱灯处于红光警报状态", Assert);

            // 2. 错件交互层防呆核验
            Assert(!xrMgr.CanSelect((IXRSelectInteractor)powerSocket, (IXRSelectInteractable)o2Grab), "防呆验证：能源插槽拒绝氧滤芯");
            Assert(!xrMgr.CanSelect((IXRSelectInteractor)lifeSocket, (IXRSelectInteractable)plantGrab), "防呆验证：生保插槽拒绝植物盒");
            Assert(!xrMgr.CanSelect((IXRSelectInteractor)bioSocket, (IXRSelectInteractable)batteryGrab), "防呆验证：实验插槽拒绝电池匣");
            Assert(xrMgr.CanSelect((IXRSelectInteractor)powerSocket, (IXRSelectInteractable)batteryGrab) &&
                   xrMgr.CanSelect((IXRSelectInteractor)lifeSocket, (IXRSelectInteractable)o2Grab) &&
                   xrMgr.CanSelect((IXRSelectInteractor)bioSocket, (IXRSelectInteractable)plantGrab),
                   "防呆验证：三工位插槽均允许对应正确配件");

            // 3. 第 1 轮：点击「开始巡检」→ 先修 BioLab → LifeSupport → 最后修 Power
            holoUI.OnClickStart();
            yield return 2;
            Assert(mission.IsMissionRunning, "点击开始后 IsMissionRunning == true");
            Assert(holoUI.welcomePanel != null && !holoUI.welcomePanel.activeSelf &&
                   holoUI.hudPanel != null && holoUI.hudPanel.activeSelf, "欢迎页隐藏、巡检主界面显示");

            // 修复 BioLab
            xrMgr.SelectEnter((IXRSelectInteractor)bioSocket, (IXRSelectInteractable)plantGrab);
            yield return 0.05f;
            bioButton.activated.Invoke(new ActivateEventArgs { interactableObject = bioButton });
            yield return 2;
            Assert(mission.IsBioFixed && grow.IsActive, "第 1 轮 BioLab 修复成功且 VFX_BioGrowLight 亮起");

            // 修复 LifeSupport
            xrMgr.SelectEnter((IXRSelectInteractor)lifeSocket, (IXRSelectInteractable)o2Grab);
            yield return 0.05f;
            lifeButton.activated.Invoke(new ActivateEventArgs { interactableObject = lifeButton });
            yield return 2;
            Assert(mission.IsLifeFixed && bubbles.IsActive, "第 1 轮 LifeSupport 修复成功且 VFX_OxygenBubbles 冒泡");

            // 最后修复 Power（回归验证：能源最后修仍需熄火花 + 舱灯转冷白 + 开窗）
            xrMgr.SelectEnter((IXRSelectInteractor)powerSocket, (IXRSelectInteractable)batteryGrab);
            yield return 0.05f;
            powerButton.activated.Invoke(new ActivateEventArgs { interactableObject = powerButton });
            yield return 2;
            Assert(mission.IsPowerFixed && !sparks.IsActive, "第 1 轮 Power 修复成功且 VFX_PowerSparks 已熄灭");
            AssertLightsColor(mission, mission.normalColor, "第 1 轮能源最后修好后，4 盏舱灯变冷白光", Assert);

            // 等待舷窗打开动画结束
            yield return mission.shutterDelay + mission.shutterDuration + 0.6f;
            Assert(mission.IsAllFixed && mission.IsMissionComplete, "第 1 轮三站全修复完成");
            Assert(mission.HasReachedOpenMarker(0) && mission.HasReachedOpenMarker(1), "第 1 轮舷窗 Top/Bottom 均达到 Open 标记并收拢至 18%");
            Assert(mission.resultPanel != null && mission.resultPanel.activeSelf, "第 1 轮开窗后结算面板已显示");

            float earthRotatedDeg = Quaternion.Angle(earthStartRot, earthTf.rotation);
            Assert(earthRotatedDeg > 1.0f, $"EarthRotator 正在稳定自转（已转过 {earthRotatedDeg:F2}°）");

            // 4. 验证 RestartMission 完整复位
            mission.RestartMission();
            yield return 0.12f;
            Assert(!mission.IsMissionRunning && !mission.IsMissionComplete && mission.FixedCount == 0,
                "RestartMission 后状态与进度清零");
            Assert(!powerStation.HasRepairedThisRound && !powerStation.IsModuleInserted &&
                   !lifeStation.HasRepairedThisRound && !lifeStation.IsModuleInserted &&
                   !bioStation.HasRepairedThisRound && !bioStation.IsModuleInserted,
                "RestartMission 后 3 个工位 HasRepaired / IsModuleInserted 均复位");
            Assert(!batteryProp.IsInserted && !o2Prop.IsInserted && !plantProp.IsInserted,
                "RestartMission 后 3 个道具均退出插槽选择");
            float dBat = Vector3.Distance(batteryProp.transform.position, batteryProp.SpawnPosition);
            float dO2 = Vector3.Distance(o2Prop.transform.position, o2Prop.SpawnPosition);
            float dBio = Vector3.Distance(plantProp.transform.position, plantProp.SpawnPosition);
            Assert(dBat <= 0.15f && dO2 <= 0.15f && dBio <= 0.15f,
                $"RestartMission 后 3 个道具均回到出生点（误差 {dBat:F3}/{dO2:F3}/{dBio:F3} m）");
            Assert(sparks.IsActive && !bubbles.IsActive && !grow.IsActive,
                "RestartMission 后特效复位（火花重燃，气泡/补光灭）");
            Assert(Vector3.Distance(mission.shutters[0].board.position, closedTop) <= 0.02f &&
                   Vector3.Distance(mission.shutters[1].board.position, closedBottom) <= 0.02f,
                "RestartMission 后舷窗已回到 Closed 标记");
            AssertLightsColor(mission, mission.alarmColor, "RestartMission 后 4 盏舱灯恢复红光警报", Assert);

            // 5. 第 2 轮：通过 UI「重新/再次巡检」按钮开始，按 Power → LifeSupport → BioLab 顺序通关
            holoUI.OnClickAssay();
            yield return 0.12f;
            Assert(mission.IsMissionRunning, "第 2 轮通过 OnClickAssay 进入巡检状态");

            xrMgr.SelectEnter((IXRSelectInteractor)powerSocket, (IXRSelectInteractable)batteryGrab);
            yield return 0.05f;
            powerButton.activated.Invoke(new ActivateEventArgs { interactableObject = powerButton });
            yield return 2;
            Assert(mission.IsPowerFixed && !sparks.IsActive, "第 2 轮 Power 先修成功、火花熄灭");

            xrMgr.SelectEnter((IXRSelectInteractor)lifeSocket, (IXRSelectInteractable)o2Grab);
            yield return 0.05f;
            lifeButton.activated.Invoke(new ActivateEventArgs { interactableObject = lifeButton });
            yield return 2;
            Assert(mission.IsLifeFixed && bubbles.IsActive, "第 2 轮 LifeSupport 修复成功、气泡开启");

            xrMgr.SelectEnter((IXRSelectInteractor)bioSocket, (IXRSelectInteractable)plantGrab);
            yield return 0.05f;
            bioButton.activated.Invoke(new ActivateEventArgs { interactableObject = bioButton });
            yield return 2;
            Assert(mission.IsBioFixed && grow.IsActive, "第 2 轮 BioLab 修复成功、补光亮起");

            yield return mission.shutterDelay + mission.shutterDuration + 0.6f;
            Assert(mission.HasReachedOpenMarker(0) && mission.HasReachedOpenMarker(1), "第 2 轮舷窗再度顺利开启");
            Assert(mission.resultPanel != null && mission.resultPanel.activeSelf, "第 2 轮结算面板再次弹出");

            FinishSmoke(log, failCount);
        }

        private static void FinishSmoke(StringBuilder log, int failCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== MainStation 两轮全链路 PlayMode 冒烟测试 =====");
            sb.Append(log);
            sb.AppendLine(failCount == 0 ? "结论：两轮全链路全部通过 ✔" : $"结论：{failCount} 项失败 ✘");
            PublishSmokeResult(sb.ToString(), failCount);
        }

        private static void PublishSmokeResult(string report, int failCount)
        {
            EditorApplication.update -= PumpSmokeCoroutine;
            _activeSmokeRoutine = null;

            bool autoQuit = SessionState.GetBool(AutoQuitKey, false);
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(AutoQuitKey, false);

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + ResultFileName));
            File.WriteAllText(reportPath, report, new UTF8Encoding(false));

            if (failCount == 0) Debug.Log("[MainStationVerify] " + report);
            else Debug.LogError("[MainStationVerify] " + report);

            if (autoQuit)
            {
                SessionState.SetBool(PendingExitKey, true);
                SessionState.SetInt(ExitCodeKey, failCount == 0 ? 0 : 1);
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                else TriggerPendingBatchExit();
            }
            else
            {
                EditorApplication.delayCall += () =>
                {
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                    EditorUtility.DisplayDialog("MainStation 冒烟测试", report, "确定");
                };
            }
        }

        private static void AssertLightsColor(
            StationMissionManager mission,
            Color expected,
            string msg,
            Action<bool, string> assert)
        {
            bool allMatch = mission.cabinLights != null && mission.cabinLights.Count == 4;
            if (allMatch)
            {
                for (int i = 0; i < mission.cabinLights.Count; i++)
                {
                    var l = mission.cabinLights[i];
                    if (l == null) { allMatch = false; break; }
                    float diff = Mathf.Abs(l.color.r - expected.r) +
                                 Mathf.Abs(l.color.g - expected.g) +
                                 Mathf.Abs(l.color.b - expected.b);
                    if (diff > 0.08f) { allMatch = false; break; }
                }
            }
            assert(allMatch, msg);
        }

        // ------------------------------------------------------------------
        // ④ 渲染 3 角度总装实景核查图（不保存场景变动）
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/总装/④ 渲染总装实景核查图", false, 40)]
        public static void RenderVerifyScreenshotsMenu()
        {
            RenderVerifyScreenshots();
        }

        public static void BatchRenderVerifyScreenshots()
        {
            bool ok = false;
            try
            {
                RenderVerifyScreenshots();
                ok = true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[MainStationVerify] 渲染核查图异常：\n" + ex);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void RenderVerifyScreenshots()
        {
            Directory.CreateDirectory(VerifyScreenshotDir);
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

            var camGo = new GameObject("[Temp] VerifyCamera");
            camGo.hideFlags = HideFlags.DontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.fieldOfView = 68f;
            cam.allowHDR = true;
            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;

            StationMissionManager mission = null;
            VfxStateController grow = null;
            try
            {
                // Shot 1: VR 出生点望向核心大厅与 Station_HoloTerminal
                var sparks = GameObject.Find("VFX_PowerSparks")?.GetComponent<VfxStateController>();
                if (sparks != null) sparks.Activate();
                SimulateAllPlayingParticles();
                RenderView(cam, new Vector3(0f, 0.05f, 2.20f), new Vector3(0f, 0.00f, -0.25f), 68f,
                    Path.Combine(VerifyScreenshotDir, "view_01_player_spawn.png"));

                // Shot 2: 能源机柜 + 浮空电池匣 + 重启按钮 + 故障火花
                RenderView(cam, new Vector3(0.05f, 0.12f, 2.00f), new Vector3(1.32f, -0.35f, 0.50f), 62f,
                    Path.Combine(VerifyScreenshotDir, "view_02_power_and_life.png"));

                // Shot 3: 实验台 + 植物盒 + 补光开启 + 遮光板全部敞开望向地球
                mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
                if (mission != null && mission.shutters != null && mission.shutters.Length >= 2)
                {
                    mission.SetShutters(mission.shutters[0], mission.shutters[1]);
                    mission.ApplyShutterProgress(1f);
                }
                grow = GameObject.Find("VFX_BioGrowLight")?.GetComponent<VfxStateController>();
                if (grow != null) grow.Activate();
                SimulateAllPlayingParticles();

                RenderView(cam, new Vector3(0f, 0.15f, -4.55f), new Vector3(0f, -0.15f, -7.80f), 68f,
                    Path.Combine(VerifyScreenshotDir, "view_03_biolab_cupola.png"));
            }
            finally
            {
                if (mission != null) mission.RestoreShutters();
                if (grow != null) grow.Deactivate();
                UnityEngine.Object.DestroyImmediate(camGo);
            }

            Debug.Log("[MainStationVerify] 已渲染 3 张主场景核查截图至：" + VerifyScreenshotDir);
        }

        private static void SimulateAllPlayingParticles()
        {
            foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
            {
                if (ps != null && ps.gameObject.activeInHierarchy)
                {
                    ps.Simulate(1.2f, true, true);
                }
            }
        }

        private static void RenderView(Camera cam, Vector3 pos, Vector3 lookAt, float fov, string pngPath)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);
            cam.fieldOfView = fov;

            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();

            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());

            cam.targetTexture = null;
            RenderTexture.active = prev;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        private static bool HasPersistentMethod(UnityEventBase evt, string methodName)
        {
            if (evt == null) return false;
            int count = evt.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (evt.GetPersistentMethodName(i) == methodName) return true;
            }
            return false;
        }

        private static GameObject FindSceneRoot(UnityEngine.SceneManagement.Scene scene, string exactName)
        {
            if (!scene.IsValid()) return null;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name == exactName) return roots[i];
            }
            return null;
        }

        private static Transform FindDescendant(Transform root, string exactName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == exactName) return t;
            }
            return null;
        }
    }
}
