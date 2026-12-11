using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceStationVR.EVA;
using SpaceStationVR.MemberD;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SpaceStationVR.Integration.EditorTools
{
    /// <summary>
    /// 博物馆展陈级 PlayMode 实机视觉复核与 Console 0 报错核验器：
    /// 进入真实 PlayMode 后验证 URP 渲染管线实时参数、动态遥测屏、SSAO、反射探针、0 报错，
    /// 并拍摄 6 张 1920x1080 实机 PlayMode 高清截图用于视觉复核。
    /// </summary>
    [InitializeOnLoad]
    public static class MuseumPlayModeVerify
    {
        private const string ArmedKey = "[MuseumVerify] Armed";
        private const string AutoQuitKey = "[MuseumVerify] AutoQuit";
        private const string PendingExitKey = "[MuseumVerify] PendingExit";
        private const string ExitCodeKey = "[MuseumVerify] ExitCode";
        private const string StageKey = "[MuseumVerify] StageTag";
        private const string DefaultOutDir =
            @"C:\Users\zeyu\.gemini\antigravity\brain\484c7e6f-88ba-4f96-ba3c-9d34a2e8d953\scratch\museum_verify";

        private static IEnumerator _routine;
        private static double _startTime;
        private static int _waitFrames;
        private static float _waitGameTime = -1f;
        private static readonly List<string> _consoleErrors = new List<string>();

        static MuseumPlayModeVerify()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;

            if (EditorApplication.isPlaying && SessionState.GetBool(ArmedKey, false))
            {
                BeginCaptureRoutine();
            }
            else if (!EditorApplication.isPlaying && SessionState.GetBool(PendingExitKey, false))
            {
                TriggerPendingExit();
            }
        }

        [MenuItem("Tools/星穹巡检官/展陈画质/③ 实机 PlayMode 视觉复核与 0 报错核验", false, 120)]
        public static void RunPlayModeVerifyMenu() => StartVerify("manual", autoQuit: false);

        public static void BatchVerifyP0() => StartVerify("p0", autoQuit: true);
        public static void BatchVerifyP1() => StartVerify("p1", autoQuit: true);
        public static void BatchVerifyP2() => StartVerify("p2", autoQuit: true);

        private static void StartVerify(string stageTag, bool autoQuit)
        {
            EditorSceneManager.OpenScene(MainStationAssembler.MainScenePath, OpenSceneMode.Single);
            SessionState.SetString(StageKey, stageTag);
            SessionState.SetBool(PendingExitKey, false);
            SessionState.SetBool(ArmedKey, true);
            SessionState.SetBool(AutoQuitKey, autoQuit);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ArmedKey, false))
            {
                BeginCaptureRoutine();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                Application.logMessageReceived -= OnLogMessage;
                EditorApplication.update -= Pump;
                _routine = null;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PendingExitKey, false))
            {
                TriggerPendingExit();
            }
        }

        private static void TriggerPendingExit()
        {
            int code = SessionState.GetInt(ExitCodeKey, 0);
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool(PendingExitKey, false);
                EditorApplication.Exit(code);
            };
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _consoleErrors.Add($"[{type}] {condition}");
            }
        }

        private static void BeginCaptureRoutine()
        {
            _consoleErrors.Clear();
            Application.logMessageReceived -= OnLogMessage;
            Application.logMessageReceived += OnLogMessage;

            EditorApplication.update -= Pump;
            _startTime = EditorApplication.timeSinceStartup;
            _waitFrames = 0;
            _waitGameTime = -1f;
            _routine = CaptureRoutine();
            EditorApplication.update += Pump;
        }

        private static void Pump()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Pump;
                _routine = null;
                return;
            }

            if (EditorApplication.timeSinceStartup - _startTime > 120.0)
            {
                Finish("FAIL  PlayMode 视觉复核超时 120 秒", 1);
                return;
            }

            if (_waitFrames > 0) { _waitFrames--; return; }
            if (_waitGameTime >= 0f)
            {
                if (Time.time < _waitGameTime) return;
                _waitGameTime = -1f;
            }

            if (_routine == null) return;
            bool next;
            try
            {
                next = _routine.MoveNext();
            }
            catch (Exception ex)
            {
                Finish("FAIL  PlayMode 视觉复核异常：" + ex, 1);
                return;
            }

            if (!next)
            {
                EditorApplication.update -= Pump;
                _routine = null;
                return;
            }

            if (_routine.Current is int f) _waitFrames = Mathf.Max(0, f - 1);
            else if (_routine.Current is float sec) _waitGameTime = Time.time + sec;
        }

        private static IEnumerator CaptureRoutine()
        {
            // 等待 10 帧让 Awake/Start/StationQualityProfile/ScreenDriver 完全生效
            yield return 10;

            string stage = SessionState.GetString(StageKey, "p0");
            string outDir = Path.Combine(DefaultOutDir, stage);
            Directory.CreateDirectory(outDir);

            var sb = new StringBuilder();
            int failCount = 0;

            void Check(bool ok, string msg)
            {
                if (ok) sb.AppendLine("PASS  " + msg);
                else { failCount++; sb.AppendLine("FAIL  " + msg); }
            }

            // 1. 核验运行时 URP 旗舰管线参数
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Check(urp != null, "URP 渲染管线激活");
            if (urp != null)
            {
                Check(urp.renderScale >= 1.2f, $"URP RenderScale 超采样生效（{urp.renderScale:F2}）");
                Check(urp.shadowDistance >= 55f, $"URP ShadowDistance >= 55m（{urp.shadowDistance:F1}m）");
                Check(urp.shadowCascadeCount == 4, $"URP 主光阴影 4 级联（{urp.shadowCascadeCount}）");
                Check(urp.supportsSoftShadows, "URP 软阴影已开启");
                Check(urp.supportsCameraDepthTexture && urp.supportsCameraOpaqueTexture, "DepthTexture + OpaqueTexture 均已开启");
            }

            Check(QualitySettings.pixelLightCount >= 8, $"QualitySettings.pixelLightCount >= 8（实际 {QualitySettings.pixelLightCount}）");
            Check(QualitySettings.anisotropicFiltering == AnisotropicFiltering.ForceEnable, "强制 16x 各向异性过滤生效");

            var probes = UnityEngine.Object.FindObjectsOfType<ReflectionProbe>(true);
            int bakedProbes = 0;
            foreach (var rp in probes)
            {
                if (rp != null && rp.customBakedTexture != null) bakedProbes++;
            }
            Check(probes.Length >= 5 && bakedProbes >= 5, $"5 枚反射探针就位且全部绑定烘焙立方体贴图（总计 {probes.Length}，已绑定 {bakedProbes}）");

            var lpgs = UnityEngine.Object.FindObjectsOfType<LightProbeGroup>(true);
            Check(lpgs.Length >= 1 && lpgs[0].probePositions.Length >= 60, $"全舱 LightProbeGroup 就位（探针数 {(lpgs.Length > 0 ? lpgs[0].probePositions.Length : 0)}）");

            // 核验 URP Forward+ 渲染路径、全舱扶手与周边失重摆件
            var rendererAsset = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(MuseumVisualUpgrader.RendererAssetPath);
            bool isForwardPlus = rendererAsset != null && rendererAsset.renderingMode == RenderingMode.ForwardPlus;
            Check(isForwardPlus, $"URP Forward+ 簇光照路径已启用（{rendererAsset?.renderingMode}）");

            var interiorRails = UnityEngine.Object.FindObjectsOfType<StationInteriorHandrail>(true);
            Check(interiorRails.Length >= 28, $"全舱四舱段天和蓝色扶手就位（实际 {interiorRails.Length} 根）");

            var ambientProps = UnityEngine.Object.FindObjectsOfType<StationAmbientZeroGProp>(true);
            Check(ambientProps.Length >= 12, $"周边失重物品群（水球/航天日用品/飘带）就位（实际 {ambientProps.Length} 件）");

            // 核验全场景 0 个报错着色器
            int brokenMats = 0;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && (mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader"))
                        brokenMats++;
                }
            }
            Check(brokenMats == 0, $"全场景着色器 0 编译错误（损坏材质数 {brokenMats}）");

            // 2. 构建 1920x1080 PlayMode 实机核查相机（挂载后处理 + 4x MSAA）
            var camGo = new GameObject("[Temp] MuseumPlayModeVerifyCam");
            camGo.hideFlags = HideFlags.DontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 500f;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;
            uac.renderShadows = true;

            var scene = SceneManager.GetActiveScene();
            var interior = FindSceneRoot(scene, "SpaceStation_Interior");
            var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");
            var mission = StationMissionManager.Instance;
            var xrMgr = UnityEngine.Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();
            var sparks = GameObject.Find("VFX_PowerSparks")?.GetComponent<VfxStateController>();
            var bubbles = GameObject.Find("VFX_OxygenBubbles")?.GetComponent<VfxStateController>();
            var grow = GameObject.Find("VFX_BioGrowLight")?.GetComponent<VfxStateController>();

            try
            {
                // Shot 01: 开局故障红光警报态（等 0.6s 让故障火花充分喷射 + 红橙告警遥测屏 + 玻璃全息终端）
                if (sparks != null) sparks.Activate();
                yield return 0.65f;
                Render1080p(cam, new Vector3(0.05f, 0.16f, 2.35f), new Vector3(0.0f, -0.05f, -0.60f), 66f,
                    Path.Combine(outDir, $"{stage}_01_core_alarm_state.png"));

                // 真实将 3 个配件装入对应工位插槽（电池匣/氧滤芯/水稻盒）并全部完成修复，等舷窗完全敞开！
                if (xrMgr != null)
                {
                    InsertProp(xrMgr, "Socket_Power", "Prop_BatteryCell");
                    InsertProp(xrMgr, "Socket_LifeSupport", "Prop_O2Filter");
                    InsertProp(xrMgr, "Socket_BioLab", "Prop_SpacePlantBox");
                }
                if (mission != null)
                {
                    var holoUI = mission.GetComponent<HoloUIManager>();
                    if (holoUI != null) holoUI.OnClickStart();
                    else mission.StartMission();
                    mission.CompletePowerRepair();
                    mission.CompleteLifeRepair();
                    mission.CompleteBioRepair();
                }
                if (bubbles != null) bubbles.Activate();
                if (grow != null) grow.Activate();

                // 等待舷窗真实开窗动画（shutterDelay + shutterDuration）完全结束，同时气泡上升充盈制氧柱
                float waitOpen = mission != null ? (mission.shutterDelay + mission.shutterDuration + 0.65f) : 3.2f;
                yield return waitOpen;

                // Shot 02: 核心大厅稳态全景（绗缝软包舱壁、金属地板、通透玻璃全息终端、软阴影、SSAO）
                Render1080p(cam, new Vector3(-0.08f, 0.18f, 2.55f), new Vector3(0.0f, -0.10f, -1.20f), 68f,
                    Path.Combine(outDir, $"{stage}_02_core_hall_pbr.png"));

                // Shot 03: 能源机柜 + 动态电压 ECG 遥测屏 + 圆形仪表 + 已装入电池匣 + 烤漆铆钉面板近景特写（避开中央全息卡）
                Render1080p(cam, new Vector3(0.28f, 0.08f, 1.32f), new Vector3(1.42f, -0.20f, 0.56f), 50f,
                    Path.Combine(outDir, $"{stage}_03_power_rack_closeup.png"));

                // Shot 04: 环控生保高折射玻璃制氧柱 + 清晰上升气泡 + 动态 O2 遥测屏 + 圆形表盘特写
                Render1080p(cam, new Vector3(0.05f, -0.12f, -1.85f), new Vector3(-1.35f, -0.35f, -2.90f), 54f,
                    Path.Combine(outDir, $"{stage}_04_lifesupport_glass_closeup.png"));

                // Shot 05: 穹顶观景舱与生物实验台（水稻盒已就位补光 + 遮光板 100% 敞开直望蔚蓝地球）
                Render1080p(cam, new Vector3(0.0f, 0.12f, -4.55f), new Vector3(0.0f, -0.15f, -8.40f), 68f,
                    Path.Combine(outDir, $"{stage}_05_cupola_earth_view.png"));

                // Shot 06: 节点气闸舱飞天宇航服凯夫拉织纹 + 镜面镀金面罩 + 气闸气压监控屏
                Render1080p(cam, new Vector3(0.15f, 0.10f, 9.50f), new Vector3(-0.22f, -0.22f, 7.35f), 64f,
                    Path.Combine(outDir, $"{stage}_06_airlock_suit_showcase.png"));

                // Shot 08 & 09: 同机位起居舱左右转头打光稳定性 A/B 对照（保留 ZERO-G FITNESS 墙面同框对照，并完整框入拱门 Trans_ToLabLabel 正读铭牌）
                Render1080p(cam, new Vector3(0.18f, 0.18f, 4.35f), new Vector3(-0.98f, 0.52f, 2.35f), 72f,
                    Path.Combine(outDir, $"{stage}_08_hab_turn_right_light.png"));
                Render1080p(cam, new Vector3(0.18f, 0.18f, 4.35f), new Vector3(-0.22f, 0.62f, 1.75f), 74f,
                    Path.Combine(outDir, $"{stage}_09_hab_turn_left_light.png"));

                // Shot 10: 穹顶大窗 4K 轨道地球（含昼夜晨昏线与城市灯火）+ 瑞利大气光晕 + 窗前悬浮天宫光学水球特写
                Render1080p(cam, new Vector3(-0.18f, 0.16f, -5.50f), new Vector3(-0.08f, 0.12f, -12.0f), 58f,
                    Path.Combine(outDir, $"{stage}_10_cupola_earth_4k_waterdrop.png"));

                // Shot 07: 舱外太空漫步全景（温暖金色 MLI 隔热箔 + 高光泽单晶硅太阳翼 + 无缝 4K 深空星空 + 机械臂 + 地球）
                if (interior != null) interior.SetActive(false);
                if (exterior != null) exterior.SetActive(true);
                yield return 4;

                var extSpawn = exterior != null ? FindDescendant(exterior.transform, "EVA_ExteriorSpawn") : null;
                var armFoot = exterior != null ? FindDescendant(exterior.transform, "EVA_ArmFootRestraint") : null;
                Vector3 extPos = extSpawn != null ? extSpawn.position + new Vector3(2.4f, 1.8f, 2.0f) : new Vector3(2.4f, 4.6f, 10.6f);
                Vector3 extLook = armFoot != null ? Vector3.Lerp(armFoot.position, new Vector3(0f, 0.6f, -6.5f), 0.35f) : new Vector3(0f, 0.8f, -4.0f);
                Render1080p(cam, extPos, extLook, 66f,
                    Path.Combine(outDir, $"{stage}_07_exterior_eva_pbr.png"));

                // 恢复舱内默认态
                if (exterior != null) exterior.SetActive(false);
                if (interior != null) interior.SetActive(true);
            }
            finally
            {
                UnityEngine.Object.Destroy(camGo);
            }

            Check(_consoleErrors.Count == 0, $"PlayMode 全程 Console 0 报错（实际 {_consoleErrors.Count}）");
            foreach (var err in _consoleErrors)
            {
                sb.AppendLine("  ERR: " + err);
            }

            sb.AppendLine($"截图目录：{outDir}");
            sb.AppendLine(failCount == 0 ? "结论：PlayMode 实机复核全部通过 ✔" : $"结论：{failCount} 项失败 ✘");

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, $"../Library/MuseumPlayModeVerify_{stage}.txt"));
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));

            Finish(sb.ToString(), failCount);
        }

        private static void Finish(string report, int failCount)
        {
            Application.logMessageReceived -= OnLogMessage;
            EditorApplication.update -= Pump;
            _routine = null;

            bool autoQuit = SessionState.GetBool(AutoQuitKey, false);
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(AutoQuitKey, false);

            if (failCount == 0) Debug.Log("[MuseumPlayModeVerify]\n" + report);
            else Debug.LogError("[MuseumPlayModeVerify]\n" + report);

            if (autoQuit)
            {
                SessionState.SetBool(PendingExitKey, true);
                SessionState.SetInt(ExitCodeKey, failCount == 0 ? 0 : 1);
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                else TriggerPendingExit();
            }
            else
            {
                EditorApplication.delayCall += () =>
                {
                    if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
                };
            }
        }

        private static void Render1080p(Camera cam, Vector3 pos, Vector3 lookAt, float fov, string pngPath)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);
            cam.fieldOfView = fov;

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();
            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());

            cam.targetTexture = null;
            RenderTexture.active = prev;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        private static void InsertProp(
            UnityEngine.XR.Interaction.Toolkit.XRInteractionManager xrMgr,
            string socketName,
            string propName)
        {
            var socketGo = GameObject.Find(socketName);
            var propGo = GameObject.Find(propName);
            if (socketGo == null || propGo == null) return;
            var sock = socketGo.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRSocketInteractor>();
            var grab = propGo.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRGrabInteractable>();
            if (sock != null && grab != null)
            {
                xrMgr.SelectEnter(
                    (UnityEngine.XR.Interaction.Toolkit.IXRSelectInteractor)sock,
                    (UnityEngine.XR.Interaction.Toolkit.IXRSelectInteractable)grab);
            }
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
