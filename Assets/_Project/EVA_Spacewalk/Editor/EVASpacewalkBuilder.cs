using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceStationVR.MemberD;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace SpaceStationVR.EVA.EditorTools
{
    /// <summary>
    /// 《星穹巡检官》EVA 舱外航天服与太空漫步一键构建器：
    ///   ① 映射 EVA_FirstPersonRig 15 个材质、生成双面镀金滤光/腕镜/晕影材质、动态中文字体与 8 个 WAV 音效；
    ///   ② 搭建独立验证场景 Assets/_Project/EVA_Spacewalk/TestScene_EVA.unity；
    ///   ③ 以单一根节点 EVA_SystemRoot 无冲突接入主场景 Assets/_Project/Scenes/MainStation.unity。
    /// 绝不修改 B/C/D 成员目录与 Art_Blender 原始资产。
    /// </summary>
    public static class EVASpacewalkBuilder
    {
        public const string EvaRootDir = "Assets/_Project/EVA_Spacewalk";
        public const string TestScenePath = EvaRootDir + "/TestScene_EVA.unity";
        public const string MainScenePath = "Assets/_Project/Scenes/MainStation.unity";
        private const string FirstPersonFbxPath = EvaRootDir + "/Models/EVA_FirstPersonRig.fbx";
        private const string InteriorFbxPath = "Assets/_Project/Art_Blender/Models/SpaceStation_Interior.fbx";
        private const string ExteriorFbxPath = "Assets/_Project/Art_Blender/Models/SpaceStation_Exterior.fbx";
        private const string RigPrefabPath = "Assets/_Project/Interaction/Prefabs/VR_Player_Rig.prefab";
        private const string SkyboxMatPath = "Assets/_Project/Art_Blender/Materials/Mat_SpaceSkybox.mat";
        private const string VolumeProfilePath = "Assets/_Project/Art_Blender/Materials/MainStation_VolumeProfile.asset";
        private const string SimHeiTtfPath = "Assets/_Project/UI_GameFlow/Font/simhei.ttf";
        private const string EvaFontAssetPath = EvaRootDir + "/Fonts/EVA_SimHei_Dynamic_SDF.asset";
        private const string EvaPrefabPath = EvaRootDir + "/Prefabs/EVA_SystemRoot.prefab";

        private const string EarthMatPath = "Assets/_Project/Integration/Materials/Mat_Earth_Integrated.mat";
        private const string EarthAtmoMatPath = "Assets/_Project/Integration/Materials/Mat_Earth_Atmosphere_Subtle.mat";
        private const string MirrorMatPath = EvaRootDir + "/Materials/Mat_EVA_Mirror.mat";
        private const string GoldVisorFPMatPath = EvaRootDir + "/Materials/Mat_EVA_GoldVisor_FP.mat";
        private const string OverlayFadeMatPath = EvaRootDir + "/Materials/Mat_EVA_OverlayFade.mat";
        private const string TetherMatPath = EvaRootDir + "/Materials/Mat_EVA_Tether.mat";

        private const string EvaUiPrebakeChars =
            "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz" +
            " .,:;!?()[]{}+-*/=%°·/|<>_#" +
            "氧气服内压心率外温气闸真空常压变气压警告距安全绳请注意" +
            "舱外巡检清单待检完成天和机械臂状态太阳翼供电根部穹顶隔热盖板" +
            "喷气开关巡游中待命镀金滤光镜收绳返航一键返舱" +
            "请先佩戴飞天舱外服头盔完成舱内维修或点蓝色快捷出舱" +
            "节点气闸已解锁权限泄压中正在抽空室空气就绪点击爬梯" +
            "正在通过进入太空漫步抓金色扶手移动封闭复压至回到常室" +
            "主场景测试星穹巡官";

        [MenuItem("Tools/星穹巡检官/EVA出舱/① 准备 EVA 材质、动态字库与音效资产", false, 10)]
        public static void PrepareEVAAssetsMenu() => PrepareEVAAssets();

        [MenuItem("Tools/星穹巡检官/EVA出舱/② 一键搭建独立测试场景 TestScene_EVA", false, 20)]
        public static void BuildTestSceneEVAMenu()
        {
            PrepareEVAAssets();
            BuildTestSceneEVA();
        }

        [MenuItem("Tools/星穹巡检官/EVA出舱/③ 将 EVA 系统接入主场景 MainStation", false, 30)]
        public static void IntegrateEVAIntoMainStationMenu()
        {
            PrepareEVAAssets();
            IntegrateEVAIntoMainStation();
        }

        public static void BatchBuildAll()
        {
            try
            {
                PrepareEVAAssets();
                BuildTestSceneEVA();
                IntegrateEVAIntoMainStation();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[EVASpacewalkBuilder] 批处理构建失败：\n" + ex);
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------
        // ① 材质映射、动态中文字体与 8 个 WAV 音效资产
        // ------------------------------------------------------------------

        public static void PrepareEVAAssets()
        {
            Directory.CreateDirectory(EvaRootDir + "/Materials");
            Directory.CreateDirectory(EvaRootDir + "/Fonts");
            Directory.CreateDirectory(EvaRootDir + "/Audio");
            Directory.CreateDirectory(EvaRootDir + "/Prefabs");

            EnsureEVAMaterials();
            RemapFirstPersonRigMaterials();
            EnsureEVADynamicFont();
            GenerateEVAAudioAssets();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[EVASpacewalkBuilder] ① EVA 材质映射、动态字库与 8 个 WAV 音效准备完成。");
        }

        private static void EnsureEVAMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader overlaySh = Shader.Find("StarInspector/EVAOverlayVignette");
            if (urpLit == null) throw new InvalidOperationException("找不到 Universal Render Pipeline/Lit 着色器。");

            // 不锈钢腕镜材质
            var mirrorMat = LoadOrCreateMaterial(MirrorMatPath, urpLit);
            mirrorMat.SetColor("_BaseColor", new Color(0.86f, 0.90f, 0.95f, 1f));
            mirrorMat.SetFloat("_Metallic", 0.96f);
            mirrorMat.SetFloat("_Smoothness", 0.96f);
            EditorUtility.SetDirty(mirrorMat);

            // 第一人称双面半透明镀金防眩滤光材质（_Cull=0 防止头盔内侧看向外部时被背面剔除）
            var goldMat = LoadOrCreateMaterial(GoldVisorFPMatPath, urpLit);
            goldMat.SetFloat("_Surface", 1f);
            goldMat.SetFloat("_Blend", 0f);
            goldMat.SetFloat("_Cull", 0f);
            goldMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            goldMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            goldMat.SetFloat("_ZWrite", 0f);
            goldMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            goldMat.SetOverrideTag("RenderType", "Transparent");
            goldMat.renderQueue = 3000;
            goldMat.SetColor("_BaseColor", new Color(0.95f, 0.72f, 0.16f, 0.28f));
            goldMat.SetFloat("_Metallic", 0.45f);
            goldMat.SetFloat("_Smoothness", 0.88f);
            EditorUtility.SetDirty(goldMat);

            // VR 黑屏与防晕动边缘晕影材质
            var overlayMat = LoadOrCreateMaterial(OverlayFadeMatPath, overlaySh != null ? overlaySh : urpUnlit);
            overlayMat.SetColor("_FadeColor", Color.black);
            overlayMat.SetFloat("_FadeAlpha", 0f);
            overlayMat.SetFloat("_VignetteStrength", 0f);
            overlayMat.SetFloat("_VignetteRadius", 0.44f);
            EditorUtility.SetDirty(overlayMat);

            // 安全系绳高亮金属编织材质
            var tetherMat = LoadOrCreateMaterial(TetherMatPath, urpUnlit != null ? urpUnlit : urpLit);
            tetherMat.SetColor("_BaseColor", new Color(0.96f, 0.76f, 0.22f, 1f));
            tetherMat.color = new Color(0.96f, 0.76f, 0.22f, 1f);
            EditorUtility.SetDirty(tetherMat);
        }

        private static void RemapFirstPersonRigMaterials()
        {
            var importer = AssetImporter.GetAtPath(FirstPersonFbxPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("找不到第一人称模型：" + FirstPersonFbxPath);
            }

            string[] sharedArtMats =
            {
                "Mat_ChinaRed", "Mat_Dark_Metal", "Mat_EVA_BtnAmber", "Mat_EVA_BtnBlue",
                "Mat_EVA_JointGray", "Mat_EVA_SuitWhite", "Mat_Glow_Cyan", "Mat_Glow_Green",
                "Mat_Hazard_Amber", "Mat_Screen_Bio", "Mat_Screen_Life", "Mat_Tianhe_Blue", "Mat_Titanium"
            };

            bool changed = false;
            foreach (var matName in sharedArtMats)
            {
                string matPath = $"Assets/_Project/Art_Blender/Materials/{matName}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat != null)
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), mat);
                    changed = true;
                }
            }

            var mirrorMat = AssetDatabase.LoadAssetAtPath<Material>(MirrorMatPath);
            if (mirrorMat != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_EVA_Mirror"), mirrorMat);
                changed = true;
            }

            var goldFpMat = AssetDatabase.LoadAssetAtPath<Material>(GoldVisorFPMatPath);
            if (goldFpMat != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_EVA_GoldVisor"), goldFpMat);
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        private static TMP_FontAsset EnsureEVADynamicFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(EvaFontAssetPath);
            if (existing != null)
            {
                existing.TryAddCharacters(EvaUiPrebakeChars, out _);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            var ttf = AssetDatabase.LoadAssetAtPath<Font>(SimHeiTtfPath);
            if (ttf == null)
            {
                throw new InvalidOperationException("找不到中文字体文件：" + SimHeiTtfPath);
            }

            var fontAsset = TMP_FontAsset.CreateFontAsset(
                ttf, 44, 4, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
            fontAsset.name = "EVA_SimHei_Dynamic_SDF";

            AssetDatabase.CreateAsset(fontAsset, EvaFontAssetPath);
            if (fontAsset.atlasTexture != null)
            {
                fontAsset.atlasTexture.name = "EVA_SimHei_Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }
            if (fontAsset.material != null)
            {
                fontAsset.material.name = "EVA_SimHei_Mat";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            fontAsset.TryAddCharacters(EvaUiPrebakeChars, out string missing);
            if (!string.IsNullOrEmpty(missing))
            {
                Debug.LogWarning("[EVASpacewalkBuilder] 字体预烘焙缺少字符：" + missing);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return fontAsset;
        }

        private static void GenerateEVAAudioAssets()
        {
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_SuitLatch.wav", SynthClick(0.18f, 430f, 185f));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_HelmetLock.wav", SynthClick(0.24f, 690f, 230f));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_VisorClick.wav", SynthClick(0.10f, 920f, 520f));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_Depressurize.wav", SynthAirflow(3.2f, fadeOut: true));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_Repressurize.wav", SynthAirflow(2.8f, fadeOut: false));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_HelmetBreathLoop.wav", SynthBreathLoop(4.0f));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_BoneConductionTap.wav", SynthBoneThump(0.20f));
            WriteWavIfMissing(EvaRootDir + "/Audio/EVA_JetpackPuff.wav", SynthAirflow(0.26f, fadeOut: true));
            AssetDatabase.Refresh();
        }

        // ------------------------------------------------------------------
        // ② 独立测试场景 TestScene_EVA.unity
        // ------------------------------------------------------------------

        public static void BuildTestSceneEVA()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 深空 Skybox 与基础环境光
            var skybox = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMatPath);
            if (skybox != null) RenderSettings.skybox = skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.20f, 0.30f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.10f, 0.14f, 0.22f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.08f, 0.14f, 1f);

            // 太阳平行光（与主场景一致）
            var sunGo = new GameObject("Sun_DirectionalLight");
            sunGo.transform.position = new Vector3(0f, 10f, 0f);
            sunGo.transform.rotation = new Quaternion(0.06508466f, 0.93111f, -0.20642215f, 0.29357788f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.98f, 0.94f, 1f);
            sun.intensity = 2.0f;
            sun.shadows = LightShadows.Soft;
            sunGo.AddComponent<UniversalAdditionalLightData>();
            RenderSettings.sun = sun;

            // Global Volume
            var volProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (volProfile != null)
            {
                var volGo = new GameObject("Global Volume");
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = volProfile;
            }

            // 节点舱照明
            var lightsRoot = new GameObject("Cabin_Lights");
            CreatePointLight(lightsRoot.transform, "Light_NodeHub", new Vector3(0f, 0.6f, 8.6f), 1.6f, 10f);
            CreatePointLight(lightsRoot.transform, "Light_CoreLabHall", new Vector3(0f, 0.6f, -1.5f), 1.6f, 12f);

            // 实例化内外舱 FBX（均保留原始导出姿态，Exterior 初始禁用）
            var interiorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InteriorFbxPath);
            var exteriorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExteriorFbxPath);
            if (interiorPrefab == null || exteriorPrefab == null)
            {
                throw new InvalidOperationException("找不到内外舱 FBX 模型。");
            }

            var interior = (GameObject)PrefabUtility.InstantiatePrefab(interiorPrefab);
            interior.name = "SpaceStation_Interior";
            interior.SetActive(true);

            var exterior = (GameObject)PrefabUtility.InstantiatePrefab(exteriorPrefab);
            exterior.name = "SpaceStation_Exterior";
            exterior.SetActive(false);

            // XRInteractionManager + EventSystem
            var xrMgr = new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            var xrUi = esGo.AddComponent<XRUIInputModule>();
            xrUi.enableXRInput = true;
            xrUi.enableMouseInput = true;
            xrUi.enableTouchInput = true;

            // VR_Player_Rig 出生在节点气闸舱（面向宇航服整备架与气闸控制台）
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null) throw new InvalidOperationException("找不到 VR_Player_Rig.prefab。");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.name = "VR_Player_Rig";
            rig.transform.position = new Vector3(0f, -1.55f, 8.85f);
            rig.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            ConfigureRigBasics(rig, xrMgr, out var tpProvider);

            // 地板瞬移
            var floorTf = FindDescendant(interior.transform, "Cabin_Floor");
            if (floorTf != null)
            {
                if (floorTf.GetComponent<Collider>() == null)
                {
                    var mf = floorTf.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        var mc = floorTf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                    }
                }
                var tpArea = GetOrAdd<TeleportationArea>(floorTf.gameObject);
                tpArea.interactionLayers = 1 << 31;
                tpArea.teleportationProvider = tpProvider;
            }

            // 内部地球也套用深海蓝着色器 + 自转
            ApplyBlueEarthToRoot(interior.transform);

            // 接入 EVA_SystemRoot
            WireEVAIntoActiveScene(isTestScene: true);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, TestScenePath))
            {
                throw new InvalidOperationException("保存 TestScene_EVA.unity 失败。");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[EVASpacewalkBuilder] ② 独立测试场景已生成：" + TestScenePath);
        }

        // ------------------------------------------------------------------
        // ③ 将 EVA 系统无冲突接入主场景 MainStation.unity
        // ------------------------------------------------------------------

        public static void IntegrateEVAIntoMainStation()
        {
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("无法打开主场景：" + MainScenePath);
            }

            WireEVAIntoActiveScene(isTestScene: false);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("保存主场景失败：" + MainScenePath);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[EVASpacewalkBuilder] ③ EVA 系统已无冲突接入主场景：" + MainScenePath);
        }

        // ------------------------------------------------------------------
        // 核心场景接线逻辑（TestScene_EVA 与 MainStation 共用，100% 幂等）
        // ------------------------------------------------------------------

        private static void WireEVAIntoActiveScene(bool isTestScene)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var interior = FindSceneRoot(scene, "SpaceStation_Interior");
            var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");
            var rig = FindSceneRoot(scene, "VR_Player_Rig");
            var xrMgr = UnityEngine.Object.FindObjectOfType<XRInteractionManager>(true);

            if (interior == null || exterior == null || rig == null || xrMgr == null)
            {
                throw new InvalidOperationException(
                    $"场景缺少必需节点（Interior={interior != null}, Exterior={exterior != null}, Rig={rig != null}, XRManager={xrMgr != null}）。");
            }

            // 临时激活 Exterior 以便精确读取包围盒与材质替换，结束前恢复默认隐藏
            bool exteriorWasActive = exterior.activeSelf;
            exterior.SetActive(true);
            try
            {
                ApplyBlueEarthToRoot(exterior.transform);

                // 清理旧 EVA_SystemRoot 及旧第一人称挂载件，保证完全幂等
                DestroyAllSceneRootsNamed(scene, "EVA_SystemRoot");
                CleanupOldFirstPersonMounts(rig.transform);

                var evaRoot = new GameObject("EVA_SystemRoot");
                var suitCtl = evaRoot.AddComponent<EVASuitController>();
                var airlockSeq = evaRoot.AddComponent<EVAAirlockSequence>();
                var spaceLoco = evaRoot.AddComponent<EVASpaceLocomotion>();
                var tether = evaRoot.AddComponent<EVASafetyTether>();
                var armRide = evaRoot.AddComponent<EVARoboticArmRide>();
                var inspectCtl = evaRoot.AddComponent<EVAInspectController>();
                var audioAtmo = evaRoot.AddComponent<EVAAudioAtmosphere>();
                var fader = evaRoot.AddComponent<EVAScreenFader>();
                var hud = evaRoot.AddComponent<EVAWristAndHelmetHUD>();
                var desktopPreview = evaRoot.AddComponent<EVADesktopPreviewController>();

                // 1. 音效与屏幕黑屏/晕影器
                BindAudioClips(audioAtmo);
                var mainCam = rig.GetComponentInChildren<Camera>(true);
                var overlayMat = AssetDatabase.LoadAssetAtPath<Material>(OverlayFadeMatPath);
                fader.Bind(mainCam, overlayMat);

                var leftCtrlGo = FindDescendant(rig.transform, "Left Controller");
                var rightCtrlGo = FindDescendant(rig.transform, "Right Controller");
                var leftCtrl = leftCtrlGo != null ? leftCtrlGo.GetComponent<ActionBasedController>() : null;
                var rightCtrl = rightCtrlGo != null ? rightCtrlGo.GetComponent<ActionBasedController>() : null;

                // 2. 第一人称宇航服穿戴件挂载（手套、头盔面窗、金色滤光镜、胸前电控台、头盔与腕部 HUD）
                var font = EnsureEVADynamicFont();
                MountFirstPersonRig(
                    evaRoot.transform,
                    mainCam,
                    leftCtrlGo,
                    rightCtrlGo,
                    xrMgr,
                    font,
                    out var fpGloveL,
                    out var fpGloveR,
                    out var fpVisorFrame,
                    out var fpGoldPivot,
                    out var fpGoldVisor,
                    out var fpChestDcm,
                    out var chestJetpackSwitch,
                    out var fpTetherAttach,
                    out var jetpackVfx,
                    out var helmetHudCanvas,
                    out var helmetLeftText,
                    out var helmetRightText,
                    out var helmetAlertText,
                    out var wristHudCanvas,
                    out var wristChecklistText,
                    out var btnVisor,
                    out var btnJetpack,
                    out var btnArm,
                    out var btnReel,
                    out var btnReturn);

                // 3. 节点舱内整备区交互件（EVA_AirlockBay）
                var suitDisplayTf = RequireDescendant(interior.transform, "EVA_Suit_Display");
                var suitTriggerTf = FindDescendant(interior.transform, "EVA_Suit_Equip_Trigger");
                if (suitTriggerTf == null) suitTriggerTf = suitDisplayTf;
                var suitInteractable = EnsureSimpleInteractable(suitTriggerTf, xrMgr, minColliderSize: 0.45f, fitFrom: suitDisplayTf);

                var helmetPropTf = RequireDescendant(interior.transform, "EVA_Helmet_Prop");
                var helmetAttachTf = FindDescendant(interior.transform, "EVA_Helmet_Grab_Attach");
                if (helmetAttachTf == null) helmetAttachTf = helmetPropTf;
                var helmetGrab = EnsureHelmetGrabInteractable(helmetPropTf, helmetAttachTf, xrMgr);

                var btnDepressTf = RequireDescendant(interior.transform, "EVA_Btn_Depressurize");
                var btnRepressTf = RequireDescendant(interior.transform, "EVA_Btn_Repressurize");
                var btnQuickTf = RequireDescendant(interior.transform, "EVA_Btn_QuickEVA");
                var btnDepress = EnsureSimpleInteractable(btnDepressTf, xrMgr, minColliderSize: 0.14f);
                var btnRepress = EnsureSimpleInteractable(btnRepressTf, xrMgr, minColliderSize: 0.14f);
                var btnQuick = EnsureSimpleInteractable(btnQuickTf, xrMgr, minColliderSize: 0.14f);

                var innerHatchHinge = RequireDescendant(interior.transform, "Airlock_ZenithEVA_Hinge");
                var outerCapHinge = RequireDescendant(exterior.transform, "Ext_ZenithCap_Hinge");
                var extSpawn = RequireDescendant(exterior.transform, "EVA_ExteriorSpawn");
                var exitHatchPt = FindDescendant(interior.transform, "EVA_ExitHatch_Point");

                // 气闸控制台数字气压屏
                var consoleTf = RequireDescendant(interior.transform, "EVA_AirlockConsole");
                BuildConsolePressureCanvas(consoleTf, mainCam, font, out var consolePressureText, out var consoleHintText);

                // 节点舱返舱站位锚点（位于气闸地板 y=-1.55，面向整备架与控制台）
                var returnPointGo = new GameObject("EVA_InteriorReturnPoint");
                returnPointGo.transform.SetParent(evaRoot.transform, false);
                float returnZ = exitHatchPt != null ? exitHatchPt.position.z : 8.60f;
                returnPointGo.transform.position = new Vector3(0f, -1.55f, returnZ + 0.15f);
                returnPointGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

                var lightsRoot = FindSceneRoot(scene, "Cabin_Lights");
                var nodeHubLightTf = lightsRoot != null ? FindDescendant(lightsRoot.transform, "Light_NodeHub") : null;
                var nodeHubLight = nodeHubLightTf != null ? nodeHubLightTf.GetComponent<Light>() : null;

                // 4. 舱外扶手链（12 根金色扶手 + 爬梯 + 机械臂脚限位器 + 天顶返舱触点）
                var allHandrails = new List<EVAHandrail>();

                var ladderTf = RequireDescendant(interior.transform, "EVA_Airlock_Ladder");
                var ladderBtn = EnsureSimpleInteractable(ladderTf, xrMgr, minColliderSize: 0.30f);
                var ladderRail = EnsureHandrailComponent(ladderTf, EVAHandrailRole.AirlockLadder, exitHatchPt != null ? exitHatchPt : ladderTf, ladderBtn, "天顶气闸爬梯");
                allHandrails.Add(ladderRail);

                for (int i = 1; i <= 12; i++)
                {
                    string num = i.ToString("00");
                    var railTf = FindDescendant(exterior.transform, "EVA_Handrail_" + num);
                    if (railTf == null) continue;
                    var grabAnchor = FindDescendant(exterior.transform, "EVA_RailGrab_" + num);
                    if (grabAnchor == null) grabAnchor = railTf;
                    var railInter = EnsureSimpleInteractable(railTf, xrMgr, minColliderSize: 0.22f);
                    var railComp = EnsureHandrailComponent(railTf, EVAHandrailRole.ExteriorHandrail, grabAnchor, railInter, "舱外扶手 " + num);
                    allHandrails.Add(railComp);
                }

                var footRestraintTf = RequireDescendant(exterior.transform, "EVA_ArmFootRestraint");
                var armRideAnchorTf = RequireDescendant(exterior.transform, "EVA_ArmRide_Anchor");
                var footInter = EnsureSimpleInteractable(footRestraintTf, xrMgr, minColliderSize: 0.35f);
                var footRail = EnsureHandrailComponent(footRestraintTf, EVAHandrailRole.RoboticArmMount, armRideAnchorTf, footInter, "天和机械臂脚限位器");
                allHandrails.Add(footRail);

                var zenithRingTf = FindDescendant(exterior.transform, "Ext_DockPort_Zenith_CaptureRing");
                if (zenithRingTf == null) zenithRingTf = FindDescendant(exterior.transform, "EVA_TetherPost_Airlock");
                if (zenithRingTf != null)
                {
                    var retInter = EnsureSimpleInteractable(zenithRingTf, xrMgr, minColliderSize: 0.35f);
                    var retRail = EnsureHandrailComponent(zenithRingTf, EVAHandrailRole.AirlockReturn, extSpawn, retInter, "天顶气闸返舱口");
                    allHandrails.Add(retRail);
                }

                // 5. 安全系绳
                var tetherOriginTf = RequireDescendant(exterior.transform, "EVA_Tether_Origin");
                var tetherLr = GetOrAdd<LineRenderer>(evaRoot);
                var tetherMat = AssetDatabase.LoadAssetAtPath<Material>(TetherMatPath);
                if (tetherMat != null) tetherLr.sharedMaterial = tetherMat;
                tether.Bind(tetherOriginTf, fpTetherAttach, rig.transform, extSpawn, tetherLr);

                // 6. 机械臂外景巡游
                var armRootTf = FindDescendant(exterior.transform, "Ext_RoboticArm");
                if (armRootTf == null) armRootTf = FindDescendant(exterior.transform, "Arm_BaseFixture");
                var shoulderTf = FindDescendant(exterior.transform, "Arm_ShoulderJoint");
                var elbowTf = FindDescendant(exterior.transform, "Arm_ElbowJoint");
                var wristTf = FindDescendant(exterior.transform, "Arm_WristJoint");
                armRide.Bind(armRootTf, shoulderTf, elbowTf, wristTf, footRestraintTf, armRideAnchorTf, fader);

                // 7. 舱外 3 处极简巡检打卡点
                var solarPortTf = FindDescendant(exterior.transform, "Solar_Gimbal_Port");
                if (solarPortTf == null) solarPortTf = FindDescendant(exterior.transform, "EVA_Handrail_09");
                var thermalTf = RequireDescendant(exterior.transform, "EVA_ExtInspect_Thermal");
                var thermalInter = EnsureSimpleInteractable(thermalTf, xrMgr, minColliderSize: 0.28f);
                var solarInter = solarPortTf != null ? EnsureSimpleInteractable(solarPortTf, xrMgr, minColliderSize: 0.40f) : null;

                var checkpoints = new[]
                {
                    new EVAInspectController.Checkpoint
                    {
                        id = "arm",
                        title = "检查天和机械臂状态",
                        targetTransform = footRestraintTf,
                        interactable = footInter,
                        proximityRadius = 2.0f,
                        flipHatchOnComplete = false
                    },
                    new EVAInspectController.Checkpoint
                    {
                        id = "solar",
                        title = "核查太阳翼供电根部",
                        targetTransform = solarPortTf,
                        interactable = solarInter,
                        proximityRadius = 2.4f,
                        flipHatchOnComplete = false
                    },
                    new EVAInspectController.Checkpoint
                    {
                        id = "thermal",
                        title = "检查穹顶隔热盖板",
                        targetTransform = thermalTf,
                        interactable = thermalInter,
                        proximityRadius = 1.6f,
                        flipHatchOnComplete = true,
                        hatchOpenEulerOffset = new Vector3(-75f, 0f, 0f)
                    }
                };
                inspectCtl.Bind(checkpoints, mainCam != null ? mainCam.transform : rig.transform, audioAtmo);

                // 8. 绑定主控脚本之间的交叉引用
                suitCtl.BindSceneRefs(
                    suitDisplayTf.gameObject,
                    suitInteractable,
                    helmetPropTf.gameObject,
                    helmetGrab,
                    fpGloveL,
                    fpGloveR,
                    fpVisorFrame,
                    fpGoldPivot,
                    fpGoldVisor,
                    fpChestDcm,
                    chestJetpackSwitch,
                    fpTetherAttach,
                    mainCam != null ? mainCam.transform : null,
                    leftCtrl,
                    rightCtrl,
                    fader,
                    audioAtmo);

                var tpProvider = rig.GetComponentInChildren<TeleportationProvider>(true);
                var ctrlManagers = rig.GetComponentsInChildren<ActionBasedControllerManager>(true);
                spaceLoco.Bind(
                    rig.transform,
                    mainCam != null ? mainCam.transform : null,
                    tpProvider,
                    ctrlManagers,
                    audioAtmo,
                    fader,
                    armRide,
                    inspectCtl,
                    jetpackVfx);
                spaceLoco.RegisterHandrails(allHandrails);

                airlockSeq.BindSceneRefs(
                    interior,
                    exterior,
                    rig.transform,
                    btnDepress,
                    btnRepress,
                    btnQuick,
                    innerHatchHinge,
                    outerCapHinge,
                    extSpawn,
                    returnPointGo.transform,
                    nodeHubLight,
                    suitCtl,
                    spaceLoco,
                    tether,
                    armRide,
                    inspectCtl,
                    audioAtmo,
                    fader);

                hud.Bind(
                    suitCtl,
                    airlockSeq,
                    spaceLoco,
                    tether,
                    armRide,
                    inspectCtl,
                    rig.transform,
                    helmetHudCanvas,
                    helmetLeftText,
                    helmetRightText,
                    helmetAlertText,
                    wristHudCanvas,
                    wristChecklistText,
                    btnVisor,
                    btnJetpack,
                    btnArm,
                    btnReel,
                    btnReturn,
                    consolePressureText,
                    consoleHintText);

                desktopPreview.Bind(
                    rig.transform,
                    mainCam,
                    mainCam != null ? mainCam.transform.parent : null,
                    leftCtrlGo,
                    rightCtrlGo,
                    suitCtl,
                    airlockSeq,
                    spaceLoco,
                    tether,
                    armRide,
                    inspectCtl,
                    audioAtmo);

                // 将 EVA_SystemRoot 模板同步保存为可复用 Prefab（场景本身保留完整跨物体引用）
                if (isTestScene)
                {
                    PrefabUtility.SaveAsPrefabAsset(evaRoot, EvaPrefabPath);
                }

                MarkDirty(evaRoot);
                Debug.Log(
                    $"[EVASpacewalkBuilder] 场景接入完成（isTestScene={isTestScene}）：扶手/锚点={allHandrails.Count}，打卡点=3，第一人称套件与 HUD 就位。");
            }
            finally
            {
                // 保持默认舱内可见、舱外隐藏（与 MainStationVerify 严格一致）
                exterior.SetActive(false);
                interior.SetActive(true);
                MarkDirty(exterior);
                MarkDirty(interior);
                _ = exteriorWasActive;
            }
        }

        // ------------------------------------------------------------------
        // 第一人称穿戴套件挂载与头盔/腕部 HUD 构建
        // ------------------------------------------------------------------

        private static void MountFirstPersonRig(
            Transform evaRoot,
            Camera mainCam,
            Transform leftCtrl,
            Transform rightCtrl,
            XRInteractionManager xrMgr,
            TMP_FontAsset font,
            out GameObject fpGloveL,
            out GameObject fpGloveR,
            out GameObject fpVisorFrame,
            out Transform fpGoldPivot,
            out GameObject fpGoldVisor,
            out Transform fpChestDcm,
            out XRBaseInteractable chestJetpackSwitch,
            out Transform fpTetherAttach,
            out ParticleSystem jetpackVfx,
            out GameObject helmetHudCanvas,
            out TMP_Text helmetLeftText,
            out TMP_Text helmetRightText,
            out TMP_Text helmetAlertText,
            out GameObject wristHudCanvas,
            out TMP_Text wristChecklistText,
            out Button btnVisor,
            out Button btnJetpack,
            out Button btnArm,
            out Button btnReel,
            out Button btnReturn)
        {
            var fpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FirstPersonFbxPath);
            if (fpPrefab == null) throw new InvalidOperationException("找不到 EVA_FirstPersonRig.fbx。");

            // 解包一份临时副本，按相机与左右手拆解到正确挂载父级
            var tempInstance = UnityEngine.Object.Instantiate(fpPrefab);
            tempInstance.name = "EVA_FP_Temp";
            try
            {
                // 记录各部件世界边界以便调试复核
                var gloveLTf = RequireDescendant(tempInstance.transform, "EVA_Glove_L");
                var gloveRTf = RequireDescendant(tempInstance.transform, "EVA_Glove_R");
                var visorTf = RequireDescendant(tempInstance.transform, "EVA_VisorFrame_FP");
                var goldPivotTf = RequireDescendant(tempInstance.transform, "EVA_GoldVisor_Pivot");
                var goldVisorTf = RequireDescendant(tempInstance.transform, "EVA_GoldVisor_FP");
                var chestTf = RequireDescendant(tempInstance.transform, "EVA_ChestDCM_FP");
                var wristAnchorTf = FindDescendant(gloveLTf, "EVA_WristUI_Anchor");
                if (wristAnchorTf == null) wristAnchorTf = FindDescendant(tempInstance.transform, "EVA_WristUI_Anchor");
                var jetpackSwitchTf = FindDescendant(chestTf, "EVA_JetpackSwitch_Mount");
                if (jetpackSwitchTf == null) jetpackSwitchTf = FindDescendant(tempInstance.transform, "EVA_JetpackSwitch_Mount");
                var tetherAttachTf = FindDescendant(chestTf, "Tether_PlayerAttach");
                if (tetherAttachTf == null) tetherAttachTf = FindDescendant(tempInstance.transform, "Tether_PlayerAttach");

                Debug.Log(
                    $"[EVASpacewalkBuilder] FP Rig 导入校验: GloveL={gloveLTf.position}, Visor={visorTf.position}, " +
                    $"GoldPivot={goldPivotTf.position}, Chest={chestTf.position}");

                // A. 头盔面窗内框 + 镀金滤光镜挂到主相机下（沿 +Z 朝前，中心 >85% 视野通透）
                var camParent = mainCam != null ? mainCam.transform : evaRoot;
                var helmetMount = new GameObject("EVA_FP_HelmetMount");
                helmetMount.transform.SetParent(camParent, false);
                helmetMount.transform.localPosition = Vector3.zero;
                helmetMount.transform.localRotation = Quaternion.identity;

                visorTf.SetParent(helmetMount.transform, true);
                goldPivotTf.SetParent(helmetMount.transform, true);
                if (!goldVisorTf.IsChildOf(goldPivotTf))
                {
                    goldVisorTf.SetParent(goldPivotTf, true);
                }

                // 将 Blender Y-forward(+Y)/Z-up 映射到 Unity Camera +Z-forward/+Y-up
                // FBX 根节点已将 Blender +Y 旋至 Unity -Z，因此绕 Y 转 180° 让面窗与滤光镜位于相机正前方 +Z，
                // 并向前微调 0.06m 让面窗内框清晰贴合外缘同时保持中央 >85% 通透视野
                helmetMount.transform.localPosition = new Vector3(0f, 0f, 0.06f);
                helmetMount.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                // 确保金面罩双面材质生效
                var goldFpMat = AssetDatabase.LoadAssetAtPath<Material>(GoldVisorFPMatPath);
                if (goldFpMat != null)
                {
                    foreach (var r in goldVisorTf.GetComponentsInChildren<Renderer>(true))
                    {
                        r.sharedMaterial = goldFpMat;
                    }
                }

                // 头盔内角微光 HUD（挂在主相机正前方 0.24m，左右上角与底部窄提示条，绝不挡中央视野）
                BuildHelmetCornerHUD(
                    camParent,
                    mainCam,
                    font,
                    out helmetHudCanvas,
                    out helmetLeftText,
                    out helmetRightText,
                    out helmetAlertText);

                fpVisorFrame = visorTf.gameObject;
                fpGoldPivot = goldPivotTf;
                fpGoldVisor = goldVisorTf.gameObject;
                fpVisorFrame.SetActive(false);
                fpGoldVisor.SetActive(false);
                helmetHudCanvas.SetActive(false);

                // B. 左右增压手套挂到 Left/Right Controller 下
                var leftMount = new GameObject("EVA_FP_GloveMount_L");
                leftMount.transform.SetParent(leftCtrl != null ? leftCtrl : evaRoot, false);
                leftMount.transform.localPosition = Vector3.zero;
                leftMount.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                gloveLTf.SetParent(leftMount.transform, true);
                gloveLTf.localPosition = Vector3.zero;

                var rightMount = new GameObject("EVA_FP_GloveMount_R");
                rightMount.transform.SetParent(rightCtrl != null ? rightCtrl : evaRoot, false);
                rightMount.transform.localPosition = Vector3.zero;
                rightMount.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                gloveRTf.SetParent(rightMount.transform, true);
                gloveRTf.localPosition = Vector3.zero;

                // 左手腕部清单与 5 枚交互按钮 Canvas
                var wristAnchorParent = wristAnchorTf != null && wristAnchorTf.IsChildOf(gloveLTf)
                    ? wristAnchorTf
                    : gloveLTf;
                BuildWristChecklistHUD(
                    wristAnchorParent,
                    mainCam,
                    font,
                    out wristHudCanvas,
                    out wristChecklistText,
                    out btnVisor,
                    out btnJetpack,
                    out btnArm,
                    out btnReel,
                    out btnReturn);

                fpGloveL = leftMount;
                fpGloveR = rightMount;
                fpGloveL.SetActive(false);
                fpGloveR.SetActive(false);
                wristHudCanvas.SetActive(false);

                // C. 胸前电控台 EVA_ChestDCM_FP（运行时随头部水平 yaw 跟随，位于胸前）
                var chestMount = new GameObject("EVA_FP_ChestDCM_Root");
                chestMount.transform.SetParent(evaRoot, false);
                chestMount.transform.localPosition = Vector3.zero;
                chestMount.transform.localRotation = Quaternion.identity;

                chestTf.SetParent(chestMount.transform, false);
                chestTf.localPosition = Vector3.zero;
                chestTf.localRotation = Quaternion.Euler(-90f, 180f, 0f);

                if (jetpackSwitchTf != null && !jetpackSwitchTf.IsChildOf(chestTf))
                {
                    jetpackSwitchTf.SetParent(chestTf, true);
                }
                if (tetherAttachTf != null && !tetherAttachTf.IsChildOf(chestTf))
                {
                    tetherAttachTf.SetParent(chestTf, true);
                }

                Transform switchHost = jetpackSwitchTf != null ? jetpackSwitchTf : chestTf;
                chestJetpackSwitch = EnsureSimpleInteractable(switchHost, xrMgr, minColliderSize: 0.14f);

                if (tetherAttachTf == null)
                {
                    var ta = new GameObject("Tether_PlayerAttach");
                    ta.transform.SetParent(chestMount.transform, false);
                    ta.transform.localPosition = new Vector3(0.10f, -0.06f, 0.04f);
                    tetherAttachTf = ta.transform;
                }

                // 轻量化冷气推进微粒（默认停止）
                jetpackVfx = BuildJetpackThrusterParticles(chestMount.transform);

                fpChestDcm = chestMount.transform;
                fpTetherAttach = tetherAttachTf;
                chestMount.SetActive(false);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempInstance);
            }
        }

        private static void BuildHelmetCornerHUD(
            Transform camParent,
            Camera mainCam,
            TMP_FontAsset font,
            out GameObject canvasGo,
            out TMP_Text leftText,
            out TMP_Text rightText,
            out TMP_Text alertText)
        {
            canvasGo = new GameObject("EVA_HelmetHUD_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(camParent, false);
            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(960f, 540f);
            rt.localPosition = new Vector3(0f, 0f, 0.28f);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one * 0.00032f;

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = mainCam;
            canvas.sortingOrder = 20;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.dynamicPixelsPerUnit = 20f;

            // 左上角生命维持参数（远离视野中心，保持中央 >85% 完全清晰，深色底衬保证强光下可读）
            var leftBg = CreateHudPanel(canvasGo.transform, "HUD_LeftBox", new Vector2(-340f, 195f), new Vector2(246f, 118f), new Color(0.01f, 0.07f, 0.14f, 0.86f));
            leftText = CreateTmpLabel(leftBg.transform, "Text_LeftStats", "氧气 100%\n服内压 40.0 kPa\n心率 78 bpm",
                font, 22, new Vector2(0f, 0f), new Vector2(226f, 102f), TextAlignmentOptions.Left, new Color(0.75f, 0.98f, 1f, 1f));

            // 右上角环境与安全绳参数
            var rightBg = CreateHudPanel(canvasGo.transform, "HUD_RightBox", new Vector2(322f, 195f), new Vector2(288f, 118f), new Color(0.01f, 0.07f, 0.14f, 0.86f));
            rightText = CreateTmpLabel(rightBg.transform, "Text_RightStats", "外温 -120°C / +110°C\n气闸 101.3 kPa\n镀金滤光: 关",
                font, 22, new Vector2(0f, 0f), new Vector2(268f, 102f), TextAlignmentOptions.Right, new Color(0.75f, 0.98f, 1f, 1f));

            // 底部极细提示/告警条
            var botBg = CreateHudPanel(canvasGo.transform, "HUD_AlertBar", new Vector2(0f, -225f), new Vector2(680f, 48f), new Color(0.01f, 0.07f, 0.14f, 0.86f));
            alertText = CreateTmpLabel(botBg.transform, "Text_Alert", "舱外生命维持系统正常",
                font, 22, new Vector2(0f, 0f), new Vector2(650f, 42f), TextAlignmentOptions.Center, new Color(0.72f, 0.97f, 1f, 1f));
        }

        private static void BuildWristChecklistHUD(
            Transform parent,
            Camera mainCam,
            TMP_FontAsset font,
            out GameObject canvasGo,
            out TMP_Text checklistText,
            out Button btnVisor,
            out Button btnJetpack,
            out Button btnArm,
            out Button btnReel,
            out Button btnReturn)
        {
            canvasGo = new GameObject("EVA_WristHUD_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(460f, 340f);
            // 悬停在左手腕正上方，完全避开手套/前臂模型不遮挡下方按钮
            rt.localPosition = new Vector3(0.0f, 0.14f, -0.02f);
            rt.localRotation = Quaternion.Euler(28f, 180f, 0f);
            rt.localScale = Vector3.one * 0.00034f;

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = mainCam;
            canvas.sortingOrder = 25;

            var xrRc = canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();
            xrRc.ignoreReversedGraphics = false;
            var mouseRc = canvasGo.AddComponent<GraphicRaycaster>();
            mouseRc.ignoreReversedGraphics = false;

            var bg = CreateHudPanel(canvasGo.transform, "Wrist_BG", Vector2.zero, new Vector2(460f, 340f), new Color(0.02f, 0.11f, 0.20f, 0.82f));
            checklistText = CreateTmpLabel(
                bg.transform, "Text_WristChecklist",
                "舱外巡检清单 (0/3)\n[待检] 1.天和机械臂状态\n[待检] 2.太阳翼供电根部\n[待检] 3.穹顶隔热盖板\n喷气:关 | 机械臂:待命",
                font, 22, new Vector2(0f, 70f), new Vector2(420f, 175f), TextAlignmentOptions.Left, new Color(0.86f, 0.96f, 1f, 1f));

            btnVisor = CreateHudButton(bg.transform, "Btn_EVA_Visor", "滤光镜", font, new Vector2(-145f, -55f), new Vector2(130f, 52f), new Color(0.68f, 0.50f, 0.10f, 0.92f));
            btnJetpack = CreateHudButton(bg.transform, "Btn_EVA_Jetpack", "喷气开关", font, new Vector2(0f, -55f), new Vector2(136f, 52f), new Color(0.12f, 0.48f, 0.78f, 0.92f));
            btnArm = CreateHudButton(bg.transform, "Btn_EVA_ArmTour", "机械臂巡游", font, new Vector2(145f, -55f), new Vector2(138f, 52f), new Color(0.12f, 0.58f, 0.45f, 0.92f));
            btnReel = CreateHudButton(bg.transform, "Btn_EVA_Reel", "收绳返航", font, new Vector2(-105f, -122f), new Vector2(195f, 54f), new Color(0.75f, 0.36f, 0.12f, 0.92f));
            btnReturn = CreateHudButton(bg.transform, "Btn_EVA_Return", "一键返舱", font, new Vector2(105f, -122f), new Vector2(195f, 54f), new Color(0.14f, 0.56f, 0.30f, 0.92f));
        }

        private static void BuildConsolePressureCanvas(
            Transform consoleTf,
            Camera mainCam,
            TMP_FontAsset font,
            out TMP_Text pressureText,
            out TMP_Text hintText)
        {
            var old = consoleTf.Find("EVA_ConsoleDisplay_Canvas");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            var canvasGo = new GameObject("EVA_ConsoleDisplay_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(consoleTf, false);

            // 使用渲染器世界包围盒将数字屏精确定位在气闸控制台上方并面向节点舱中心
            Bounds wb = ComputeWorldBounds(consoleTf);
            Vector3 worldPos = new Vector3(wb.center.x, wb.max.y + 0.18f, wb.center.z);
            Vector3 toNodeCenter = new Vector3(0f, worldPos.y, 8.60f) - worldPos;
            toNodeCenter.y = 0f;
            if (toNodeCenter.sqrMagnitude < 1e-4f) toNodeCenter = Vector3.back;

            canvasGo.transform.position = worldPos;
            // Canvas 正面在本地 -Z（从 +Z 看到 -Z 方向，让文字正向朝向节点舱中心玩家）
            canvasGo.transform.rotation = Quaternion.LookRotation(-toNodeCenter.normalized, Vector3.up);

            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(520f, 200f);
            rt.localScale = Vector3.one * 0.0012f;

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = mainCam;
            canvas.sortingOrder = 12;

            var bg = CreateHudPanel(canvasGo.transform, "Console_BG", Vector2.zero, new Vector2(520f, 200f), new Color(0.02f, 0.09f, 0.18f, 0.85f));
            CreateTmpLabel(bg.transform, "Text_ConsoleTitle", "节点气闸气压监控 · EVA",
                font, 24, new Vector2(0f, 62f), new Vector2(490f, 40f), TextAlignmentOptions.Center, new Color(0.45f, 0.88f, 1f, 1f));
            pressureText = CreateTmpLabel(bg.transform, "Text_ConsolePressure", "101.3 kPa · 常压",
                font, 40, new Vector2(0f, 6f), new Vector2(490f, 58f), TextAlignmentOptions.Center, new Color(0.42f, 1f, 0.65f, 1f));
            hintText = CreateTmpLabel(bg.transform, "Text_ConsoleHint", "请穿戴飞天舱外服与头盔",
                font, 21, new Vector2(0f, -58f), new Vector2(490f, 46f), TextAlignmentOptions.Center, new Color(0.86f, 0.96f, 1f, 1f));
            MarkDirty(canvasGo);
        }

        private static ParticleSystem BuildJetpackThrusterParticles(Transform parent)
        {
            var go = new GameObject("EVA_JetpackThrusterVFX");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.25f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.35f;
            main.startSpeed = 1.4f;
            main.startSize = 0.05f;
            main.startColor = new Color(0.75f, 0.92f, 1f, 0.45f);
            main.maxParticles = 24;
            var em = ps.emission;
            em.rateOverTime = 24f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 14f;
            sh.radius = 0.04f;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            Shader particleSh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleSh != null)
            {
                var pMat = new Material(particleSh);
                pMat.SetColor("_BaseColor", new Color(0.8f, 0.94f, 1f, 0.5f));
                pr.sharedMaterial = pMat;
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        // ------------------------------------------------------------------
        // 工具函数
        // ------------------------------------------------------------------

        private static void ConfigureRigBasics(GameObject rig, XRInteractionManager xrMgr, out TeleportationProvider tpProvider)
        {
            var cam = rig.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 500f;
                cam.allowHDR = true;
                var uac = GetOrAdd<UniversalAdditionalCameraData>(cam.gameObject);
                uac.renderPostProcessing = true;
                uac.allowXRRendering = true;
            }

            tpProvider = rig.GetComponentInChildren<TeleportationProvider>(true);
            if (tpProvider == null) tpProvider = rig.AddComponent<TeleportationProvider>();
            foreach (var inter in rig.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (inter == null) continue;
                inter.interactionManager = xrMgr;
                if (inter is XRBaseControllerInteractor ci) ci.allowHoveredActivate = true;
            }
        }

        private static void ApplyBlueEarthToRoot(Transform stationRoot)
        {
            var earthTf = FindDescendant(stationRoot, "Exterior_Earth");
            if (earthTf == null) return;

            var earthMat = AssetDatabase.LoadAssetAtPath<Material>(EarthMatPath);
            var atmoMat = AssetDatabase.LoadAssetAtPath<Material>(EarthAtmoMatPath);

            var rotator = GetOrAdd<EarthRotator>(earthTf.gameObject);
            Vector3 localPole = earthTf.InverseTransformDirection(Vector3.up).normalized;
            rotator.localAxis = localPole;
            rotator.degreesPerSecond = 1.5f;
            rotator.axisTilt = 23.4f;
            rotator.respectTimeScale = true;
            rotator.autoStart = true;
            MarkDirty(rotator);

            if (earthMat == null && atmoMat == null) return;

            var renderers = new List<Renderer>(earthTf.GetComponentsInChildren<Renderer>(true));
            if (earthTf.parent != null)
            {
                for (int i = 0; i < earthTf.parent.childCount; i++)
                {
                    var sib = earthTf.parent.GetChild(i);
                    if (sib == null || sib == earthTf) continue;
                    if (!sib.name.StartsWith("Exterior_Earth", StringComparison.Ordinal)) continue;
                    foreach (var r in sib.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!renderers.Contains(r)) renderers.Add(r);
                    }
                }
            }

            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (atmoMat != null && m.name.IndexOf("Mat_Earth_Atmosphere", StringComparison.Ordinal) >= 0)
                    {
                        mats[i] = atmoMat;
                        changed = true;
                    }
                    else if (earthMat != null && (m.name.IndexOf("Mat_Earth_Blue", StringComparison.Ordinal) >= 0 ||
                                                  m.name.IndexOf("Mat_Earth_Integrated", StringComparison.Ordinal) >= 0))
                    {
                        mats[i] = earthMat;
                        changed = true;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = mats;
                    MarkDirty(r);
                }
            }
        }

        private static void BindAudioClips(EVAAudioAtmosphere audioAtmo)
        {
            audioAtmo.BindClips(
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_SuitLatch.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_HelmetLock.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_VisorClick.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_Depressurize.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_Repressurize.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_HelmetBreathLoop.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_BoneConductionTap.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(EvaRootDir + "/Audio/EVA_JetpackPuff.wav"));
        }

        private static XRSimpleInteractable EnsureSimpleInteractable(
            Transform target,
            XRInteractionManager xrMgr,
            float minColliderSize,
            Transform fitFrom = null)
        {
            var existingBoxes = target.GetComponents<BoxCollider>();
            BoxCollider box = existingBoxes.Length > 0 ? existingBoxes[0] : target.gameObject.AddComponent<BoxCollider>();
            for (int i = 1; i < existingBoxes.Length; i++) UnityEngine.Object.DestroyImmediate(existingBoxes[i]);
            FitBoxCollider(target, fitFrom != null ? fitFrom : target, box, minColliderSize);
            box.isTrigger = false;
            MarkDirty(box);

            var simple = GetOrAdd<XRSimpleInteractable>(target.gameObject);
            simple.interactionManager = xrMgr;
            simple.interactionLayers = InteractionLayerMask.GetMask("Default");
            simple.colliders.Clear();
            simple.colliders.Add(box);
            MarkDirty(simple);
            return simple;
        }

        private static XRGrabInteractable EnsureHelmetGrabInteractable(Transform helmetTf, Transform attachTf, XRInteractionManager xrMgr)
        {
            var existingBoxes = helmetTf.GetComponents<BoxCollider>();
            BoxCollider box = existingBoxes.Length > 0 ? existingBoxes[0] : helmetTf.gameObject.AddComponent<BoxCollider>();
            for (int i = 1; i < existingBoxes.Length; i++) UnityEngine.Object.DestroyImmediate(existingBoxes[i]);
            FitBoxCollider(helmetTf, helmetTf, box, 0.28f);
            box.isTrigger = false;
            MarkDirty(box);

            // 注意：绝不挂载 ZeroGProp，避免影响 MainStationVerify 对 3 个维修道具 ZeroGProp 的计数检查
            var rb = GetOrAdd<Rigidbody>(helmetTf.gameObject);
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.drag = 1.2f;
            rb.angularDrag = 0.8f;
            MarkDirty(rb);

            var grab = GetOrAdd<XRGrabInteractable>(helmetTf.gameObject);
            grab.interactionManager = xrMgr;
            grab.interactionLayers = InteractionLayerMask.GetMask("Default");
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.attachTransform = attachTf;
            grab.colliders.Clear();
            grab.colliders.Add(box);
            MarkDirty(grab);
            return grab;
        }

        private static EVAHandrail EnsureHandrailComponent(
            Transform target,
            EVAHandrailRole role,
            Transform anchor,
            XRSimpleInteractable simple,
            string label)
        {
            var rail = GetOrAdd<EVAHandrail>(target.gameObject);
            rail.Bind(role, anchor, simple, label);
            MarkDirty(rail);
            return rail;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>();
            return existing != null ? existing : go.AddComponent<T>();
        }

        private static GameObject CreateHudPanel(Transform parent, string name, Vector2 pos, Vector2 size, Color bgColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = false;
            return go;
        }

        private static TMP_Text CreateTmpLabel(
            Transform parent,
            string name,
            string text,
            TMP_FontAsset font,
            float fontSize,
            Vector2 pos,
            Vector2 size,
            TextAlignmentOptions align,
            Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = color;
            tmp.enableWordWrapping = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateHudButton(
            Transform parent,
            string name,
            string label,
            TMP_FontAsset font,
            Vector2 pos,
            Vector2 size,
            Color bgColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;

            CreateTmpLabel(go.transform, "Label", label, font, 21, Vector2.zero, size - new Vector2(8f, 4f),
                TextAlignmentOptions.Center, Color.white);
            return btn;
        }

        private static void CleanupOldFirstPersonMounts(Transform rigRoot)
        {
            string[] names = { "EVA_FP_HelmetMount", "EVA_FP_GloveMount_L", "EVA_FP_GloveMount_R", "EVA_HelmetHUD_Canvas", "EVA_OverlayQuad" };
            var all = rigRoot.GetComponentsInChildren<Transform>(true);
            var toDestroy = new List<GameObject>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                for (int k = 0; k < names.Length; k++)
                {
                    if (all[i].name == names[k]) toDestroy.Add(all[i].gameObject);
                }
            }
            for (int i = 0; i < toDestroy.Count; i++)
            {
                if (toDestroy[i] != null) UnityEngine.Object.DestroyImmediate(toDestroy[i]);
            }
        }

        private static void FitBoxCollider(Transform host, Transform boundsSource, BoxCollider box, float minWorldSize)
        {
            var renderers = boundsSource.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds localBounds = default;

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                Bounds wb = r.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 lc = host.InverseTransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!hasBounds) { localBounds = new Bounds(lc, Vector3.zero); hasBounds = true; }
                    else localBounds.Encapsulate(lc);
                }
            }

            if (!hasBounds) localBounds = new Bounds(Vector3.zero, Vector3.zero);

            Vector3 ls = host.lossyScale;
            float sxAbs = Mathf.Abs(ls.x) > 1e-4f ? Mathf.Abs(ls.x) : 1f;
            float syAbs = Mathf.Abs(ls.y) > 1e-4f ? Mathf.Abs(ls.y) : 1f;
            float szAbs = Mathf.Abs(ls.z) > 1e-4f ? Mathf.Abs(ls.z) : 1f;

            Vector3 size = localBounds.size;
            size.x = Mathf.Max(size.x, minWorldSize / sxAbs);
            size.y = Mathf.Max(size.y, minWorldSize / syAbs);
            size.z = Mathf.Max(size.z, minWorldSize / szAbs);
            box.center = localBounds.center;
            box.size = size;
        }

        private static Bounds ComputeWorldBounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = new Bounds(root.position, Vector3.one * 0.2f);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (!has) { b = renderers[i].bounds; has = true; }
                else b.Encapsulate(renderers[i].bounds);
            }
            return b;
        }

        private static void CreatePointLight(Transform parent, string name, Vector3 pos, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.88f, 0.94f, 1f, 1f);
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            go.AddComponent<UniversalAdditionalLightData>();
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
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

        private static void DestroyAllSceneRootsNamed(Scene scene, string exactName)
        {
            if (!scene.IsValid()) return;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name == exactName) UnityEngine.Object.DestroyImmediate(roots[i]);
            }
        }

        private static Transform FindDescendant(Transform root, string exactName)
        {
            if (root == null) return null;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == exactName) return all[i];
            }
            return null;
        }

        private static Transform RequireDescendant(Transform root, string exactName)
        {
            var tf = FindDescendant(root, exactName);
            if (tf == null) throw new InvalidOperationException($"在 {root.name} 下找不到 EVA 节点：{exactName}");
            return tf;
        }

        private static void MarkDirty(UnityEngine.Object obj)
        {
            if (obj == null) return;
            EditorUtility.SetDirty(obj);
            if (PrefabUtility.IsPartOfPrefabInstance(obj))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }
        }

        // ------------------------------------------------------------------
        // 轻量 PCM WAV 合成工具
        // ------------------------------------------------------------------

        private static void WriteWavIfMissing(string assetPath, float[] samples, int sampleRate = 22050)
        {
            if (File.Exists(assetPath)) return;
            using (var fs = new FileStream(assetPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                int dataBytes = samples.Length * 2;
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                {
                    short val = (short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * 32767f);
                    bw.Write(val);
                }
            }
        }

        private static float[] SynthClick(float duration, float fStart, float fEnd, int sr = 22050)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var d = new float[n];
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                ph += 2f * Mathf.PI * Mathf.Lerp(fStart, fEnd, t) / sr;
                d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * 10f) * 0.6f;
            }
            return d;
        }

        private static float[] SynthBoneThump(float duration, int sr = 22050)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var d = new float[n];
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                ph += 2f * Mathf.PI * Mathf.Lerp(112f, 46f, t) / sr;
                float env = Mathf.Sin(Mathf.Min(1f, t * 14f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 10f);
                d[i] = Mathf.Sin(ph) * env * 0.85f;
            }
            return d;
        }

        private static float[] SynthAirflow(float duration, bool fadeOut, int sr = 22050)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var d = new float[n];
            float lp = 0f;
            uint seed = fadeOut ? 1337u : 7331u;
            for (int i = 0; i < n; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float w = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = lp * 0.86f + w * 0.14f;
                float t = (float)i / n;
                float env = fadeOut ? Mathf.Pow(1f - t, 1.4f) : Mathf.Sin(t * Mathf.PI * 0.5f) * (1f - t * 0.22f);
                d[i] = lp * env * 0.65f;
            }
            return d;
        }

        private static float[] SynthBreathLoop(float duration, int sr = 22050)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var d = new float[n];
            float lp = 0f;
            uint seed = 4242u;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                seed = seed * 1664525u + 1013904223u;
                float w = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = lp * 0.94f + w * 0.06f;
                float wave = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                float fan = Mathf.Sin(2f * Mathf.PI * 62f * i / sr) * 0.04f;
                d[i] = lp * (0.12f + 0.30f * wave * wave) + fan;
            }
            return d;
        }
    }
}
