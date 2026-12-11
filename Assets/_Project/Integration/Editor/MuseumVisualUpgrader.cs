using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SpaceStationVR.Integration.EditorTools
{
    /// <summary>
    /// 《星穹巡检官》博物馆展陈级画质总装升级器（阶段 P0）：
    ///   ① 升级 URP-PipelineAsset（4K 4 级联软阴影、附加光阴影、1.25x 超采样、HDR64、Box 反射探针）；
    ///   ② 升级 URP-Renderer（挂载高质量 DepthNormals SSAO 环境光遮蔽）；
    ///   ③ 升级 MainStation_VolumeProfile（HQ Bloom + ACES + ColorAdjustments + 微暗角）与太阳 LensFlare；
    ///   ④ 扫描内外舱与第一人称 FBX UV 完整度并输出报告；
    ///   ⑤ 将 40+ Art_Blender 材质全面赋能三平面微细节 PBR / 高折射厚玻璃 / 动态航天遥测屏；
    ///   ⑥ 在四舱段与轨道布设 5 枚 512 分辨率 Box-Projected ReflectionProbe、全舱 LightProbeGroup 与色温层次补光，
    ///      并烘焙持久化 .exr 立方体贴图。
    /// 绝不破坏成员 B/C/D 业务逻辑与接口。
    /// </summary>
    public static class MuseumVisualUpgrader
    {
        public const string PipelineAssetPath = "Assets/Settings/URP-PipelineAsset.asset";
        public const string RendererAssetPath = "Assets/Settings/URP-Renderer.asset";
        public const string VolumeProfilePath = "Assets/_Project/Art_Blender/Materials/MainStation_VolumeProfile.asset";
        public const string ArtMaterialDir = "Assets/_Project/Art_Blender/Materials";
        public const string LightingAssetDir = "Assets/_Project/Integration/Lighting";
        public const string SunLensFlareAssetPath = LightingAssetDir + "/Sun_OrbitalLensFlare.asset";
        public const string MuseumSkyboxMatPath = "Assets/_Project/Integration/Materials/Mat_SpaceSkybox_Museum.mat";

        [MenuItem("Tools/星穹巡检官/展陈画质/② 一键执行 P0 旗舰画质全面升级（含总装与探针烘焙）", false, 110)]
        public static void RunFullP0UpgradeMenu()
        {
            RunFullP0Upgrade(bakeProbes: true);
        }

        public static void BatchRunFullP0Upgrade()
        {
            try
            {
                RunFullP0Upgrade(bakeProbes: !SystemInfo.graphicsDeviceType.Equals(GraphicsDeviceType.Null));
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[MuseumVisualUpgrader] P0 升级批处理失败：\n" + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void RunFullP0Upgrade(bool bakeProbes)
        {
            // 1. 生成/校验 8 套 1024~2048 无缝高精 PBR 纹理 + 4K 无缝星空穹顶 + 全息边框精灵
            MuseumPBRTextureGenerator.GenerateAllPBRTextures(forceRegenerate: false);

            // 2. 升级 URP 旗舰管线 + SSAO + VolumeProfile + Sun LensFlare + 博物馆深空天空盒
            UpgradeURPPipelineAndRenderer();
            UpgradeVolumeProfile();
            EnsureSunLensFlareAsset();
            EnsureMuseumSpaceSkyboxMaterial();

            // 3. 扫描 FBX UV 完整度
            AuditFBXMeshUVs();

            // 4. 全面升级 40+ 材质为三平面高精 PBR / 光学玻璃 / 动态遥测屏幕
            UpgradeAllMuseumMaterials();

            // 5. 幂等重跑主场景总装与 EVA 集成，并在双场景布设+烘焙反射探针与色温补光
            MainStationAssembler.AssembleMainStation();
            SpaceStationVR.EVA.EditorTools.EVASpacewalkBuilder.PrepareEVAAssets();
            SpaceStationVR.EVA.EditorTools.EVASpacewalkBuilder.BuildTestSceneEVA();
            SetupAndSaveSceneLighting(SpaceStationVR.EVA.EditorTools.EVASpacewalkBuilder.TestScenePath, isMainStation: false, bakeProbes: false);

            SpaceStationVR.EVA.EditorTools.EVASpacewalkBuilder.IntegrateEVAIntoMainStation();
            SetupAndSaveSceneLighting(MainStationAssembler.MainScenePath, isMainStation: true, bakeProbes: bakeProbes);

            // 将烘焙好的 5 枚立方体贴图同步回 TestScene_EVA 的反射探针
            SetupAndSaveSceneLighting(SpaceStationVR.EVA.EditorTools.EVASpacewalkBuilder.TestScenePath, isMainStation: false, bakeProbes: false);

            AssetDatabase.SaveAssets();
            Debug.Log("[MuseumVisualUpgrader] 阶段 P0 博物馆展陈级画质全面升级完成！");
        }

        // ------------------------------------------------------------------
        // ① URP Pipeline Asset + SSAO Renderer Feature
        // ------------------------------------------------------------------

        public static void UpgradeURPPipelineAndRenderer()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null)
            {
                throw new InvalidOperationException("找不到 URP 管线资产：" + PipelineAssetPath);
            }

            var so = new SerializedObject(pipeline);
            SetInt(so, "m_RequireDepthTexture", 1);
            SetInt(so, "m_RequireOpaqueTexture", 1);
            SetInt(so, "m_OpaqueDownsampling", 0); // None - 全分辨率折射纹理
            SetInt(so, "m_SupportsHDR", 1);
            SetInt(so, "m_HDRColorBufferPrecision", (int)HDRColorBufferPrecision._64Bits);
            SetInt(so, "m_MSAA", 4);
            SetFloat(so, "m_RenderScale", 1.25f);
            SetInt(so, "m_UpscalingFilter", 0);

            // 主光阴影：4096、4 级联、高质软阴影、60m 距离
            SetInt(so, "m_MainLightRenderingMode", 1);
            SetInt(so, "m_MainLightShadowsSupported", 1);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetFloat(so, "m_ShadowDistance", 60f);
            SetInt(so, "m_ShadowCascadeCount", 4);
            SetVector3(so, "m_Cascade4Split", new Vector3(0.067f, 0.20f, 0.467f));
            SetFloat(so, "m_CascadeBorder", 0.20f);
            SetFloat(so, "m_ShadowDepthBias", 1.0f);
            SetFloat(so, "m_ShadowNormalBias", 0.65f);
            SetInt(so, "m_SoftShadowsSupported", 1);
            SetInt(so, "m_SoftShadowQuality", (int)SoftShadowQuality.High);
            SetInt(so, "m_ShadowType", 1);

            // 附加点/聚光源：每物体 8 盏 + 4096 阴影图集 + 高分档
            SetInt(so, "m_AdditionalLightsRenderingMode", 1);
            SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
            SetInt(so, "m_AdditionalLightShadowsSupported", 1);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 4096);
            SetInt(so, "m_AdditionalLightsShadowResolutionTierLow", 512);
            SetInt(so, "m_AdditionalLightsShadowResolutionTierMedium", 1024);
            SetInt(so, "m_AdditionalLightsShadowResolutionTierHigh", 2048);

            // 反射探针融合 + Box Projection + HDR 调色 + 镜头光晕
            SetInt(so, "m_ReflectionProbeBlending", 1);
            SetInt(so, "m_ReflectionProbeBoxProjection", 1);
            SetInt(so, "m_ColorGradingMode", (int)ColorGradingMode.HighDynamicRange);
            SetInt(so, "m_ColorGradingLutSize", 32);
            SetInt(so, "m_SupportDataDrivenLensFlare", 1);
            SetInt(so, "m_UseSRPBatcher", 1);

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            // 升级 URP-Renderer：添加并配置高质量 DepthNormals SSAO
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                throw new InvalidOperationException("找不到 URP Renderer 资产：" + RendererAssetPath);
            }

            var rendererSo = new SerializedObject(rendererData);
            SetInt(rendererSo, "m_RenderingMode", (int)RenderingMode.ForwardPlus); // Forward+ 消除单物体 8 光源上限与转头打光闪烁
            SetInt(rendererSo, "m_CopyDepthMode", 1); // AfterOpaques
            SetInt(rendererSo, "m_IntermediateTextureMode", 1); // Always
            SetInt(rendererSo, "m_ShadowTransparentReceive", 1);

            Type ssaoType = Type.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion, Unity.RenderPipelines.Universal.Runtime");
            if (ssaoType == null)
            {
                throw new InvalidOperationException("无法反射找到 URP ScreenSpaceAmbientOcclusion 类型。");
            }

            ScriptableRendererFeature ssaoFeature = null;
            var featuresProp = rendererSo.FindProperty("m_RendererFeatures");
            var featureMapProp = rendererSo.FindProperty("m_RendererFeatureMap");

            for (int i = 0; i < featuresProp.arraySize; i++)
            {
                var obj = featuresProp.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererFeature;
                if (obj != null && obj.GetType() == ssaoType)
                {
                    ssaoFeature = obj;
                    break;
                }
            }

            if (ssaoFeature == null)
            {
                ssaoFeature = ScriptableObject.CreateInstance(ssaoType) as ScriptableRendererFeature;
                ssaoFeature.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssaoFeature, rendererData);
                AssetDatabase.SaveAssets();

                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssaoFeature, out _, out long localId);

                int idx = featuresProp.arraySize;
                featuresProp.InsertArrayElementAtIndex(idx);
                featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue = ssaoFeature;

                if (featureMapProp != null)
                {
                    while (featureMapProp.arraySize < featuresProp.arraySize)
                    {
                        featureMapProp.InsertArrayElementAtIndex(featureMapProp.arraySize);
                    }
                    featureMapProp.GetArrayElementAtIndex(idx).longValue = localId;
                }
            }

            // 配置 SSAO 为博物馆 PCVR 高精度参数（DepthNormals + High Samples + Bilateral Blur + Radius 0.20 + Intensity 1.15）
            var ssaoSo = new SerializedObject(ssaoFeature);
            var settingsProp = ssaoSo.FindProperty("m_Settings");
            if (settingsProp != null)
            {
                SetRelEnum(settingsProp, "AOMethod", 0); // BlueNoise
                SetRelBool(settingsProp, "Downsample", false);
                SetRelBool(settingsProp, "AfterOpaque", false);
                SetRelEnum(settingsProp, "Source", 1); // DepthNormals
                SetRelEnum(settingsProp, "NormalSamples", 2); // High
                SetRelEnum(settingsProp, "Samples", 0); // High (12 samples)
                SetRelEnum(settingsProp, "BlurQuality", 0); // High (Bilateral)
                SetRelFloat(settingsProp, "Intensity", 1.15f);
                SetRelFloat(settingsProp, "DirectLightingStrength", 0.22f);
                SetRelFloat(settingsProp, "Radius", 0.20f);
                SetRelFloat(settingsProp, "Falloff", 60f);
            }
            ssaoSo.ApplyModifiedPropertiesWithoutUndo();
            ssaoFeature.SetActive(true);
            ssaoFeature.Create();
            EditorUtility.SetDirty(ssaoFeature);

            rendererSo.ApplyModifiedPropertiesWithoutUndo();
            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);

            AssetDatabase.SaveAssets();
            Debug.Log("[MuseumVisualUpgrader] URP 管线（4K 4-Cascade SoftShadow + 1.25x RenderScale + HDR64）与 SSAO 已升级。");
        }

        // ------------------------------------------------------------------
        // ② 电影级后处理 Profile & 太阳 LensFlare
        // ------------------------------------------------------------------

        public static void UpgradeVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                throw new InvalidOperationException("找不到后处理 Profile：" + VolumeProfilePath);
            }

            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.30f);
            bloom.scatter.Override(0.62f);
            bloom.clamp.Override(65472f);
            bloom.highQualityFiltering.Override(true);
