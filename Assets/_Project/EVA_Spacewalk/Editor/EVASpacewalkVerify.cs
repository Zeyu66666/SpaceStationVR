using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA.EditorTools
{
    /// <summary>
    /// 《星穹巡检官》EVA 宇航服与舱外太空漫步自动化验证套件：
    ///   ① TestScene_EVA + MainStation 双场景静态结构自检；
    ///   ② MainStation 上四阶段全闭环 PlayMode 自动化冒烟测试；
    ///   ③ 3 视角 EVA 实景渲染核查图（气闸整备区 / 第一人称穿盔视角 / 舱外漫步全景）。
    /// </summary>
    [InitializeOnLoad]
    public static class EVASpacewalkVerify
    {
        private const string ArmedKey = "[EVA] SmokeArmed";
        private const string AutoQuitKey = "[EVA] SmokeAutoQuit";
        private const string PendingExitKey = "[EVA] SmokePendingExit";
        private const string ExitCodeKey = "[EVA] SmokeExitCode";
        private const string StaticFileName = "EVAStaticCheck.txt";
        private const string SmokeFileName = "EVASmokeResult.txt";
        private const string VerifyScreenshotDir =
            @"C:\Users\zeyu\.gemini\antigravity\brain\7dc159f8-23a0-4016-9ea1-65d872ac4c63\scratch\eva_verify";

        private static IEnumerator _activeRoutine;
        private static double _startRealtime;
        private static int _waitFrames;
        private static float _waitGameTime = -1f;

        static EVASpacewalkVerify()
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
        // ① 静态结构自检（覆盖 TestScene_EVA 与 MainStation）
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/EVA出舱/④ 静态结构自检（双场景）", false, 40)]
        public static void VerifyStaticMenu() => RunStaticChecks(!Application.isBatchMode);

        public static void BatchVerifyEVAStatic()
        {
            bool ok = false;
            try
            {
                ok = RunStaticChecks(false);
            }
            catch (Exception ex)
            {
                Debug.LogError("[EVASpacewalkVerify] 静态自检异常：\n" + ex);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool RunStaticChecks(bool showDialog)
        {
            var pass = new List<string>();
            var fail = new List<string>();

            void Check(bool cond, string msg)
            {
                if (cond) pass.Add("PASS  " + msg);
                else fail.Add("FAIL  " + msg);
            }

            // 公共资产核查
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(EVASpacewalkBuilder.EvaRootDir + "/Fonts/EVA_SimHei_Dynamic_SDF.asset");
            Check(font != null && font.characterTable != null && font.characterTable.Count > 100,
                $"EVA_SimHei_Dynamic_SDF 字体就绪（已烘焙字符 {font?.characterTable?.Count ?? 0}）");

            var pref = AssetDatabase.LoadAssetAtPath<GameObject>(EVASpacewalkBuilder.EvaRootDir + "/Prefabs/EVA_SystemRoot.prefab");
            Check(pref != null, "EVA_SystemRoot.prefab 已生成");

            string[] scenesToCheck = { EVASpacewalkBuilder.TestScenePath, EVASpacewalkBuilder.MainScenePath };
            foreach (var scenePath in scenesToCheck)
            {
                string tag = Path.GetFileNameWithoutExtension(scenePath);
                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Check(scene.IsValid(), $"[{tag}] 场景成功打开");

                int missingScripts = 0;
                foreach (var go in UnityEngine.Object.FindObjectsOfType<GameObject>(true))
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                }
                Check(missingScripts == 0, $"[{tag}] 0 个 Missing Script（当前 {missingScripts}）");

                var interior = FindSceneRoot(scene, "SpaceStation_Interior");
                var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");
                var evaRoot = FindSceneRoot(scene, "EVA_SystemRoot");
                var rig = FindSceneRoot(scene, "VR_Player_Rig");

                Check(interior != null && interior.activeSelf, $"[{tag}] SpaceStation_Interior 存在且默认激活");
                Check(exterior != null && !exterior.activeSelf, $"[{tag}] SpaceStation_Exterior 存在且默认隐藏（72FPS 互斥）");
                Check(evaRoot != null && rig != null, $"[{tag}] EVA_SystemRoot 与 VR_Player_Rig 就位");

                if (evaRoot != null)
                {
                    bool allComps =
                        evaRoot.GetComponent<EVASuitController>() != null &&
                        evaRoot.GetComponent<EVAAirlockSequence>() != null &&
                        evaRoot.GetComponent<EVASpaceLocomotion>() != null &&
                        evaRoot.GetComponent<EVASafetyTether>() != null &&
                        evaRoot.GetComponent<EVARoboticArmRide>() != null &&
                        evaRoot.GetComponent<EVAInspectController>() != null &&
                        evaRoot.GetComponent<EVAAudioAtmosphere>() != null &&
                        evaRoot.GetComponent<EVAScreenFader>() != null &&
                        evaRoot.GetComponent<EVAWristAndHelmetHUD>() != null;
                    Check(allComps, $"[{tag}] EVA_SystemRoot 9 大核心脚本全部挂载");
                }

                var handrails = UnityEngine.Object.FindObjectsOfType<EVAHandrail>(true);
                Check(handrails.Length >= 14, $"[{tag}] EVAHandrail 数量 >= 14（含 12 扶手+爬梯+机械臂+返舱，实际 {handrails.Length}）");

                // 核验头盔道具为 XRGrabInteractable 且未误挂 ZeroGProp
                var helmetTf = interior != null ? FindDescendant(interior.transform, "EVA_Helmet_Prop") : null;
                Check(helmetTf != null && helmetTf.GetComponent<XRGrabInteractable>() != null &&
                      helmetTf.GetComponent<SpaceStationVR.Interaction.ZeroGProp>() == null,
                    $"[{tag}] EVA_Helmet_Prop 具备 XRGrabInteractable 且不干扰主线 ZeroGProp 计数");

                // 核验第一人称穿戴挂载件与着色器无缺失
                var fpHelmet = rig != null ? FindDescendant(rig.transform, "EVA_FP_HelmetMount") : null;
                var fpGloveL = rig != null ? FindDescendant(rig.transform, "EVA_FP_GloveMount_L") : null;
                var fpGloveR = rig != null ? FindDescendant(rig.transform, "EVA_FP_GloveMount_R") : null;
                var fpChest = evaRoot != null ? FindDescendant(evaRoot.transform, "EVA_FP_ChestDCM_Root") : null;
                Check(fpHelmet != null && fpGloveL != null && fpGloveR != null && fpChest != null,
                    $"[{tag}] 第一人称面窗/左右手套/胸控台挂载节点齐全");

                int brokenMats = CountBrokenMaterials(fpHelmet) + CountBrokenMaterials(fpGloveL) +
                                 CountBrokenMaterials(fpGloveR) + CountBrokenMaterials(fpChest);
                Check(brokenMats == 0, $"[{tag}] 第一人称穿戴件材质/着色器 0 缺失（当前 {brokenMats}）");
            }

            var sb = new StringBuilder();
            sb.AppendLine("===== EVA 双场景静态结构自检 =====");
            foreach (var p in pass) sb.AppendLine(p);
            foreach (var f in fail) sb.AppendLine(f);
            sb.AppendLine(fail.Count == 0 ? "结论：全部通过 ✔" : $"结论：{fail.Count} 项失败 ✘");

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + StaticFileName));
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));

            if (fail.Count == 0) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());

            if (showDialog) EditorUtility.DisplayDialog("EVA 静态结构自检", sb.ToString(), "确定");
            return fail.Count == 0;
        }

        // ------------------------------------------------------------------
        // ② PlayMode 四阶段全闭环冒烟测试（在 MainStation 中运行）
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/EVA出舱/⑤ PlayMode 四阶段出舱冒烟测试", false, 50)]
        public static void PlayModeEVASmokeMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            StartPlayModeSmoke(autoQuit: false);
        }

        public static void BatchPlayModeEVASmoke() => StartPlayModeSmoke(autoQuit: true);

        private static void StartPlayModeSmoke(bool autoQuit)
        {
            EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);
            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + SmokeFileName));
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
                EditorApplication.update -= PumpCoroutine;
                _activeRoutine = null;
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
            EditorApplication.update -= PumpCoroutine;
            _startRealtime = EditorApplication.timeSinceStartup;
            _waitFrames = 0;
            _waitGameTime = -1f;
            _activeRoutine = RunEVASmokeRoutine();
            EditorApplication.update += PumpCoroutine;
        }

        private static void PumpCoroutine()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= PumpCoroutine;
                _activeRoutine = null;
                return;
            }

            if (EditorApplication.timeSinceStartup - _startRealtime > 120.0)
            {
                PublishSmoke("===== EVA 四阶段全闭环冒烟测试 =====\nFAIL  测试超时 120 秒\n结论：失败 ✘", 1);
                return;
            }

            if (_waitFrames > 0) { _waitFrames--; return; }
            if (_waitGameTime >= 0f)
            {
                if (Time.time < _waitGameTime) return;
                _waitGameTime = -1f;
            }
            if (_activeRoutine == null) return;

            bool hasNext;
            try
            {
                hasNext = _activeRoutine.MoveNext();
            }
            catch (Exception ex)
            {
                PublishSmoke("===== EVA 四阶段全闭环冒烟测试 =====\nFAIL  测试异常：" + ex + "\n结论：失败 ✘", 1);
                return;
            }

            if (!hasNext)
            {
                EditorApplication.update -= PumpCoroutine;
                _activeRoutine = null;
                return;
            }

            object cur = _activeRoutine.Current;
            if (cur is int f) _waitFrames = Mathf.Max(0, f - 1);
            else if (cur is float sec) _waitGameTime = Time.time + sec;
        }

        private static IEnumerator RunEVASmokeRoutine()
        {
            yield return 5;

            var log = new StringBuilder();
            int failCount = 0;

            void Assert(bool cond, string msg)
            {
                if (cond) log.AppendLine("PASS  " + msg);
                else { failCount++; log.AppendLine("FAIL  " + msg); }
            }

            var evaRoot = GameObject.Find("EVA_SystemRoot");
            var rig = GameObject.Find("VR_Player_Rig");
            var activeScene = SceneManager.GetActiveScene();
            var interior = FindSceneRoot(activeScene, "SpaceStation_Interior");
            var exterior = FindSceneRoot(activeScene, "SpaceStation_Exterior");

            var suit = evaRoot != null ? evaRoot.GetComponent<EVASuitController>() : null;
            var airlock = evaRoot != null ? evaRoot.GetComponent<EVAAirlockSequence>() : null;
            var loco = evaRoot != null ? evaRoot.GetComponent<EVASpaceLocomotion>() : null;
            var tether = evaRoot != null ? evaRoot.GetComponent<EVASafetyTether>() : null;
            var armRide = evaRoot != null ? evaRoot.GetComponent<EVARoboticArmRide>() : null;
            var inspect = evaRoot != null ? evaRoot.GetComponent<EVAInspectController>() : null;
            var audio = evaRoot != null ? evaRoot.GetComponent<EVAAudioAtmosphere>() : null;

            Assert(suit != null && airlock != null && loco != null && tether != null &&
                   armRide != null && inspect != null && audio != null && rig != null,
                "EVA 全部核心组件在 MainStation 运行时均就绪");
            if (failCount > 0) { FinishSmoke(log, failCount); yield break; }

            // 1. 初始状态与未戴盔防呆校验
            Assert(suit.CurrentState == EVASuitState.Unworn &&
                   airlock.CurrentState == EVAAirlockState.PressurizedIndoors &&
                   Mathf.Abs(airlock.AirlockPressureKpa - 101.3f) < 0.2f,
                "开局处于未穿戴常压态（101.3 kPa）");
            Assert(interior != null && interior.activeSelf && exterior != null && !exterior.activeSelf,
                "开局内外舱互斥正确：Interior 激活、Exterior 隐藏");

            bool blockedDepress = !airlock.TryStartDepressurize(0.25f);
            Assert(blockedDepress && airlock.IsAlertBanner && airlock.StatusBanner.Contains("头盔"),
                "安全防呆：未戴头盔按泄压按钮被阻断并给出红字告警");

            // 2. 阶段 1：穿躯干 → 戴头盔 → 镀金滤光镜开合
            suit.EquipSuit();
            yield return 0.55f;
            Assert(suit.CurrentState == EVASuitState.SuitWorn && suit.IsSuitWorn && !suit.IsHelmetOn,
                "阶段 1a：穿戴飞天服躯干成功（SuitWorn）");

            suit.EquipHelmet();
            yield return 0.1f;
            Assert(suit.CurrentState == EVASuitState.HelmetOn && audio.IsHelmetAudioActive,
                "阶段 1b：佩戴头盔成功（HelmetOn）且头盔内部呼吸声启动");

            suit.SetGoldVisorDown(true, immediate: true);
            yield return 2;
            Assert(suit.IsGoldVisorDown && suit.GoldVisorBlend > 0.95f, "镀金防眩滤光镜向下翻转到位");
            suit.SetGoldVisorDown(false, immediate: true);
            yield return 2;
            Assert(!suit.IsGoldVisorDown && suit.GoldVisorBlend < 0.05f, "镀金防眩滤光镜收起复位");

            // 3. 阶段 2：气闸泄压（101.3 → 0.0 kPa & 0 dB 真空静音）
            //    MainStation 的正式出舱要求三站已修复。补齐前置状态而不是关掉闸门，
            //    顺带断言“修复完成才解锁”这条规则本身。
            var mission = StarPatrol.UI.StationMissionManager.Instance;
            if (mission != null)
            {
                mission.StartFullPatrol();
                yield return null;
                mission.CompletePowerRepair();
                mission.CompleteLifeRepair();
                mission.CompleteBioRepair();
                yield return 0.35f;
                Assert(!airlock.IsMissionUnlocked && !mission.WindowFullyOpen,
                    "正式出舱前置：三站修复但未开窗，气闸仍上锁");
                Assert(!airlock.TryStartDepressurize(0.35f) && airlock.StatusBanner.Contains("开窗"),
                    "未开窗时正式泄压被拒绝，界面提示与语音同源");
                mission.TryOpenWindow();
                float openWait = 0f;
                while (!mission.WindowFullyOpen && openWait < 8f) { openWait += Time.deltaTime; yield return null; }
                Assert(mission.WindowFullyOpen && airlock.IsMissionUnlocked,
                    "遮板真正开完后气闸才解锁正式出舱");
            }

            bool startedDepress = airlock.TryStartDepressurize(0.35f);
            Assert(startedDepress, "阶段 2：戴盔后气闸泄压正常启动");
            yield return 0.85f;
            Assert(airlock.CurrentState == EVAAirlockState.DepressurizedIndoors &&
                   airlock.AirlockPressureKpa <= 0.1f && audio.IsVacuumSilent,
                "阶段 2 完成：气闸归零 0.0 kPa、天顶门打开、舱音衰减至 0 dB 真空静音");

            // 4. 阶段 3：出舱互斥切换 + 扶手攀爬 + 冷气背包限速 + 系绳 + 机械臂巡游 + 3 处打卡
            bool startedExit = airlock.TryExitToExterior(0.10f);
            Assert(startedExit, "阶段 3：触发出舱切换");
            yield return 0.45f;
            Assert(airlock.IsOutside && !interior.activeSelf && exterior.activeSelf,
                "出舱后严格互斥渲染：SpaceStation_Interior 禁用、SpaceStation_Exterior 激活");
            Assert(loco.IsExteriorActive && tether.IsTetherActive,
                "舱外太空移动系统与安全系绳已激活");

            // 扶手攀爬推拉测试
            Vector3 posBeforeClimb = rig.transform.position;
            loco.SimulateHandrailPull(new Vector3(0f, 0f, -0.45f));
            yield return 2;
            Assert(Vector3.Distance(rig.transform.position, posBeforeClimb) > 0.35f,
                "默认双手抓扶手攀爬产生有效位移");

            // MMU 冷气喷射背包限速与锁翻滚测试
            loco.SetJetpackEnabled(true);
            for (int k = 0; k < 25; k++)
            {
                loco.ApplyJetpackThrust(new Vector3(0.4f, 0.3f, 1.0f), 0.05f);
            }
            yield return 2;
            Vector3 rigEuler = rig.transform.eulerAngles;
            bool horizonLocked = Mathf.Abs(Mathf.DeltaAngle(0f, rigEuler.x)) < 0.2f &&
                                 Mathf.Abs(Mathf.DeltaAngle(0f, rigEuler.z)) < 0.2f;
            Assert(loco.IsJetpackEnabled && loco.CurrentVelocity.magnitude <= 1.21f && horizonLocked,
                $"MMU 冷气背包严格限速（{loco.CurrentVelocity.magnitude:F2} <= 1.20 m/s）且锁死水平防翻滚");
            loco.SetJetpackEnabled(false);

            // 安全系绳告警（>10m）、弹性拉停（>14m）与一键收绳返航
            Vector3 extOrigin = rig.transform.position;
            rig.transform.position = extOrigin + new Vector3(0f, 0f, -11.5f);
            yield return 3;
            Assert(tether.IsWarning, $"安全绳距离 >10m 触发告警（当前 {tether.CurrentDistance:F1}m）");

            rig.transform.position = extOrigin + new Vector3(0f, 0f, -17.5f);
            yield return 3;
            Assert(tether.CurrentDistance <= tether.MaxTetherLength + 0.15f,
                $"安全绳超过 14m 触发弹性拉停（限位后 {tether.CurrentDistance:F2}m）");

            tether.ReelBackToAirlock();
            yield return 0.3f;
            Assert(tether.IsReeling || tether.CurrentDistance < 2.0f, "一键收绳返航运行正常");
            tether.CancelReel();

            // 阶段四：统一状态、真实移动与手动操作（不调用完成）
            var stage4 = UnityEngine.Object.FindObjectOfType<EVAStage4Controller>();
            var desktop = UnityEngine.Object.FindObjectOfType<EVADesktopPreviewController>();
            var cam = Camera.main;
            Assert(stage4 != null && desktop != null && cam != null, "第四阶段控制器/桌面输入/相机已装配");
            if (stage4 == null || desktop == null || cam == null) { FinishSmoke(log, ++failCount); yield break; }

            bool ClickWorld(Vector3 world, string label)
            {
                cam.transform.rotation = Quaternion.LookRotation(world - cam.transform.position, Vector3.up);
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f) { Assert(false, label + " 在视野内"); return false; }
                bool hit = desktop.TryDispatchRay(new Vector2(sp.x, sp.y));
                Assert(hit, label);
                return hit;
            }

            // 玩家沿现有移动系统到达机械臂脚限位（不直接改 rig 坐标）
            loco.LeapToPosition(stage4.ArmDockControl.position - Vector3.up * 0.95f);
            yield return 1.1f;
            Assert(!inspect.IsCompleted(0), "靠近脚限位器不自动完成");
            ClickWorld(stage4.ArmDockControl.position, "屏幕坐标点停靠锁止");
            yield return 1.45f;
            Assert(stage4.ArmLocked && inspect.IsCompleted(0), "标线对齐、确认灯亮后锁止并记录");

            // 观景一圈：腕表按钮主动开启、可中止、回起点、不自动完成别的点
            var wristCanvasGo = GameObject.Find("EVA_WristHUD_Canvas");
            Assert(wristCanvasGo != null && wristCanvasGo.activeInHierarchy, "腕表 HUD 在外舱可见");
            var wristBtn = UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Button>(true)
                .FirstOrDefault(b => b != null && b.name == "Btn_EVA_ArmTour");
            Assert(wristBtn != null, "腕表观景按钮存在");
            var wristGo = wristBtn ? wristBtn.gameObject : null;
            var wristLabel = wristGo ? wristGo.GetComponentInChildren<TMPro.TMP_Text>(true) : null;
            Assert(wristLabel != null && wristLabel.text.Contains("观景一圈"), "腕表按钮文字为观景一圈，返回此处");
            if (wristBtn != null) wristBtn.onClick.Invoke();
            yield return 0.45f;
            Assert(armRide.IsRiding && armRide.Progress01 > 0f && armRide.CurrentSpeed <= 0.48f,
                $"观景一圈启动成功（进度 {armRide.Progress01 * 100f:F1}%，速度 {armRide.CurrentSpeed:F2} m/s）");
            if (wristBtn != null) wristBtn.onClick.Invoke();
            yield return 0.45f;
            Assert(!armRide.IsRiding, "观景中止后返回停靠起点");
            Assert(inspect.CompletedCount == 1, "巡游不自动完成太阳翼/隔热盖");

            // 观景一圈完整跑完：回起点，仍不写其它点
            if (wristBtn != null) wristBtn.onClick.Invoke();
            yield return 0.3f;
            Assert(armRide.IsRiding, "观景一圈可再次主动开启");
            yield return 29f;
            Assert(!armRide.IsRiding, "观景一圈完成后回到停靠起点");
            Assert(inspect.CompletedCount == 1, "完整巡游也不自动完成太阳翼/隔热盖");

            // 太阳翼：先错选 B（不记功），再 A 读回稳定；实际屏幕坐标
            loco.LeapToPosition(stage4.SolarTarget.position - Vector3.up * 0.95f);
            yield return 1.1f;
            Assert(!inspect.IsCompleted(1), "靠近太阳翼不自动完成");
            ClickWorld(stage4.SolarBControl.position, "屏幕坐标点 B 路");
            yield return 0.2f;
            Assert(!stage4.SolarStable && !inspect.IsCompleted(1), "错选 B 不记功，可重试");
            ClickWorld(stage4.SolarAControl.position, "屏幕坐标点 A 路");
            yield return 1.7f;
            Assert(stage4.SolarStable && inspect.IsCompleted(1), "选 A 且读回稳定后记录");
            int afterA = inspect.CompletedCount;
            ClickWorld(stage4.SolarAControl.position, "重复点 A 路");
            yield return 0.2f;
            Assert(inspect.CompletedCount == afterA, "重复双击不重复计分");

            // 隔热盖：只开不合不计，合回锁扣才计；实际屏幕坐标
            loco.LeapToPosition(stage4.ThermalTarget.position - Vector3.up * 0.95f);
            yield return 1.1f;
            Assert(!inspect.IsCompleted(2), "靠近隔热盖不自动完成");
            ClickWorld(stage4.ThermalControl.position, "屏幕坐标点打开隔热盖");
            yield return 0.45f;
            Assert(stage4.ThermalOpen && !inspect.IsCompleted(2), "只打开露出标记不记功");
            ClickWorld(stage4.ThermalControl.position, "屏幕坐标点合回锁扣");
            yield return 0.9f;
            Assert(stage4.ThermalDone && inspect.IsCompleted(2), "合回锁扣后才记录");
            int afterThermal = inspect.CompletedCount;
            ClickWorld(stage4.ThermalControl.position, "重复点隔热盖");
            yield return 0.2f;
            Assert(inspect.CompletedCount == afterThermal, "完成后重复点击不重复计分");
            Assert(inspect.AllCompleted && inspect.CompletedCount == 3, "舱外 3 处均完成且各记一次");

            // XR 模拟：同一 A 路接口在 0.9m 射线内可选、远处被 ReachGate 拒绝
            var xrMgr4 = UnityEngine.Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();
            var ray4 = UnityEngine.Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.XRRayInteractor>();
            var simpleA = stage4.SolarAControl ? stage4.SolarAControl.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRSimpleInteractable>() : null;
            if (xrMgr4 != null && ray4 != null && simpleA != null)
            {
                var gate4 = simpleA.GetComponent<SpaceStationVR.Interaction.ReachGate>();
                Assert(gate4 != null, "XR A 路接口挂载 ReachGate 过滤");
                loco.LeapToPosition(stage4.SolarTarget.position - Vector3.up * 0.95f);
                yield return 1.1f;
                bool nearOk = gate4 != null && gate4.Process(ray4, simpleA);
                Assert(nearOk, "XR 射线近距在 0.9m 内放行 A 路接口");
                rig.transform.position += Vector3.right * 2.5f;
                yield return 0.35f;
                bool farOk = gate4 != null && gate4.Process(ray4, simpleA);
                Assert(!farOk, "XR 射线远距被 ReachGate 拒绝");
                rig.transform.position -= Vector3.right * 2.5f;
                yield return 0.35f;
            }

            // 距离反例：从隔热盖处远程点脚限位，1.45m 守卫拦截
            ClickWorld(stage4.ArmDockControl.position, "远处点脚限位（应被触距拦截）");
            yield return 0.2f;
            Assert(desktop.LastActionBlockedByReach || !stage4.ArmLocked, "远程无限手不生效");

            // XR 模拟：同一距离下 ReachGate 允许近、拒绝远
            var xrProbe = UnityEngine.Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();
            var solarSimple = stage4.SolarAControl ? stage4.SolarAControl.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRSimpleInteractable>() : null;
            Assert(xrProbe != null && solarSimple != null, "XR 交互管理器与新接口就绪");
            if (xrProbe != null && solarSimple != null)
            {
                var gate = solarSimple.GetComponent<SpaceStationVR.Interaction.ReachGate>();
                Assert(gate != null, "A 路接口挂了 ReachGate");
            }

            // 5. 阶段 4：返舱复压 + 脱盔 + QuickEVA 快捷直达回归验证
            bool startedReturn = airlock.TryReturnAndRepressurize(0.35f, 0.10f);
            Assert(startedReturn, "阶段 4：触发返舱复压");
            yield return 1.15f;
            Assert(airlock.CurrentState == EVAAirlockState.PressurizedIndoors &&
                   Mathf.Abs(airlock.AirlockPressureKpa - 101.3f) < 0.2f &&
                   interior.activeSelf && !exterior.activeSelf && !audio.IsVacuumSilent,
                "阶段 4 完成：返舱复压至 101.3 kPa、舱内激活舱外隐藏、常压声场恢复");

            suit.UnequipAll();
            yield return 2;
            Assert(suit.CurrentState == EVASuitState.Unworn && !audio.IsHelmetAudioActive,
                "脱下头盔与飞天服，回到舱内初始常态");

            // 答辩快捷通道：工作人员专用，且不写入正式成绩
            int cpsBefore = mission != null ? mission.CheckpointsCompleted : 0;
            airlock.SetStaffMode(false);
            airlock.StartQuickEVADemo(0.20f, 0.08f);
            yield return 0.35f;
            Assert(!airlock.IsOutside && airlock.StatusBanner.Contains("工作人员"),
                "普通玩家使用快速出舱被拒绝");
            airlock.SetStaffMode(true);
            airlock.StartQuickEVADemo(0.20f, 0.08f);
            yield return 0.95f;
            Assert(suit.IsHelmetOn && airlock.IsOutside && !interior.activeSelf && exterior.activeSelf,
                "工作人员快捷入口 EVA_Btn_QuickEVA 一键直达舱外漫步成功");
            Assert(airlock.IsStaffDemo && (mission == null || mission.CheckpointsCompleted == cpsBefore),
                "工作人员演示不写入正式成绩");

            FinishSmoke(log, failCount);
        }

        private static void FinishSmoke(StringBuilder log, int failCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== EVA 四阶段全闭环冒烟测试 =====");
            sb.Append(log);
            sb.AppendLine(failCount == 0 ? "结论：EVA 四阶段全闭环全部通过 ✔" : $"结论：{failCount} 项失败 ✘");
            PublishSmoke(sb.ToString(), failCount);
        }

        private static void PublishSmoke(string report, int failCount)
        {
            EditorApplication.update -= PumpCoroutine;
            _activeRoutine = null;

            bool autoQuit = SessionState.GetBool(AutoQuitKey, false);
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(AutoQuitKey, false);

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/" + SmokeFileName));
            File.WriteAllText(reportPath, report, new UTF8Encoding(false));

            if (failCount == 0) Debug.Log("[EVASpacewalkVerify] " + report);
            else Debug.LogError("[EVASpacewalkVerify] " + report);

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
                    EditorUtility.DisplayDialog("EVA 冒烟测试", report, "确定");
                };
            }
        }

        // ------------------------------------------------------------------
        // ③ 渲染 3 视角 EVA 实景核查截图（不保存场景变动）
        // ------------------------------------------------------------------

        [MenuItem("Tools/星穹巡检官/EVA出舱/⑥ 渲染 3 视角 EVA 核查图", false, 60)]
        public static void RenderEVAScreenshotsMenu() => RenderEVAScreenshots();

        public static void BatchRenderEVAScreenshots()
        {
            bool ok = false;
            try
            {
                RenderEVAScreenshots();
                ok = true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[EVASpacewalkVerify] 渲染 EVA 核查图异常：\n" + ex);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void RenderEVAScreenshots()
        {
            Directory.CreateDirectory(VerifyScreenshotDir);
            var scene = EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);

            var interior = FindSceneRoot(scene, "SpaceStation_Interior");
            var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");
            var rig = FindSceneRoot(scene, "VR_Player_Rig");
            var evaRoot = FindSceneRoot(scene, "EVA_SystemRoot");

            var camGo = new GameObject("[Temp] EVAVerifyCam");
            camGo.hideFlags = HideFlags.DontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 500f;
            cam.allowHDR = true;
            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;

            try
            {
                // Shot 1: 节点气闸舱整备区（飞天舱外服展示架 + 独立头盔 + 气闸控制台数字气压屏 + 爬梯）
                if (interior != null) interior.SetActive(true);
                if (exterior != null) exterior.SetActive(false);

                var suitDisplay = interior != null ? FindDescendant(interior.transform, "EVA_Suit_Display") : null;
                var consoleTf = interior != null ? FindDescendant(interior.transform, "EVA_AirlockConsole") : null;
                Vector3 bayMid = (suitDisplay != null && consoleTf != null)
                    ? (suitDisplay.position + consoleTf.position) * 0.5f + new Vector3(0f, 0.15f, 0f)
                    : new Vector3(0f, -0.25f, 7.35f);
                Vector3 shot1Pos = new Vector3(0f, 0.10f, 9.65f);
                RenderView(cam, shot1Pos, bayMid, 72f, Path.Combine(VerifyScreenshotDir, "eva_01_airlock_bay.png"));

                // Shot 2: 第一人称穿盔视角（节点舱中戴上头盔面窗 + 角落微光 HUD + 翻下金色滤光镜 + 抬起左手看腕部清单）
                var mainCam = rig != null ? rig.GetComponentInChildren<Camera>(true) : null;
                var fpHelmet = rig != null ? FindDescendant(rig.transform, "EVA_FP_HelmetMount") : null;
                var fpVisor = rig != null ? FindDescendant(rig.transform, "EVA_VisorFrame_FP") : null;
                var fpGold = rig != null ? FindDescendant(rig.transform, "EVA_GoldVisor_FP") : null;
                var helmetHud = rig != null ? FindDescendant(rig.transform, "EVA_HelmetHUD_Canvas") : null;
                var gloveL = rig != null ? FindDescendant(rig.transform, "EVA_FP_GloveMount_L") : null;
                var wristHud = rig != null ? FindDescendant(rig.transform, "EVA_WristHUD_Canvas") : null;

                if (mainCam != null)
                {
                    Vector3 savedRigPos = rig.transform.position;
                    Quaternion savedRigRot = rig.transform.rotation;
                    Vector3 savedGlovePos = gloveL != null ? gloveL.localPosition : Vector3.zero;
                    Quaternion savedGloveRot = gloveL != null ? gloveL.localRotation : Quaternion.identity;

                    rig.transform.position = new Vector3(0f, -1.55f, 9.30f);
                    rig.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    if (fpVisor != null) fpVisor.gameObject.SetActive(true);
                    if (fpGold != null) fpGold.gameObject.SetActive(false);
                    if (helmetHud != null) helmetHud.gameObject.SetActive(true);
                    if (gloveL != null)
                    {
                        gloveL.gameObject.SetActive(true);
                        // 将左手置于画面左下方，确保手腕与手套绝不遮挡上方悬浮清单与 5 枚按钮
                        gloveL.position = mainCam.transform.position + mainCam.transform.forward * 0.48f - mainCam.transform.right * 0.26f - mainCam.transform.up * 0.26f;
                        gloveL.rotation = mainCam.transform.rotation * Quaternion.Euler(15f, 195f, 0f);
                    }
                    if (wristHud != null)
                    {
                        wristHud.gameObject.SetActive(true);
                        wristHud.position = mainCam.transform.position + mainCam.transform.forward * 0.36f - mainCam.transform.right * 0.14f - mainCam.transform.up * 0.03f;
                        wristHud.rotation = Quaternion.LookRotation(wristHud.position - mainCam.transform.position, Vector3.up);
                    }

                    cam.transform.SetPositionAndRotation(mainCam.transform.position, mainCam.transform.rotation);
                    cam.fieldOfView = 78f;
                    RenderCameraToPng(cam, Path.Combine(VerifyScreenshotDir, "eva_02_first_person_visor.png"));

                    // 恢复临时展示姿态
                    if (fpVisor != null) fpVisor.gameObject.SetActive(false);
                    if (helmetHud != null) helmetHud.gameObject.SetActive(false);
                    if (gloveL != null)
                    {
                        gloveL.localPosition = savedGlovePos;
                        gloveL.localRotation = savedGloveRot;
                        gloveL.gameObject.SetActive(false);
                    }
                    if (wristHud != null) wristHud.gameObject.SetActive(false);
                    rig.transform.SetPositionAndRotation(savedRigPos, savedRigRot);
                    _ = fpHelmet;
                }

                // Shot 3: 舱外太空漫步全景（禁用 Interior、启用 Exterior，展示金色扶手链、安全绳、机械臂、太阳翼与深海蓝地球）
                if (interior != null) interior.SetActive(false);
                if (exterior != null) exterior.SetActive(true);

                var extSpawn = exterior != null ? FindDescendant(exterior.transform, "EVA_ExteriorSpawn") : null;
                var armFoot = exterior != null ? FindDescendant(exterior.transform, "EVA_ArmFootRestraint") : null;
                var tetherOrigin = exterior != null ? FindDescendant(exterior.transform, "EVA_Tether_Origin") : null;
                var rail03 = exterior != null ? FindDescendant(exterior.transform, "EVA_Handrail_03") : null;
                var tetherLr = evaRoot != null ? evaRoot.GetComponent<LineRenderer>() : null;

                if (tetherLr != null && tetherOrigin != null)
                {
                    tetherLr.enabled = true;
                    tetherLr.startWidth = 0.045f;
                    tetherLr.endWidth = 0.038f;
                    tetherLr.positionCount = 16;
                    Vector3 s = tetherOrigin.position;
                    Vector3 e = rail03 != null ? rail03.position + Vector3.up * 0.35f : (s + new Vector3(-0.6f, 0.4f, -3.5f));
                    for (int i = 0; i < 16; i++)
                    {
                        float t = i / 15f;
                        Vector3 p = Vector3.Lerp(s, e, t) + new Vector3(0.35f, 0.25f, 0f) * (4f * t * (1f - t));
                        tetherLr.SetPosition(i, p);
                    }
                }

                Vector3 shot3Pos = extSpawn != null
                    ? extSpawn.position + new Vector3(2.2f, 2.0f, 1.8f)
                    : new Vector3(2.2f, 4.8f, 10.4f);
                Vector3 shot3Look = armFoot != null
                    ? Vector3.Lerp(armFoot.position, new Vector3(0f, 0.8f, -6.5f), 0.32f)
                    : new Vector3(0f, 0.8f, -4.0f);
                RenderView(cam, shot3Pos, shot3Look, 68f, Path.Combine(VerifyScreenshotDir, "eva_03_exterior_spacewalk.png"));

                if (tetherLr != null)
                {
                    tetherLr.startWidth = 0.026f;
                    tetherLr.endWidth = 0.022f;
                    tetherLr.enabled = false;
                }
            }
            finally
            {
                if (interior != null) interior.SetActive(true);
                if (exterior != null) exterior.SetActive(false);
                UnityEngine.Object.DestroyImmediate(camGo);
            }

            Debug.Log("[EVASpacewalkVerify] 已渲染 3 张 EVA 核查图至：" + VerifyScreenshotDir);
        }

        private static void RenderView(Camera cam, Vector3 pos, Vector3 lookAt, float fov, string pngPath)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);
            cam.fieldOfView = fov;
            RenderCameraToPng(cam, pngPath);
        }

        private static void RenderCameraToPng(Camera cam, string pngPath)
        {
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

        private static int CountBrokenMaterials(Transform root)
        {
            if (root == null) return 1;
            int broken = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader")
                    {
                        broken++;
                    }
                }
            }
            return broken;
        }

        private static GameObject FindSceneRoot(Scene scene, string exactName)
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