#pragma warning disable 0618
            bloom.skipIterations.Override(0);
#pragma warning restore 0618
            bloom.maxIterations.Override(6);
            EditorUtility.SetDirty(bloom);

            if (!profile.TryGet<Tonemapping>(out var tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);
            EditorUtility.SetDirty(tone);

            if (!profile.TryGet<ColorAdjustments>(out var colorAdj)) colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.active = true;
            colorAdj.postExposure.Override(0.05f);
            colorAdj.contrast.Override(10f);
            colorAdj.saturation.Override(9f);
            colorAdj.colorFilter.Override(Color.white);
            EditorUtility.SetDirty(colorAdj);

            if (!profile.TryGet<Vignette>(out var vignette)) vignette = profile.Add<Vignette>(true);
            vignette.active = true;
            vignette.color.Override(new Color(0.01f, 0.02f, 0.05f, 1f));
            vignette.intensity.Override(0.14f);
            vignette.smoothness.Override(0.45f);
            vignette.rounded.Override(true);
            EditorUtility.SetDirty(vignette);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[MuseumVisualUpgrader] MainStation_VolumeProfile 已升级为电影级 ACES + HQ Bloom + ColorAdjustments。");
        }

        public static LensFlareDataSRP EnsureSunLensFlareAsset()
        {
            Directory.CreateDirectory(LightingAssetDir);
            var flare = AssetDatabase.LoadAssetAtPath<LensFlareDataSRP>(SunLensFlareAssetPath);
            if (flare == null)
            {
                flare = ScriptableObject.CreateInstance<LensFlareDataSRP>();
                AssetDatabase.CreateAsset(flare, SunLensFlareAssetPath);
            }

            var coreGlow = new LensFlareDataElementSRP
            {
                visible = true,
                flareType = SRPLensFlareType.Circle,
                position = 0f,
                localIntensity = 1.6f,
                uniformScale = 0.42f,
                sizeXY = new Vector2(1.0f, 1.0f),
                tint = new Color(1.0f, 0.96f, 0.88f, 0.85f),
                blendMode = SRPLensFlareBlendMode.Additive,
                fallOff = 0.88f,
                edgeOffset = 0.05f
            };

            var anamorphicStreak = new LensFlareDataElementSRP
            {
                visible = true,
                flareType = SRPLensFlareType.Circle,
                position = 0f,
                localIntensity = 0.65f,
                uniformScale = 0.35f,
                sizeXY = new Vector2(5.2f, 0.14f),
                tint = new Color(0.68f, 0.86f, 1.0f, 0.55f),
                blendMode = SRPLensFlareBlendMode.Additive,
                fallOff = 0.92f,
                edgeOffset = 0.04f
            };

            var hexGhosts = new LensFlareDataElementSRP
            {
                visible = true,
                flareType = SRPLensFlareType.Polygon,
                sideCount = 6,
                position = 0.45f,
                localIntensity = 0.28f,
                uniformScale = 0.14f,
                sizeXY = Vector2.one,
                tint = new Color(0.95f, 0.78f, 0.45f, 0.42f),
                blendMode = SRPLensFlareBlendMode.Additive,
                allowMultipleElement = true,
                count = 4,
                lengthSpread = 1.35f,
                fallOff = 0.78f,
                edgeOffset = 0.15f,
                sdfRoundness = 0.15f
            };

            flare.elements = new[] { coreGlow, anamorphicStreak, hexGhosts };
            EditorUtility.SetDirty(flare);
            AssetDatabase.SaveAssets();
            return flare;
        }

        public static Material EnsureMuseumSpaceSkyboxMaterial()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MuseumSkyboxMatPath));
            var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(MuseumPBRTextureGenerator.SkyboxTexPath);
            Shader skyShader = Shader.Find("Skybox/Cubemap");
            if (skyShader == null) return null;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MuseumSkyboxMatPath);
            if (mat == null)
            {
                mat = new Material(skyShader);
                AssetDatabase.CreateAsset(mat, MuseumSkyboxMatPath);
            }
            else if (mat.shader != skyShader)
            {
                mat.shader = skyShader;
            }

            if (cubemap != null) mat.SetTexture("_Tex", cubemap);
            mat.SetColor("_Tint", new Color(0.48f, 0.50f, 0.54f, 1f));
            mat.SetFloat("_Exposure", 1.0f);
            mat.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        // ------------------------------------------------------------------
        // ③ FBX 网格 UV 完整度扫描审计
        // ------------------------------------------------------------------

        public static void AuditFBXMeshUVs()
        {
            string[] fbxPaths =
            {
                "Assets/_Project/Art_Blender/Models/SpaceStation_Interior.fbx",
                "Assets/_Project/Art_Blender/Models/SpaceStation_Exterior.fbx",
                "Assets/_Project/EVA_Spacewalk/Models/EVA_FirstPersonRig.fbx"
            };

            var sb = new StringBuilder();
            sb.AppendLine("===== FBX 网格 UV 完整度审计报告 =====");

            foreach (var path in fbxPaths)
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                int total = 0, withUv = 0, missingUv = 0, degenerateUv = 0;
                var missingNames = new List<string>();

                foreach (var obj in assets)
                {
                    if (!(obj is Mesh mesh)) continue;
                    total++;
                    var uvs = mesh.uv;
                    if (uvs == null || uvs.Length == 0)
                    {
                        missingUv++;
                        missingNames.Add(mesh.name);
                        continue;
                    }

                    Vector2 min = uvs[0], max = uvs[0];
                    for (int i = 1; i < uvs.Length; i++)
                    {
                        min = Vector2.Min(min, uvs[i]);
                        max = Vector2.Max(max, uvs[i]);
                    }
                    if ((max - min).sqrMagnitude < 1e-6f)
                    {
                        degenerateUv++;
                        missingNames.Add(mesh.name + "(退化UV)");
                    }
                    else
                    {
                        withUv++;
                    }
                }

                sb.AppendLine($"• {Path.GetFileName(path)}: 总网格={total}, 正常UV={withUv}, 无UV={missingUv}, 退化UV={degenerateUv}");
                if (missingNames.Count > 0)
                {
                    int showCount = Math.Min(missingNames.Count, 12);
                    sb.AppendLine("  示例缺UV网格: " + string.Join(", ", missingNames.GetRange(0, showCount)) +
                                  (missingNames.Count > showCount ? $" ... (+{missingNames.Count - showCount})" : ""));
                }
            }

            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/MeshUVAudit.txt"));
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------------
        // ④ 全舱 40+ 材质全面升级（三平面 PBR + 高折射光学玻璃 + 动态遥测屏）
        // ------------------------------------------------------------------

        private struct TriplanarProfile
        {
            public string textureSet;
            public float scale;
            public float bumpScale;
            public float albedoVar;
            public float smoothVar;
            public float metalVar;
            public float occlusion;
            public float wear;
            public float? smoothnessOverride;
            public float? metallicOverride;
        }

        public static void UpgradeAllMuseumMaterials()
        {
            Shader triplanarShader = Shader.Find("StarInspector/MuseumTriplanarPBR");
            Shader glassShader = Shader.Find("StarInspector/MuseumAerospaceGlass");
            Shader screenShader = Shader.Find("StarInspector/SpaceTelemetryScreen");

            if (triplanarShader == null || glassShader == null || screenShader == null)
            {
                throw new InvalidOperationException(
                    $"P0 着色器未编译或缺失：Triplanar={triplanarShader != null}, Glass={glassShader != null}, Screen={screenShader != null}");
            }

            // 预加载 8 套纹理
            var texCache = new Dictionary<string, (Texture2D alb, Texture2D nrm, Texture2D mask)>();
            string[] setNames =
            {
                "PBR_QuiltedLiner", "PBR_HullPanels", "PBR_BrushedMetal", "PBR_FloorDeck",
                "PBR_MLIGoldFoil", "PBR_SolarPV", "PBR_KevlarSuit", "PBR_RubberGrip"
            };
            foreach (var s in setNames)
            {
                var p = MuseumPBRTextureGenerator.GetPaths(s);
                var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(p.albedoPath);
                var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(p.normalPath);
                var msk = AssetDatabase.LoadAssetAtPath<Texture2D>(p.maskPath);
                if (alb == null || nrm == null || msk == null)
                {
                    throw new InvalidOperationException("缺少 PBR 纹理资产套件：" + s);
                }
                texCache[s] = (alb, nrm, msk);
            }

            // 1. 定义三平面 PBR 材质映射表（覆盖全部室内外非发光不透明材质）
            var pbrMap = new Dictionary<string, TriplanarProfile>
            {
                // 舱壁软包绗缝组
                ["Mat_Liner_Cream"]      = new TriplanarProfile { textureSet = "PBR_QuiltedLiner", scale = 1.65f, bumpScale = 1.15f, albedoVar = 0.34f, smoothVar = 0.28f, metalVar = 0.0f, occlusion = 0.90f, wear = 0.16f, smoothnessOverride = 0.38f },
                ["Mat_Quilted_Pad"]      = new TriplanarProfile { textureSet = "PBR_QuiltedLiner", scale = 2.05f, bumpScale = 1.30f, albedoVar = 0.36f, smoothVar = 0.25f, metalVar = 0.0f, occlusion = 0.92f, wear = 0.15f, smoothnessOverride = 0.32f },
                ["Mat_Hab_Warm"]         = new TriplanarProfile { textureSet = "PBR_QuiltedLiner", scale = 1.75f, bumpScale = 1.10f, albedoVar = 0.32f, smoothVar = 0.26f, metalVar = 0.0f, occlusion = 0.88f, wear = 0.14f, smoothnessOverride = 0.36f },
                ["Mat_SleepBag"]         = new TriplanarProfile { textureSet = "PBR_QuiltedLiner", scale = 2.80f, bumpScale = 1.05f, albedoVar = 0.35f, smoothVar = 0.22f, metalVar = 0.0f, occlusion = 0.85f, wear = 0.12f, smoothnessOverride = 0.24f },

                // 航天烤漆舱体/结构面板组（柔和缎面烤漆 + 锐利接缝铆钉，杜绝太阳直射过曝与锯齿噪点）
                ["Mat_Hull_White"]       = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 0.85f, bumpScale = 0.62f, albedoVar = 0.24f, smoothVar = 0.24f, metalVar = 0.10f, occlusion = 0.86f, wear = 0.18f, metallicOverride = 0.16f, smoothnessOverride = 0.52f },
                ["Mat_Ext_ThermalWhite"] = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 0.65f, bumpScale = 0.58f, albedoVar = 0.24f, smoothVar = 0.22f, metalVar = 0.08f, occlusion = 0.86f, wear = 0.16f, metallicOverride = 0.10f, smoothnessOverride = 0.44f },
                ["Mat_Service_Panel"]    = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 1.35f, bumpScale = 0.68f, albedoVar = 0.26f, smoothVar = 0.26f, metalVar = 0.12f, occlusion = 0.88f, wear = 0.20f, metallicOverride = 0.28f, smoothnessOverride = 0.54f },
                ["Mat_Tianhe_Blue"]      = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 1.80f, bumpScale = 0.45f, albedoVar = 0.18f, smoothVar = 0.20f, metalVar = 0.10f, occlusion = 0.78f, wear = 0.16f, metallicOverride = 0.22f, smoothnessOverride = 0.66f },
                ["Mat_ChinaRed"]         = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 2.20f, bumpScale = 0.40f, albedoVar = 0.16f, smoothVar = 0.18f, metalVar = 0.08f, occlusion = 0.76f, wear = 0.14f, metallicOverride = 0.14f, smoothnessOverride = 0.62f },
                ["Mat_Hazard_Amber"]     = new TriplanarProfile { textureSet = "PBR_HullPanels",   scale = 2.00f, bumpScale = 0.50f, albedoVar = 0.20f, smoothVar = 0.22f, metalVar = 0.08f, occlusion = 0.80f, wear = 0.18f, metallicOverride = 0.14f, smoothnessOverride = 0.58f },

                // CNC 细腻缎面拉丝金属/管路/镀铬组（平滑低噪点法线，彻底消除深色金属条形码高光闪烁）
                ["Mat_Titanium"]         = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 1.80f, bumpScale = 0.34f, albedoVar = 0.22f, smoothVar = 0.22f, metalVar = 0.12f, occlusion = 0.82f, wear = 0.18f, metallicOverride = 0.76f, smoothnessOverride = 0.58f },
                ["Mat_Dark_Metal"]       = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 1.60f, bumpScale = 0.26f, albedoVar = 0.20f, smoothVar = 0.18f, metalVar = 0.10f, occlusion = 0.84f, wear = 0.14f, metallicOverride = 0.68f, smoothnessOverride = 0.48f },
                ["Mat_Chrome"]           = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 2.20f, bumpScale = 0.14f, albedoVar = 0.10f, smoothVar = 0.12f, metalVar = 0.06f, occlusion = 0.70f, wear = 0.12f, metallicOverride = 0.94f, smoothnessOverride = 0.90f },
                ["Mat_Contact_Copper"]   = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 2.40f, bumpScale = 0.32f, albedoVar = 0.18f, smoothVar = 0.20f, metalVar = 0.10f, occlusion = 0.80f, wear = 0.18f, metallicOverride = 0.86f, smoothnessOverride = 0.74f },
                ["Mat_EVA_GoldRail"]     = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 2.60f, bumpScale = 0.28f, albedoVar = 0.16f, smoothVar = 0.18f, metalVar = 0.08f, occlusion = 0.76f, wear = 0.18f, metallicOverride = 0.88f, smoothnessOverride = 0.78f },
                ["Mat_Ext_Radiator"]     = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 1.25f, bumpScale = 0.34f, albedoVar = 0.20f, smoothVar = 0.20f, metalVar = 0.12f, occlusion = 0.82f, wear = 0.16f, metallicOverride = 0.64f, smoothnessOverride = 0.66f },
                ["Mat_Pipe_Blue"]        = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 2.20f, bumpScale = 0.26f, albedoVar = 0.16f, smoothVar = 0.18f, metalVar = 0.10f, occlusion = 0.76f, wear = 0.14f, metallicOverride = 0.42f, smoothnessOverride = 0.66f },
                ["Mat_Pipe_Orange"]      = new TriplanarProfile { textureSet = "PBR_BrushedMetal", scale = 2.20f, bumpScale = 0.26f, albedoVar = 0.16f, smoothVar = 0.18f, metalVar = 0.10f, occlusion = 0.76f, wear = 0.14f, metallicOverride = 0.38f, smoothnessOverride = 0.62f },

                // 防滑甲板与地板格栅组
                ["Mat_Floor_Deck"]       = new TriplanarProfile { textureSet = "PBR_FloorDeck",    scale = 1.45f, bumpScale = 0.92f, albedoVar = 0.30f, smoothVar = 0.32f, metalVar = 0.14f, occlusion = 0.90f, wear = 0.26f, metallicOverride = 0.54f, smoothnessOverride = 0.48f },
                ["Mat_Floor_Grate"]      = new TriplanarProfile { textureSet = "PBR_FloorDeck",    scale = 2.00f, bumpScale = 0.98f, albedoVar = 0.32f, smoothVar = 0.34f, metalVar = 0.16f, occlusion = 0.92f, wear = 0.28f, metallicOverride = 0.66f, smoothnessOverride = 0.52f },

                // 舱外特种材质：温暖饱满金色 MLI 隔热箔、高光泽单晶硅太阳翼、飞天凯夫拉编织服
                ["Mat_Ext_MLI_Gold"]     = new TriplanarProfile { textureSet = "PBR_MLIGoldFoil",  scale = 1.15f, bumpScale = 0.72f, albedoVar = 0.26f, smoothVar = 0.24f, metalVar = 0.12f, occlusion = 0.78f, wear = 0.24f, metallicOverride = 0.62f, smoothnessOverride = 0.68f },
                ["Mat_Solar_PV"]         = new TriplanarProfile { textureSet = "PBR_SolarPV",      scale = 1.25f, bumpScale = 0.85f, albedoVar = 0.52f, smoothVar = 0.32f, metalVar = 0.32f, occlusion = 0.88f, wear = 0.28f, metallicOverride = 0.58f, smoothnessOverride = 0.90f },
                ["Mat_EVA_SuitWhite"]    = new TriplanarProfile { textureSet = "PBR_KevlarSuit",   scale = 4.00f, bumpScale = 0.85f, albedoVar = 0.22f, smoothVar = 0.22f, metalVar = 0.0f, occlusion = 0.84f, wear = 0.14f, metallicOverride = 0.04f, smoothnessOverride = 0.40f },
                ["Mat_EVA_JointGray"]    = new TriplanarProfile { textureSet = "PBR_KevlarSuit",   scale = 4.20f, bumpScale = 0.88f, albedoVar = 0.24f, smoothVar = 0.22f, metalVar = 0.06f, occlusion = 0.86f, wear = 0.14f, metallicOverride = 0.12f, smoothnessOverride = 0.36f },

                // 橡胶/魔术贴/生物栽培基质与幼苗
                ["Mat_Rubber"]           = new TriplanarProfile { textureSet = "PBR_RubberGrip",   scale = 3.50f, bumpScale = 1.10f, albedoVar = 0.26f, smoothVar = 0.24f, metalVar = 0.0f, occlusion = 0.88f, wear = 0.12f, metallicOverride = 0.0f, smoothnessOverride = 0.20f },
                ["Mat_Velcro"]           = new TriplanarProfile { textureSet = "PBR_RubberGrip",   scale = 5.50f, bumpScale = 1.35f, albedoVar = 0.30f, smoothVar = 0.18f, metalVar = 0.0f, occlusion = 0.92f, wear = 0.10f, metallicOverride = 0.0f, smoothnessOverride = 0.10f },
                ["Mat_Substrate"]        = new TriplanarProfile { textureSet = "PBR_RubberGrip",   scale = 4.00f, bumpScale = 1.40f, albedoVar = 0.36f, smoothVar = 0.22f, metalVar = 0.0f, occlusion = 0.92f, wear = 0.10f, metallicOverride = 0.0f, smoothnessOverride = 0.18f },
                ["Mat_Seedling"]         = new TriplanarProfile { textureSet = "PBR_KevlarSuit",   scale = 6.00f, bumpScale = 0.55f, albedoVar = 0.22f, smoothVar = 0.22f, metalVar = 0.0f, occlusion = 0.72f, wear = 0.10f, metallicOverride = 0.0f, smoothnessOverride = 0.52f }
            };

            int upgradedPbr = 0;
            foreach (var kv in pbrMap)
            {
                string matPath = $"{ArtMaterialDir}/{kv.Key}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) continue;

                // 读取原色、金属度、光滑度、自发光，严格保留成员 A 原始配色基因
                Color baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                float origMet = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
                float origSmooth = mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness") : 0.5f;
                Color origEmiss = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;

                var prof = kv.Value;
                var tex = texCache[prof.textureSet];

                mat.shader = triplanarShader;
                if (kv.Key == "Mat_Ext_ThermalWhite")
                {
                    baseCol = new Color(0.75f, 0.77f, 0.80f, 1f);
                }
                else if (kv.Key == "Mat_Ext_MLI_Gold")
                {
                    baseCol = new Color(0.98f, 0.72f, 0.16f, 1f);
                    origEmiss = new Color(0.055f, 0.032f, 0.004f, 1f);
                }
                mat.SetColor("_BaseColor", baseCol);
                mat.SetFloat("_Metallic", prof.metallicOverride ?? origMet);
                mat.SetFloat("_Smoothness", prof.smoothnessOverride ?? origSmooth);
                mat.SetFloat("_OcclusionStrength", prof.occlusion);
                mat.SetColor("_EmissionColor", origEmiss);

                mat.SetTexture("_DetailAlbedoMap", tex.alb);
                mat.SetTexture("_DetailBumpMap", tex.nrm);
                mat.SetTexture("_DetailMaskMap", tex.mask);
                mat.SetFloat("_TriplanarScale", prof.scale);
                mat.SetFloat("_TriplanarSharpness", 6.0f);
                mat.SetFloat("_BumpScale", prof.bumpScale);
                mat.SetFloat("_AlbedoVarStrength", prof.albedoVar);
                mat.SetFloat("_SmoothnessVarStrength", prof.smoothVar);
                mat.SetFloat("_MetallicVarStrength", prof.metalVar);
                mat.SetFloat("_WearHighlight", prof.wear);
                mat.SetFloat("_UseWorldSpace", 0.0f);
                mat.SetFloat("_Cull", 2.0f);
                mat.enableInstancing = true;

                EditorUtility.SetDirty(mat);
                upgradedPbr++;
            }

            // 1b. 润色工业红按钮（深红高光玻璃质感，消除粉白塑料感）
            var redBtnMat = AssetDatabase.LoadAssetAtPath<Material>($"{ArtMaterialDir}/Mat_Btn_Red.mat");
            if (redBtnMat != null)
            {
                redBtnMat.SetColor("_BaseColor", new Color(0.74f, 0.04f, 0.04f, 1f));
                redBtnMat.SetFloat("_Metallic", 0.10f);
                redBtnMat.SetFloat("_Smoothness", 0.90f);
                redBtnMat.EnableKeyword("_EMISSION");
                redBtnMat.SetColor("_EmissionColor", new Color(0.28f, 0.015f, 0.015f, 1f));
                EditorUtility.SetDirty(redBtnMat);
            }

            // 2. 升级 4 块高折射厚玻璃/透明面窗材质（玻璃柱设为 queue 2950，保证内部气泡粒子 100% 通透清晰）
            UpgradeGlassMaterial("Mat_Glass_Tube", glassShader,
                baseCol: new Color(0.74f, 0.94f, 1.0f, 0.16f),
                coating: new Color(0.32f, 0.86f, 1.0f, 1.0f),
                coatingStr: 0.78f, metallic: 0.06f, smooth: 0.98f, fresnelPow: 3.1f, fresnelBias: 0.09f, refract: 0.011f, refl: 1.65f, cull: 2f, queue: 2950);

            // 穹顶观景大窗：抗反射航空石英玻璃（抑制舱内点光镜面圆斑，保证窗外 4K 地球零杂光干扰）
            UpgradeGlassMaterial("Mat_Window_Glass", glassShader,
                baseCol: new Color(0.84f, 0.95f, 1.0f, 0.05f),
                coating: new Color(0.36f, 0.78f, 1.0f, 1.0f),
                coatingStr: 0.25f, metallic: 0.02f, smooth: 0.98f, fresnelPow: 4.8f, fresnelBias: 0.02f, refract: 0.001f, refl: 0.35f, cull: 2f, queue: 2950, directSpec: 0.02f);

            UpgradeGlassMaterial("Mat_EVA_ClearVisor", glassShader,
                baseCol: new Color(0.82f, 0.94f, 1.0f, 0.15f),
                coating: new Color(0.45f, 0.85f, 1.0f, 1.0f),
                coatingStr: 0.65f, metallic: 0.08f, smooth: 0.98f, fresnelPow: 3.6f, fresnelBias: 0.07f, refract: 0.006f, refl: 1.45f, cull: 0f, queue: 3000);

            // 展示架飞天服镀金面罩：高反光镜面镀金太阳滤光层（借助真实烘焙的舱内反射探针泛出金属镜面金光）
            UpgradeGlassMaterial("Mat_EVA_GoldVisor", glassShader,
                baseCol: new Color(1.0f, 0.80f, 0.24f, 0.94f),
                coating: new Color(1.0f, 0.90f, 0.44f, 1.0f),
                coatingStr: 1.25f, metallic: 0.86f, smooth: 0.95f, fresnelPow: 2.6f, fresnelBias: 0.55f, refract: 0.0f, refl: 2.15f, cull: 0f, queue: 3000);

            // 3. 升级 4 块动态航天遥测控制台屏幕材质
            UpgradeScreenMaterial("Mat_Screen_Main", screenShader, mode: 0,
                baseCol: new Color(0.015f, 0.04f, 0.08f, 1f),
                nominalCol: new Color(0.16f, 0.92f, 0.68f, 1f),
                accentCol: new Color(0.14f, 0.74f, 1.0f, 1f),
                alertCol: new Color(1.0f, 0.28f, 0.10f, 1f),
                defaultHealth: 0.35f, emissionGain: 1.85f, planarScale: 1.15f);

            UpgradeScreenMaterial("Mat_Screen_Power", screenShader, mode: 1,
                baseCol: new Color(0.05f, 0.03f, 0.015f, 1f),
                nominalCol: new Color(0.18f, 0.94f, 0.56f, 1f),
                accentCol: new Color(1.0f, 0.72f, 0.18f, 1f),
                alertCol: new Color(1.0f, 0.30f, 0.08f, 1f),
                defaultHealth: 0.0f, emissionGain: 1.95f, planarScale: 1.35f);

            UpgradeScreenMaterial("Mat_Screen_Life", screenShader, mode: 2,
                baseCol: new Color(0.015f, 0.05f, 0.07f, 1f),
                nominalCol: new Color(0.14f, 0.90f, 0.86f, 1f),
                accentCol: new Color(0.22f, 0.78f, 1.0f, 1f),
                alertCol: new Color(1.0f, 0.40f, 0.12f, 1f),
                defaultHealth: 0.0f, emissionGain: 1.85f, planarScale: 1.35f);

            UpgradeScreenMaterial("Mat_Screen_Bio", screenShader, mode: 3,
                baseCol: new Color(0.015f, 0.06f, 0.03f, 1f),
                nominalCol: new Color(0.20f, 0.96f, 0.46f, 1f),
                accentCol: new Color(0.56f, 0.88f, 0.28f, 1f),
                alertCol: new Color(1.0f, 0.38f, 0.14f, 1f),
                defaultHealth: 0.0f, emissionGain: 1.85f, planarScale: 1.35f);

            AssetDatabase.SaveAssets();
            Debug.Log($"[MuseumVisualUpgrader] 材质全面升级完成：三平面 PBR={upgradedPbr} 个，高折射光学玻璃=4 个，动态遥测屏=4 个。");
        }

        private static void UpgradeGlassMaterial(
            string matName, Shader shader, Color baseCol, Color coating, float coatingStr,
            float metallic, float smooth, float fresnelPow, float fresnelBias, float refract, float refl, float cull, int queue = 3000, float directSpec = 1.0f)
        {
            string path = $"{ArtMaterialDir}/{matName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;

            mat.shader = shader;
            mat.SetColor("_BaseColor", baseCol);
            mat.SetColor("_CoatingColor", coating);
            mat.SetFloat("_CoatingStrength", coatingStr);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smooth);
            mat.SetFloat("_FresnelPower", fresnelPow);
            mat.SetFloat("_FresnelBias", fresnelBias);
            mat.SetFloat("_RefractionStrength", refract);
            mat.SetFloat("_ReflectionIntensity", refl);
            mat.SetFloat("_DirectSpecIntensity", directSpec);
            mat.SetFloat("_Cull", cull);
            mat.renderQueue = queue;
            EditorUtility.SetDirty(mat);
        }

        private static void UpgradeScreenMaterial(
            string matName, Shader shader, int mode, Color baseCol, Color nominalCol, Color accentCol,
            Color alertCol, float defaultHealth, float emissionGain, float planarScale)
        {
            string path = $"{ArtMaterialDir}/{matName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;

            mat.shader = shader;
            mat.SetColor("_BaseColor", baseCol);
            mat.SetColor("_NominalColor", nominalCol);
            mat.SetColor("_AccentColor", accentCol);
            mat.SetColor("_AlertColor", alertCol);
            mat.SetFloat("_ScreenMode", mode);
            mat.SetFloat("_HealthState", defaultHealth);
            mat.SetFloat("_EmissionGain", emissionGain);
            mat.SetVector("_SubStates", new Vector4(0f, 0f, 0f, 0f));
            mat.SetFloat("_UseWorldBounds", 0f);
            mat.SetFloat("_IsCircularDial", 0f);
            mat.SetFloat("_PlanarScale", planarScale);
            EditorUtility.SetDirty(mat);
        }

        // ------------------------------------------------------------------
        // ⑤ 4 舱段 + 轨道反射探针 + LightProbeGroup + 博物馆色温灯光体系
        // ------------------------------------------------------------------

        public static void SetupAndSaveSceneLighting(string scenePath, bool isMainStation, bool bakeProbes)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("无法打开场景配置博物馆光照：" + scenePath);
            }

            SetupMuseumLightingAndProbesInOpenScene(isMainStation, bakeProbes);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("保存场景失败：" + scenePath);
            }
        }

        public static void SetupMuseumLightingAndProbesInOpenScene(bool isMainStation, bool bakeProbes)
        {
            Directory.CreateDirectory(LightingAssetDir);
            var scene = EditorSceneManager.GetActiveScene();
            var interior = FindSceneRoot(scene, "SpaceStation_Interior");
            var exterior = FindSceneRoot(scene, "SpaceStation_Exterior");

            // 1. 升级深空无缝星空天空盒与环境反射层次
            var museumSky = EnsureMuseumSpaceSkyboxMaterial();
            if (museumSky != null) RenderSettings.skybox = museumSky;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.21f, 0.34f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.11f, 0.15f, 0.23f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.08f, 0.13f, 1f);
            RenderSettings.reflectionIntensity = 1.05f;
            RenderSettings.defaultReflectionResolution = 512;

            // 2. 升级 Sun_DirectionalLight（均衡轨道太阳光照，不剪裁白色外舱面板高光 + SRP 镜头光晕）
            var sunGo = FindSceneRoot(scene, "Sun_DirectionalLight");
            if (sunGo != null)
            {
                var sunLight = sunGo.GetComponent<Light>();
                if (sunLight != null)
                {
                    sunLight.shadows = LightShadows.Soft;
                    sunLight.shadowStrength = 0.88f;
                    sunLight.shadowBias = 0.04f;
                    sunLight.shadowNormalBias = 0.32f;
                    sunLight.intensity = 1.55f;
                    sunLight.color = new Color(1.0f, 0.96f, 0.90f, 1f);
                    EditorUtility.SetDirty(sunLight);
                }
                var sunData = sunGo.GetComponent<UniversalAdditionalLightData>() ?? sunGo.AddComponent<UniversalAdditionalLightData>();
                sunData.softShadowQuality = SoftShadowQuality.High;
                EditorUtility.SetDirty(sunData);

                var flareAsset = EnsureSunLensFlareAsset();
                var flareComp = sunGo.GetComponent<LensFlareComponentSRP>() ?? sunGo.AddComponent<LensFlareComponentSRP>();
                flareComp.lensFlareData = flareAsset;
                flareComp.intensity = 0.82f;
                flareComp.scale = 1.0f;
                flareComp.useOcclusion = true;
                flareComp.occlusionRadius = 0.25f;
                flareComp.sampleCount = 32;
                flareComp.occlusionOffset = 0.05f;
                flareComp.allowOffScreen = false;
                EditorUtility.SetDirty(flareComp);
            }

            // 3. 升级 Cabin_Lights 下 4 盏核心舱灯（开启高质量软阴影，严格保持 4 盏不动数量与父级）
            var cabinLightsRoot = FindSceneRoot(scene, "Cabin_Lights");
            if (cabinLightsRoot != null)
            {
                foreach (var l in cabinLightsRoot.GetComponentsInChildren<Light>(true))
                {
                    if (l == null || l.type == LightType.Directional) continue;
                    l.shadows = LightShadows.Soft;
                    l.shadowStrength = 0.72f;
                    l.shadowBias = 0.035f;
                    l.shadowNormalBias = 0.24f;
                    l.shadowNearPlane = 0.14f;

                    if (l.name == "Light_Habitation")
                    {
                        l.color = new Color(1.0f, 0.91f, 0.78f, 1f);
                        l.intensity = 1.85f;
                        l.range = 6.8f;
                    }
                    else if (l.name == "Light_CoreLabHall")
                    {
                        l.color = new Color(0.86f, 0.94f, 1.0f, 1f);
                        l.intensity = 2.25f;
                        l.range = 8.6f;
                    }
                    else if (l.name == "Light_NodeHub")
                    {
                        l.color = new Color(0.90f, 0.96f, 1.0f, 1f);
                        l.intensity = 1.85f;
                        l.range = 6.2f;
                    }
                    else if (l.name == "Light_CupolaObservatory")
                    {
                        l.color = new Color(0.84f, 0.94f, 1.0f, 1f);
                        l.intensity = 1.65f;
                        l.range = 6.0f;
                    }

                    var uld = l.GetComponent<UniversalAdditionalLightData>() ?? l.gameObject.AddComponent<UniversalAdditionalLightData>();
                    SetAdditionalLightShadowTier(uld, UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh);
                    uld.softShadowQuality = SoftShadowQuality.High;
                    EditorUtility.SetDirty(l);
                    EditorUtility.SetDirty(uld);
                }
            }

            // 4. 重建干净的博物馆光照与探针容器 Station_MuseumLighting（独立于 Cabin_Lights，完全不影响状态机）
            while (true)
            {
                var old = FindSceneRoot(scene, "Station_MuseumLighting");
                if (old == null) break;
                UnityEngine.Object.DestroyImmediate(old);
            }

            var root = new GameObject("Station_MuseumLighting");
            var interiorAccents = new GameObject("Interior_Accents");
            interiorAccents.transform.SetParent(root.transform, false);

            var exteriorAccents = new GameObject("Exterior_Accents");
            exteriorAccents.transform.SetParent(root.transform, false);

            // 4.0 展陈级内舱精细几何校正（修复破损飞控铭牌网格与节点舱侧门朝向）
            PolishInteriorGeometryFit(interior, interiorAccents.transform);

            // 4a. 舱内色温层次与展陈机柜重点补光
            // 生活起居舱：温暖 3000K 柔和居住补光（与核心大厅冷白形成鲜明视觉层次）
            CreatePointAccent(interiorAccents.transform, "Accent_Habitation_WarmFill",
                new Vector3(0f, 0.55f, 4.55f), new Color(1.0f, 0.84f, 0.64f), intensity: 1.05f, range: 5.4f, shadows: false);

            // 节点气闸舱：飞天宇航服展示架 + 气闸控制台博物馆级高对比聚光追光（拉满镀金面罩镜面反射）
            CreateSpotAccent(interiorAccents.transform, "Accent_Airlock_SuitShowcase",
                new Vector3(0.35f, 1.48f, 8.95f), new Vector3(-0.62f, -0.25f, 7.65f),
                new Color(0.95f, 0.97f, 1.0f), intensity: 3.6f, range: 6.5f, spotAngle: 56f, shadows: true);
            CreatePointAccent(interiorAccents.transform, "Accent_Airlock_VisorRim",
                new Vector3(-0.35f, 0.42f, 8.35f), new Color(1.0f, 0.92f, 0.78f), intensity: 1.15f, range: 3.5f, shadows: false);

            // 核心大厅能源工位：冷白+微琥珀对比重点照亮电池插槽与精密面板
            CreateSpotAccent(interiorAccents.transform, "Accent_PowerStation_Key",
                new Vector3(0.25f, 1.45f, 0.55f), new Vector3(1.45f, -0.35f, 0.55f),
                new Color(0.94f, 0.96f, 1.0f), intensity: 2.0f, range: 5.0f, spotAngle: 58f, shadows: true);

            // 核心大厅环控生保工位：冰蓝白光穿透电解制氧厚玻璃柱
            CreateSpotAccent(interiorAccents.transform, "Accent_LifeStation_Key",
                new Vector3(-0.20f, 1.45f, -2.85f), new Vector3(-1.40f, -0.40f, -2.90f),
                new Color(0.80f, 0.95f, 1.0f), intensity: 2.1f, range: 5.0f, spotAngle: 56f, shadows: true);

            // 穹顶微重力实验区：柔和深空地球漫反射蓝光（从穹顶大窗反打进舱内金属与地板）
            CreatePointAccent(interiorAccents.transform, "Accent_Cupola_EarthBounce",
                new Vector3(0f, -0.05f, -7.15f), new Color(0.28f, 0.62f, 1.0f), intensity: 1.35f, range: 5.8f, shadows: false);

            // 核心大厅下层甲板柔和反光补光（拉亮脚底防滑踏板金属质感，不发死黑）
            CreatePointAccent(interiorAccents.transform, "Accent_CoreFloor_Bounce",
                new Vector3(0f, -0.95f, -0.80f), new Color(0.72f, 0.84f, 0.98f), intensity: 0.65f, range: 6.5f, shadows: false);

            // 4b. 舱外 EVA 太空漫步：地球反照蓝光（Earthshine），让太空站与飞天服背阳面泛出电影级轨道湛蓝反光
            var earthBounceGo = new GameObject("Accent_Exterior_EarthshineDir");
            earthBounceGo.transform.SetParent(exteriorAccents.transform, false);
            earthBounceGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.25f, 0.72f, 0.64f).normalized, Vector3.up);
            var ebLight = earthBounceGo.AddComponent<Light>();
            ebLight.type = LightType.Directional;
            ebLight.color = new Color(0.30f, 0.64f, 1.0f, 1f);
            ebLight.intensity = 0.72f;
            ebLight.shadows = LightShadows.None;
            exteriorAccents.SetActive(false);

            // 5. 全舱 LightProbeGroup（覆盖 4 舱段地板、视线区、高空失重零件悬浮区）
            BuildCabinLightProbeGroup(root.transform);

            // 6. 5 枚 512 分辨率 ReflectionProbe（4 枚舱内 Box-Projected + 1 枚舱外轨道探针）
            var probesRoot = new GameObject("ReflectionProbes");
            probesRoot.transform.SetParent(root.transform, false);

            var rpNode   = CreateReflectionProbe(probesRoot.transform, "RP_NodeAirlock",       new Vector3(0f, 0.10f, 8.35f), new Vector3(4.2f, 3.8f, 4.8f), boxProj: true,  importance: 12, blendDist: 1.0f, intensity: 1.30f);
            var rpHab    = CreateReflectionProbe(probesRoot.transform, "RP_Habitation",        new Vector3(0f, 0.15f, 4.40f), new Vector3(4.4f, 3.8f, 5.4f), boxProj: true,  importance: 12, blendDist: 1.2f, intensity: 1.10f);
            var rpCore   = CreateReflectionProbe(probesRoot.transform, "RP_CoreLabHall",       new Vector3(0f, 0.15f, -1.25f), new Vector3(4.8f, 4.2f, 7.8f), boxProj: true, importance: 12, blendDist: 1.4f, intensity: 1.15f);
            var rpCupola = CreateReflectionProbe(probesRoot.transform, "RP_CupolaObservatory", new Vector3(0f, 0.10f, -6.30f), new Vector3(4.2f, 3.8f, 4.4f), boxProj: true, importance: 12, blendDist: 1.1f, intensity: 1.20f);
            var rpExt    = CreateReflectionProbe(probesRoot.transform, "RP_ExteriorOrbital",   new Vector3(0f, 4.20f, 4.50f), new Vector3(68f, 44f, 68f),   boxProj: false, importance: 1,  blendDist: 2.0f, intensity: 1.45f);

            var interiorProbes = new[] { rpNode, rpHab, rpCore, rpCupola };
            var allProbes = new[] { rpNode, rpHab, rpCore, rpCupola, rpExt };

            if (bakeProbes)
            {
                BakeAllReflectionProbes(interior, exterior, interiorAccents, exteriorAccents, interiorProbes, rpExt);
            }

            // 无论是否刚烘焙，都绑定已生成的 .exr 立方体贴图到 Custom 模式（零运行时重绘开销、跨场景持久化）
            foreach (var rp in allProbes)
            {
                string exrPath = $"{LightingAssetDir}/Cubemap_{rp.name}.exr";
                var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(exrPath);
                if (cubemap != null)
                {
                    rp.mode = ReflectionProbeMode.Custom;
                    rp.customBakedTexture = cubemap;
                    EditorUtility.SetDirty(rp);
                }
            }

            // 7. 挂载氛围协同控制器，并刷新所有遥测屏精确子网格正交基
            var atmo = root.AddComponent<StationLightingAtmosphere>();
            atmo.Bind(interior, exterior, interiorAccents, exteriorAccents);
            var screenDriver = UnityEngine.Object.FindObjectOfType<StationTelemetryScreenDriver>(true);
            if (screenDriver == null) screenDriver = root.AddComponent<StationTelemetryScreenDriver>();
            screenDriver.BakeScreenSlotsInEditor();
            EditorUtility.SetDirty(root);

            _ = isMainStation;
        }

        private static void PolishInteriorGeometryFit(GameObject interior, Transform interiorAccentsRoot)
        {
            if (interior == null) return;

            // 1) 恢复全舱单面正常深金属铭牌（避免任何过道拱门背面透出镜像反字）
            var stdDarkMetal = AssetDatabase.LoadAssetAtPath<Material>(ArtMaterialDir + "/Mat_Dark_Metal.mat");
            if (stdDarkMetal != null)
            {
                foreach (var r in interior.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0) continue;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] != null && mats[i].name.StartsWith("Mat_Label_DarkMetal_2Sided", StringComparison.Ordinal))
                        {
                            mats[i] = stdDarkMetal;
                            changed = true;
                        }
                    }
                    if (changed)
                    {
                        r.sharedMaterials = mats;
                        EditorUtility.SetDirty(r);
                    }
                }
            }

            // 1b) FlightCtrl_Label 在原 FBX 中被过度减面（仅 396 面且缺失字横与侧壁），隐藏其破损网格，
            //     并在面板前 6mm 生成高精度单面 SDF 3D TextMeshPro 铭牌 "TIANHE FLIGHT CONTROL"
            ReplaceLabelWithCrispTMP(
                interior.transform,
                interiorAccentsRoot,
                origName: "FlightCtrl_Label",
                tmpName: "FlightCtrl_Label_CrispTMP",
                text: "TIANHE FLIGHT CONTROL",
                worldPos: new Vector3(-1.763f, 0.25f, 0.35f),
                worldRot: Quaternion.LookRotation(Vector3.left, Vector3.up),
                fontSize: 0.62f,
                charSpacing: 6f,
                boxSize: new Vector2(1.10f, 0.14f),
                textColor: new Color(0.08f, 0.10f, 0.13f, 1f));

            // 1c) Trans_ToLabLabel（起居舱望向核心大厅的过道门眉铭牌）：Trans_HeaderBeam 占据 z∈[2.29, 2.41]，
            //     在 +Z 前表面 z=2.417 生成单面正读 SDF 铭牌 "CORE LAB HALL · POWER · ECLSS · CUPOLA"
            ReplaceLabelWithCrispTMP(
                interior.transform,
                interiorAccentsRoot,
                origName: "Trans_ToLabLabel",
                tmpName: "Trans_ToLabLabel_CrispTMP",
                text: "CORE LAB HALL  ·  POWER  ·  ECLSS  ·  CUPOLA",
                worldPos: new Vector3(0.0f, 1.56f, 2.417f),
                // TMP 正面朝 -forward：LookRotation(back, up) 使正面朝 +Z（面对起居舱），right = -X（从左到右正读）
                worldRot: Quaternion.LookRotation(Vector3.back, Vector3.up),
                fontSize: 0.44f,
                charSpacing: 5f,
                boxSize: new Vector2(1.44f, 0.14f),
                textColor: new Color(0.07f, 0.09f, 0.12f, 1f));

            // 1d) Exercise_Label 原 FBX 网格减面且压在黑色竖向结构肋上，替换为贴于健身屏正上方的高清 SDF 铭牌（完全避开右侧黑肋）
            ReplaceLabelWithCrispTMP(
                interior.transform,
                interiorAccentsRoot,
                origName: "Exercise_Label",
                tmpName: "Exercise_Label_CrispTMP",
                text: "ZERO-G FITNESS",
                worldPos: new Vector3(-1.486f, 0.44f, 2.95f),
                worldRot: Quaternion.LookRotation(Vector3.left, Vector3.up),
                fontSize: 0.33f,
                charSpacing: 3.5f,
                boxSize: new Vector2(0.36f, 0.09f),
                textColor: new Color(0.04f, 0.05f, 0.07f, 1f));

            // 2) 修正节点舱左右侧向对接口（问天/梦天侧门）在原 FBX 中朝外翻转且直径超出平直侧壁的问题：
            //    以 WheelHub（或渲染包围盒中心）检测真实朝向，翻转 180° 使门板/视窗/螺栓/警示环/蓝手轮朝向舱内，
            //    并将法兰缩至 1.16m、居中贴合平直侧壁（x = ∓1.625m）彻底消除斜角穿模与壁面渗入
            FixNodeSideAirlockHatch(interior.transform, "Airlock_StarboardMengtian", wallX: -1.625f, inwardSignX: +1f);
            FixNodeSideAirlockHatch(interior.transform, "Airlock_PortWentian", wallX: +1.625f, inwardSignX: -1f);

            // 3) 细节铭牌避让与穹顶平板转向（消除文字被蓝扶手遮挡，并让穹顶平板遥测屏正对宇航员）
            var cargoLabel = FindDescendantByName(interior.transform, "PayloadBay_Label");
            if (cargoLabel != null)
            {
                Vector3 p = cargoLabel.position;
                p.y = 0.56f;
                cargoLabel.position = p;
                EditorUtility.SetDirty(cargoLabel);
            }

            var cupolaPortalLabel = FindDescendantByName(interior.transform, "PortalLabel_ToCupola");
            if (cupolaPortalLabel != null)
            {
                Vector3 p = cupolaPortalLabel.position;
                p.y = 1.79f;
                cupolaPortalLabel.position = p;
                EditorUtility.SetDirty(cupolaPortalLabel);
            }

            var tablet = FindDescendantByName(interior.transform, "CrewTablet_Assembly");
            if (tablet != null)
            {
                var scr = FindDescendantByName(tablet, "CrewTablet_Screen");
                var body = FindDescendantByName(tablet, "CrewTablet_Body");
                if (scr != null && body != null && scr.position.z < body.position.z)
                {
                    tablet.Rotate(Vector3.up, 180f, Space.World);
                    EditorUtility.SetDirty(tablet);
                }
            }
        }

        private static void ReplaceLabelWithCrispTMP(
            Transform interiorRoot,
            Transform interiorAccentsRoot,
            string origName,
            string tmpName,
            string text,
            Vector3 worldPos,
            Quaternion worldRot,
            float fontSize,
            float charSpacing,
            Vector2 boxSize,
            Color textColor)
        {
            var orig = FindDescendantByName(interiorRoot, origName);
            if (orig != null)
            {
                var origMr = orig.GetComponent<Renderer>();
                if (origMr != null)
                {
                    origMr.enabled = false;
                    EditorUtility.SetDirty(origMr);
                }
            }

            if (interiorAccentsRoot == null) return;

            var tmpGo = new GameObject(tmpName);
            tmpGo.transform.SetParent(interiorAccentsRoot, false);
            tmpGo.transform.position = worldPos;
            tmpGo.transform.rotation = worldRot;
            tmpGo.transform.localScale = Vector3.one;

            var tmp = tmpGo.AddComponent<TextMeshPro>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.characterSpacing = charSpacing;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = textColor;
            tmp.rectTransform.sizeDelta = boxSize;
            EditorUtility.SetDirty(tmpGo);
        }

        private static Material EnsureTwoSidedDarkLabelMaterial()
        {
            const string path = "Assets/_Project/Integration/Materials/Mat_Label_DarkMetal_2Sided.mat";
            var src = AssetDatabase.LoadAssetAtPath<Material>(ArtMaterialDir + "/Mat_Dark_Metal.mat");
            if (src == null) return null;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(src);
                mat.name = "Mat_Label_DarkMetal_2Sided";
                mat.SetFloat("_Cull", 0f);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(src);
                mat.SetFloat("_Cull", 0f);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static void FixNodeSideAirlockHatch(Transform interiorRoot, string hatchName, float wallX, float inwardSignX)
        {
            var hatch = FindDescendantByName(interiorRoot, hatchName);
            if (hatch == null) return;

            var wheelHub = FindDescendantByName(hatch, hatchName + "_WheelHub");
            var collar = FindDescendantByName(hatch, hatchName + "_Collar");
            if (wheelHub != null && collar != null)
            {
                var whR = wheelHub.GetComponent<Renderer>();
                var colR = collar.GetComponent<Renderer>();
                float wheelX = whR != null ? whR.bounds.center.x : wheelHub.position.x;
                float collarX = colR != null ? colR.bounds.center.x : collar.position.x;
                float dir = (wheelX - collarX) * inwardSignX;
                if (dir < 0f)
                {
                    hatch.Rotate(Vector3.up, 180f, Space.World);
                }
            }

            if (collar != null)
            {
                var r = collar.GetComponent<Renderer>();
                if (r != null && r.bounds.size.y > 1.22f)
                {
                    float factor = 1.16f / r.bounds.size.y;
                    hatch.localScale *= factor;
                }
            }

            Vector3 hp = hatch.position;
            hp.x = wallX;
            hp.y = 0.02f;
            hatch.position = hp;
            EditorUtility.SetDirty(hatch);
        }

        private static Transform FindDescendantByName(Transform root, string exactName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == exactName) return t;
            }
            return null;
        }

        private static void BakeAllReflectionProbes(
            GameObject interior,
            GameObject exterior,
            GameObject interiorAccents,
            GameObject exteriorAccents,
            ReflectionProbe[] interiorProbes,
            ReflectionProbe exteriorProbe)
        {
            bool savedInt = interior != null && interior.activeSelf;
            bool savedExt = exterior != null && exterior.activeSelf;

            // 关键：Lightmapping.BakeReflectionProbe(Baked) 仅渲染带 StaticEditorFlags.ReflectionProbeStatic 的物体！
            // 临时为内外舱所有网格开启 ReflectionProbeStatic 以捕获真实白色舱壁/灯光/地球，烘焙完毕后严格还原。
            var savedStaticFlags = new Dictionary<GameObject, StaticEditorFlags>();
            void MarkHierarchyProbeStatic(GameObject rootGo)
            {
                if (rootGo == null) return;
                foreach (var tr in rootGo.GetComponentsInChildren<Transform>(true))
                {
                    if (tr == null) continue;
                    var go = tr.gameObject;
                    if (!savedStaticFlags.ContainsKey(go))
                    {
                        var orig = GameObjectUtility.GetStaticEditorFlags(go);
                        savedStaticFlags[go] = orig;
                        GameObjectUtility.SetStaticEditorFlags(go, orig | StaticEditorFlags.ReflectionProbeStatic);
                    }
                }
            }

            try
            {
                MarkHierarchyProbeStatic(interior);
                MarkHierarchyProbeStatic(exterior);

                // 确保 FBX 的 Mesh 可读（便于遥测屏计算精确子网格正交基）
                // A. 烘焙 4 枚舱内 Box-Projected 反射探针（Interior 激活、Exterior 隐藏）
                if (interior != null) interior.SetActive(true);
                if (exterior != null) exterior.SetActive(false);
                if (interiorAccents != null) interiorAccents.SetActive(true);
                if (exteriorAccents != null) exteriorAccents.SetActive(false);

                foreach (var rp in interiorProbes)
                {
                    string exrPath = $"{LightingAssetDir}/Cubemap_{rp.name}.exr";
                    rp.mode = ReflectionProbeMode.Baked;
                    bool ok = Lightmapping.BakeReflectionProbe(rp, exrPath);
                    Debug.Log($"[MuseumVisualUpgrader] 烘焙舱内反射探针 {rp.name} -> {(ok ? "OK" : "FAIL")} ({exrPath})");
                }

                // B. 烘焙 1 枚舱外轨道全景反射探针（Exterior 激活、Interior 隐藏）
                if (interior != null) interior.SetActive(false);
                if (exterior != null) exterior.SetActive(true);
                if (interiorAccents != null) interiorAccents.SetActive(false);
                if (exteriorAccents != null) exteriorAccents.SetActive(true);

                string extPath = $"{LightingAssetDir}/Cubemap_{exteriorProbe.name}.exr";
                exteriorProbe.mode = ReflectionProbeMode.Baked;
                bool extOk = Lightmapping.BakeReflectionProbe(exteriorProbe, extPath);
                Debug.Log($"[MuseumVisualUpgrader] 烘焙舱外轨道反射探针 {exteriorProbe.name} -> {(extOk ? "OK" : "FAIL")} ({extPath})");
            }
            finally
            {
                foreach (var kv in savedStaticFlags)
                {
                    if (kv.Key != null) GameObjectUtility.SetStaticEditorFlags(kv.Key, kv.Value);
                }
                if (interior != null) interior.SetActive(savedInt);
                if (exterior != null) exterior.SetActive(savedExt);
                if (interiorAccents != null) interiorAccents.SetActive(!savedExt);
                if (exteriorAccents != null) exteriorAccents.SetActive(savedExt);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static ReflectionProbe CreateReflectionProbe(
            Transform parent, string name, Vector3 pos, Vector3 boxSize,
            bool boxProj, int importance, float blendDist, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.resolution = 512;
            rp.hdr = true;
            rp.boxProjection = boxProj;
            rp.size = boxSize;
            rp.center = Vector3.zero;
            rp.importance = importance;
            rp.blendDistance = blendDist;
            rp.intensity = intensity;
            rp.nearClipPlane = 0.15f;
            rp.farClipPlane = 450f;
            rp.clearFlags = ReflectionProbeClearFlags.Skybox;
            rp.cullingMask = ~0;
            return rp;
        }

        private static void BuildCabinLightProbeGroup(Transform parent)
        {
            var go = new GameObject("Cabin_LightProbes");
            go.transform.SetParent(parent, false);
            var lpg = go.AddComponent<LightProbeGroup>();

            var pts = new List<Vector3>();
            float[] zSlices = { -7.2f, -5.8f, -4.2f, -2.6f, -1.0f, 0.6f, 2.2f, 4.0f, 5.8f, 7.6f, 9.1f };
            float[] yLevels = { -1.15f, 0.05f, 1.15f };

            foreach (float z in zSlices)
            {
                bool wide = z >= -5.0f && z <= 1.5f;
                float xSpan = wide ? 1.18f : 0.86f;
                float[] xCols = { -xSpan, 0f, xSpan };
                foreach (float y in yLevels)
                {
                    foreach (float x in xCols)
                    {
                        pts.Add(new Vector3(x, y, z));
                    }
                }
            }

            lpg.probePositions = pts.ToArray();
            EditorUtility.SetDirty(lpg);
        }

        private static Light CreatePointAccent(
            Transform parent, string name, Vector3 pos, Color color, float intensity, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.65f;
            l.shadowBias = 0.04f;
            l.shadowNormalBias = 0.25f;

            var uld = go.AddComponent<UniversalAdditionalLightData>();
            SetAdditionalLightShadowTier(uld, UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium);
            uld.softShadowQuality = SoftShadowQuality.High;
            return l;
        }

        private static Light CreateSpotAccent(
            Transform parent, string name, Vector3 pos, Vector3 lookAt, Color color,
            float intensity, float range, float spotAngle, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);

            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * 0.55f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.68f;
            l.shadowBias = 0.03f;
            l.shadowNormalBias = 0.22f;
            l.shadowNearPlane = 0.15f;

            var uld = go.AddComponent<UniversalAdditionalLightData>();
            SetAdditionalLightShadowTier(uld, UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh);
            uld.softShadowQuality = SoftShadowQuality.High;
            return l;
        }

        private static void SetAdditionalLightShadowTier(UniversalAdditionalLightData uld, int tier)
        {
            if (uld == null) return;
            var so = new SerializedObject(uld);
            var p = so.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (p != null)
            {
                p.intValue = tier;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // ------------------------------------------------------------------
        // SerializedObject 辅助
        // ------------------------------------------------------------------

        private static void SetInt(SerializedObject so, string name, int val)
        {
            var p = so.FindProperty(name);
            if (p != null)
            {
                if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = val != 0;
                else p.intValue = val;
            }
        }

        private static void SetFloat(SerializedObject so, string name, float val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = val;
        }

        private static void SetVector3(SerializedObject so, string name, Vector3 val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.vector3Value = val;
        }

        private static void SetRelEnum(SerializedProperty parent, string relName, int val)
        {
            var p = parent.FindPropertyRelative(relName);
            if (p != null) p.intValue = val;
        }

        private static void SetRelBool(SerializedProperty parent, string relName, bool val)
        {
            var p = parent.FindPropertyRelative(relName);
            if (p != null) p.boolValue = val;
        }

        private static void SetRelFloat(SerializedProperty parent, string relName, float val)
        {
            var p = parent.FindPropertyRelative(relName);
            if (p != null) p.floatValue = val;
        }

        private static GameObject FindSceneRoot(Scene scene, string name)
        {
            if (!scene.IsValid()) return null;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name == name) return roots[i];
            }
            return null;
        }
    }
}
