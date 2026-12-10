using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 成员 D 的 Pico Neo 3 真机构建配置器（Prompt D-3）。
    /// 只改与本机打包强相关的 PlayerSettings / URP 资产，改动前后都会写进 Docs/Pico_构建配置报告.md，
    /// 方便全组核对与回退。不会切换当前 Build Target（避免把 B/C 的 PC 调试环境重新导入一遍）。
    /// </summary>
    public static class PicoBuildConfigurator
    {
        const string UrpAssetPath = "Assets/Settings/URP-PipelineAsset.asset";
        const string ReportPath = "Docs/Pico_构建配置报告.md";
        const string ProjectVersionPath = "ProjectSettings/ProjectSettings.asset";

        [MenuItem("Tools/Member D/② 应用 PICO 真机 Android 配置", false, 2)]
        public static void Apply()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Pico Neo 3 真机构建配置报告（成员 D 自动生成）");
            sb.AppendLine();
            sb.AppendLine($"> 生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}　｜　操作：应用 PICO 配置");
            sb.AppendLine("> 本文件由 `Tools → Member D → ② 应用 PICO 真机 Android 配置` 生成，可重复执行。");
            sb.AppendLine();
            sb.AppendLine("## 1. PlayerSettings（Android 打包必需）");
            sb.AppendLine();
            sb.AppendLine("| 配置项 | 修改前 | 修改后 | 说明 |");
            sb.AppendLine("| --- | --- | --- | --- |");

            // --- 颜色空间 ---
            string colorSpaceBefore = PlayerSettings.colorSpace.ToString();
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
            }
            sb.AppendLine($"| 颜色空间 Color Space | {colorSpaceBefore} | {PlayerSettings.colorSpace} | VR / URP 必须是 Linear，Gamma 会导致 Pico 上颜色发灰、光照错误 |");

            // --- 脚本后端 ---
            string backendBefore = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            sb.AppendLine($"| Android 脚本后端 | {backendBefore} | {PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)} | ARM64 只支持 IL2CPP |");

            // --- CPU 架构 ---
            string archBefore = PlayerSettings.Android.targetArchitectures.ToString();
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            sb.AppendLine($"| Android CPU 架构 | {archBefore} | {PlayerSettings.Android.targetArchitectures} | Pico Neo 3 为 ARM64，禁止勾 ARMv7 |");

            // --- SDK 版本 ---
            string minBefore = PlayerSettings.Android.minSdkVersion.ToString();
            string targetBefore = PlayerSettings.Android.targetSdkVersion.ToString();
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;   // Android 10
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)33; // 本机已装 platform-33
            sb.AppendLine($"| minSdkVersion | {minBefore} | {PlayerSettings.Android.minSdkVersion} | Pico Neo 3 系统为 Android 10（API 29） |");
            sb.AppendLine($"| targetSdkVersion | {targetBefore} | {PlayerSettings.Android.targetSdkVersion} | 与已安装的 platform-33 对齐 |");

            // --- 图形 API ---
            string apiBefore = string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android));
            if (apiBefore.Length == 0) apiBefore = "(默认)";
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            string apiAfter = string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android));
            sb.AppendLine($"| 图形 API | {apiBefore} | {apiAfter} | Vulkan 优先、GLES3 兜底；Vulkan 异常时可在 Player Settings 里把 GLES3 拖到最上面回退 |");

            // --- 纹理压缩 ---
            // 注意：EditorUserBuildSettings.androidBuildSubtarget 存在 Library/ 里，属于本机设置，
            // 干净 clone 读到的仍是 Generic。真正能进仓库的是 PlayerSettings 的
            // m_BuildTargetDefaultTextureCompressionFormat，所以这里必须走 PlayerSettings。
            string compressionBefore = ReadTextureCompressionYaml();
            ApplyTextureCompressionAstc();
            string compressionAfter = ReadTextureCompressionYaml();
            sb.AppendLine($"| 纹理压缩 | {compressionBefore} | {compressionAfter} | 写入 ProjectSettings.asset，克隆后依然生效；ASTC 是 Pico 一体机唯一推荐格式（ETC2 会糊） |");

            sb.AppendLine();

            // --- URP 资产 ---
            var urp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(UrpAssetPath);
            sb.AppendLine("## 2. URP 管线资产（Assets/Settings/URP-PipelineAsset.asset）");
            sb.AppendLine();

            if (urp == null)
            {
                sb.AppendLine("> ⚠ 未能在 " + UrpAssetPath + " 找到 URP 资产，请手动核对。");
            }
            else
            {
                int msaaBefore = urp.msaaSampleCount;
                bool hdrBefore = urp.supportsHDR;
                float shadowBefore = urp.shadowDistance;
                int shadowResBefore = urp.mainLightShadowmapResolution;

                urp.msaaSampleCount = 4;
                // HDR 必须保留：主场景 Volume Profile 里挂了 Bloom + Tonemapping，
                // 关掉 HDR 后 Bloom 的阈值超过 1 就取不到，发光材质会整片失效。
                urp.supportsHDR = true;
                urp.shadowDistance = 25f;
                urp.renderScale = 1f;
                urp.supportsCameraDepthTexture = false;
                urp.supportsCameraOpaqueTexture = false;

                // mainLightShadowmapResolution 只有 getter，需要走序列化属性
                var urpSo = new SerializedObject(urp);
                var shadowResProp = urpSo.FindProperty("m_MainLightShadowmapResolution");
                if (shadowResProp != null)
                {
                    shadowResProp.intValue = 1024;
                    urpSo.ApplyModifiedPropertiesWithoutUndo();
                }

                EditorUtility.SetDirty(urp);
                AssetDatabase.SaveAssets();

                sb.AppendLine("| 配置项 | 修改前 | 修改后 | 说明 |");
                sb.AppendLine("| --- | --- | --- | --- |");
                sb.AppendLine($"| MSAA | {msaaBefore}x | {urp.msaaSampleCount}x | VR 双眼必须开 4x，否则舱内边缘全是锯齿 |");
                sb.AppendLine($"| HDR | {hdrBefore} | {urp.supportsHDR} | **必须开启**：主场景 Volume Profile 用了 Bloom + Tonemapping，关 HDR 会让 Mat_Glow_* 发光材质整片失效 |");
                sb.AppendLine($"| 阴影距离 Shadow Distance | {shadowBefore} | {urp.shadowDistance} | 舱内 25 米足够，50 米白烧 GPU |");
                sb.AppendLine($"| 主光阴影贴图 | {shadowResBefore} | {urp.mainLightShadowmapResolution} | 1024 对一体机够用 |");
                sb.AppendLine("| Render Scale | - | 1 | 保持 1，靠 FFR/纹理缩放调性能 |");
                sb.AppendLine("| 深度图 / 不透明图 | - | 关闭 | 本项目不用需要深度/不透明图的后处理，关掉省 2 次全屏 RT |");
                sb.AppendLine();
                sb.AppendLine("> 说明：以上为 D 的性能基线。若最终画质评审要求更高，可把 MSAA 与阴影距离改回，但真机帧率会掉。");
            }

            sb.AppendLine();
            sb.AppendLine("## 3. PICO 编辑器接线（打包前必须存在）");
            sb.AppendLine();
            sb.Append(EnsurePicoEditorWiring());

            sb.AppendLine();
            sb.AppendLine("## 4. XR 与 PICO SDK 核对（自动只读检查）");
            sb.AppendLine();
            sb.Append(CheckXrAndPico());

            sb.AppendLine();
            sb.AppendLine("## 5. 尚未完成、需要人工补充的项");
            sb.AppendLine();
            sb.AppendLine("1. **PICO Unity Integration SDK**：本机已解压到 `Packages/com.unity.xr.picoxr`（2.5.3）与 `Packages/com.unity.pico.livepreview`（1.0.5）。"
                + "注意 `.gitignore` 刻意屏蔽了这两个目录（离线包分发），所以**其他成员 clone 后必须自己把同一个压缩包解压到 `Packages/`**，否则 PICO 脚本仍是空引用、真机会黑屏。");
            sb.AppendLine("2. **Pico 开发者账号 + 设备开发者模式**：真机安装 APK 需要在 Pico 设备上开启「开发者模式」并用 USB 授权。");
            sb.AppendLine("3. **72 Hz 档位**：刷新率在 Pico 设备端「设置 → 显示」或 PXR_Manager 中锁定；Unity 侧由 `StationPerformanceSettings` 把 targetFrameRate 设为 72。");
            sb.AppendLine("4. **打包**：`File → Build Settings → Android → Switch Platform → Build`（勾 Development Build 先跑一遍）。APK 体积大，禁止直接 Commit（`.gitignore` 已屏蔽），走 GitHub Releases 上传。");
            sb.AppendLine();
            sb.AppendLine("## 6. 一键回退");
            sb.AppendLine();
            sb.AppendLine("本报告涉及的两个文件都在 Git 里：`ProjectSettings/ProjectSettings.asset`、`Assets/Settings/URP-PipelineAsset.asset`。");
            sb.AppendLine("如需回退，在 GitHub Desktop 里对这两个文件右键 `Discard Changes...` 即可。");
            sb.AppendLine();

            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
            File.WriteAllText(ReportPath, sb.ToString(), new UTF8Encoding(false));

            Debug.Log("[PicoBuildConfigurator] PICO 配置已应用，报告已写入 " + ReportPath);
        }

        [MenuItem("Tools/Member D/③ 只读核对 PICO 配置", false, 3)]
        public static void VerifyOnly()
        {
            Debug.Log("[PicoBuildConfigurator] 当前配置核对结果：\n" + CheckXrAndPico());
        }

        public static void ApplyBatch()
        {
            Apply();
            EditorApplication.Exit(0);
        }

        public static void VerifyBatch()
        {
            VerifyOnly();
            EditorApplication.Exit(0);
        }

        /// <summary>临时诊断：列出 PlayerSettings 里所有与纹理压缩相关的 API 与枚举值。</summary>
        public static void ProbeApiBatch()
        {
            var sb = new StringBuilder();

            foreach (var m in typeof(PlayerSettings).GetMethods(
                         System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (m.Name.IndexOf("Compression", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var ps = System.Array.ConvertAll(m.GetParameters(), p => p.ParameterType.Name + " " + p.Name);
                sb.AppendLine($"  {m.Name}({string.Join(", ", ps)})");
            }

            var fmtType = System.Type.GetType("UnityEditor.TextureCompressionFormat, UnityEditor");
            if (fmtType != null)
            {
                sb.AppendLine("TextureCompressionFormat 枚举值：" + string.Join(", ", System.Enum.GetNames(fmtType)));
            }
            else
            {
                sb.AppendLine("找不到 UnityEditor.TextureCompressionFormat");
            }

            Debug.Log("[ProbeApi]\n" + sb);
            File.WriteAllText("Docs/_api_probe.txt", sb.ToString(), new UTF8Encoding(false));
            EditorApplication.Exit(0);
        }

        /// <summary>
        /// PICO SDK 的构建期代码靠 EditorBuildSettings 里的配置对象取设置：
        ///   PXR_XmlTools.GetSettings() -> EditorBuildSettings.TryGetConfigObject("Unity.XR.PXR.Settings")
        /// 本工程是用 SDK 导入前的老基线建的，从来没注册过这个键，于是 GetSettings() 返回 null，
        /// 打包时会 NRE，并且 AndroidManifest 里的 pvr.app.type=vr 等 meta-data 全部写不进去 —— 真机不进入 VR 模式。
        /// 这里把配置对象补注册，并补齐 Platform 设置资产，避免 PlatformPreprocessor 也 NRE。
        /// </summary>
        static string EnsurePicoEditorWiring()
        {
            var sb = new StringBuilder();

            // 1) 注册 XR 设置配置对象
            const string picoSettingsPath = "Assets/XR/Settings/PXR_Settings.asset";
            var picoSettings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(picoSettingsPath);

            if (picoSettings == null)
            {
                sb.AppendLine($"- **`Unity.XR.PXR.Settings` 配置对象**：⚠ 找不到 `{picoSettingsPath}`，无法注册。");
            }
            else
            {
                EditorBuildSettings.TryGetConfigObject("Unity.XR.PXR.Settings", out ScriptableObject existing);
                if (existing == null)
                {
                    EditorBuildSettings.AddConfigObject("Unity.XR.PXR.Settings", picoSettings, true);
                    sb.AppendLine("- **`Unity.XR.PXR.Settings` 配置对象**：✅ 本次已注册（此前缺失，导致打包 NRE 且 manifest 写不进 VR 标记）");
                    Debug.Log("[PicoBuildConfigurator] 已注册 Unity.XR.PXR.Settings 配置对象");
                }
                else
                {
                    sb.AppendLine($"- **`Unity.XR.PXR.Settings` 配置对象**：✅ 已存在（{AssetDatabase.GetAssetPath(existing)}）");
                }
            }

            // 2) Platform 设置资产（缺了会让 PlatformPreprocessor 抛 NRE；本项目不用 Pico 平台服务，appID 留空即可）
            const string platformSettingPath = "Assets/Resources/PXR_PlatformSetting.asset";
            if (!File.Exists(platformSettingPath))
            {
                var platformType = System.Type.GetType("Unity.XR.PXR.PXR_PlatformSetting, Unity.XR.PICO");
                if (platformType == null)
                {
                    sb.AppendLine("- **`PXR_PlatformSetting`**：⚠ 找不到该类型，跳过。");
                }
                else
                {
                    var asset = ScriptableObject.CreateInstance(platformType);
                    if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                        AssetDatabase.CreateFolder("Assets", "Resources");

                    AssetDatabase.CreateAsset(asset, platformSettingPath);
                    AssetDatabase.SaveAssets();
                    sb.AppendLine($"- **`PXR_PlatformSetting`**：✅ 本次已创建 `{platformSettingPath}`（appID 留空：本项目不用 Pico 平台社交/排行榜服务）");
                }
            }
            else
            {
                sb.AppendLine($"- **`PXR_PlatformSetting`**：✅ 已存在（`{platformSettingPath}`）");
            }

            return sb.ToString();
        }

        /// <summary>只读取、不改动，核对 XR Loader 与 PICO SDK 是否到位。</summary>
        static string CheckXrAndPico()
        {
            var sb = new StringBuilder();

            // Multiview：必须读 PICO 自己的立体渲染设置。
            // Android 的 mobileMTRendering 是 Unity 侧的另一回事，读它会把 MultiPass 误报成 Multiview。
            sb.AppendLine("- **Multiview（单通道立体渲染）**：" + ReadPicoStereoMode());

            // Android XR Loader 指向的脚本是否还存在（PICO SDK 是否已导入）
            string loaderAsset = "Assets/XR/Loaders/PXR_Loader.asset";
            if (File.Exists(loaderAsset))
            {
                string yaml = File.ReadAllText(loaderAsset);
                var guidMatch = Regex.Match(yaml, @"m_Script:\s*\{fileID:\s*11500000,\s*guid:\s*([0-9a-f]+)");
                string scriptPath = guidMatch.Success ? AssetDatabase.GUIDToAssetPath(guidMatch.Groups[1].Value) : string.Empty;

                if (string.IsNullOrEmpty(scriptPath))
                {
                    sb.AppendLine("- **PICO Unity Integration SDK**：❌ 未导入 —— `Assets/XR/Loaders/PXR_Loader.asset` 引用的 PICO 脚本已丢失（guid 无对应文件）。");
                    sb.AppendLine("  - 影响：Android 平台勾选 PICO 后无法初始化 XR，真机会黑屏；打包前必须先导入 SDK 2.5.3+。");
                    sb.AppendLine("  - 处理：导入 PICO SDK 后重新勾选 `XR Plug-in Management → Android → PICO`，让 Unity 重新生成 Loader。");
                }
                else
                {
                    sb.AppendLine($"- **PICO Unity Integration SDK**：✅ 已导入（Loader 脚本：`{scriptPath}`）");
                }
            }
            else
            {
                sb.AppendLine("- **PICO Unity Integration SDK**：⚠ 仓库中找不到 `Assets/XR/Loaders/PXR_Loader.asset`，无从判断。");
            }

            bool hasPicoPackage = File.Exists("Packages/manifest.json") &&
                                  File.ReadAllText("Packages/manifest.json").IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0;
            sb.AppendLine($"- **manifest.json 中的 PICO 包依赖**：{(hasPicoPackage ? "✅ 已声明" : "❌ 未声明（PICO 以离线包分发，导入后会写入 Packages/packages-lock.json）")}");

            // 构建场景列表
            var scenes = EditorBuildSettings.scenes;
            if (scenes == null || scenes.Length == 0)
            {
                sb.AppendLine("- **构建场景列表**：❌ 为空 —— 直接 Build 会打出空包。请把 `Assets/_Project/Scenes/MainStation.unity` 加入 Scenes In Build。");
            }
            else
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var s in scenes) names.Add((s.enabled ? "✓ " : "✗ ") + s.path);
                sb.AppendLine($"- **构建场景列表**：✅ {string.Join("；", names)}");
            }

            // 已知踩坑：GameDevHQ 目录与 Challenge 类名冲突
            bool hasGameDevHq = Directory.Exists("Assets/GameDevHQ");
            sb.AppendLine($"- **GameDevHQ 目录位置**：{(hasGameDevHq ? "⚠ 存在 Assets/GameDevHQ，Android 打包前请移动到 Assets/Editor/" : "✅ 未发现（不会触发 Android 打包报错）")}");

            bool hasPicoMessageQueue = Directory.GetFiles("Assets", "MessageQueue.cs", SearchOption.AllDirectories).Length > 0 ||
                                       Directory.GetFiles("Packages", "MessageQueue.cs", SearchOption.AllDirectories).Length > 0;
            sb.AppendLine($"- **MessageQueue.cs / Challenge 命名冲突**：{(hasPicoMessageQueue ? "⚠ 发现 MessageQueue.cs，若报 `Challenge` 二义性请显式写 `Pico.Platform.Models.Challenge`" : "✅ 当前工程没有该文件，暂不会冲突")}");

            return sb.ToString();
        }

        /// <summary>PICO 的立体渲染设置资产（由 PICO SDK 生成，跟随仓库）。</summary>
        const string PicoSettingsAsset = "Assets/XR/Settings/PXR_Settings.asset";

        /// <summary>
        /// 读 PICO 设置里的 stereoRenderingModeAndroid，而不是 Unity 的 mobileMTRendering。
        /// 0 = MultiPass，1 = Multiview，2 = Multiview Preview（PXR_StereoRenderingMode）。
        /// </summary>
        static string ReadPicoStereoMode()
        {
            if (!File.Exists(PicoSettingsAsset))
            {
                return "⚠ 找不到 `" + PicoSettingsAsset + "`，无法判断（PICO SDK 可能未导入）";
            }

            string yaml = File.ReadAllText(PicoSettingsAsset);
            var m = Regex.Match(yaml, @"stereoRenderingModeAndroid:\s*(-?\d+)");
            if (!m.Success)
            {
                return "⚠ `PXR_Settings` 中不存在 stereoRenderingModeAndroid 字段，按 PICO 默认值 MultiPass 处理";
            }

            int mode = int.Parse(m.Groups[1].Value);
            switch (mode)
            {
                case 1:
                    return "✅ 已开启（stereoRenderingModeAndroid = 1，Multiview）";
                case 2:
                    return "✅ 已开启（stereoRenderingModeAndroid = 2，Multiview Preview）";
                default:
                    return $"❌ 未开启（stereoRenderingModeAndroid = {mode}，MultiPass）—— 双眼会各渲染一遍，帧率直接腰斩；"
                         + "请在 `Project Settings → XR Plug-in Management → PICO` 把 Stereo Rendering Mode 改成 Multiview";
            }
        }

        /// <summary>
        /// 把 Android 纹理压缩设为 ASTC，直接写 ProjectSettings.asset（可入仓库、克隆后仍生效）。
        /// 走 SerializedObject 而不是 EditorUserBuildSettings：后者存在 Library/ 里，属于本机设置。
        /// 同时按 enumNames 反查 ASTC 的索引，避免不同 Unity 版本枚举顺序变化。
        /// </summary>
        static bool ApplyTextureCompressionAstc()
        {
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (assets == null || assets.Length == 0)
                {
                    Debug.LogWarning("[PicoBuildConfigurator] 读不到 ProjectSettings.asset，跳过纹理压缩设置。");
                    return false;
                }

                var so = new SerializedObject(assets[0]);
                var arr = so.FindProperty("m_BuildTargetDefaultTextureCompressionFormat");
                if (arr == null)
                {
                    Debug.LogWarning("[PicoBuildConfigurator] 当前 Unity 版本没有 m_BuildTargetDefaultTextureCompressionFormat 字段。");
                    return false;
                }

                arr.arraySize = 1;
                var entry = arr.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("m_BuildTarget").stringValue = "Android";

                var fmt = entry.FindPropertyRelative("m_Format");
                if (fmt == null)
                {
                    Debug.LogWarning("[PicoBuildConfigurator] 找不到 m_Format 字段。");
                    return false;
                }

                // UnityEditor.TextureCompressionFormat = { Unknown, ETC, ETC2, ASTC, PVRTC, DXTC, BPTC, DXTC_RGTC }
                int astcValue = 3;
                var fmtType = System.Type.GetType("UnityEditor.TextureCompressionFormat, UnityEditor");
                if (fmtType != null && System.Enum.IsDefined(fmtType, "ASTC"))
                {
                    astcValue = System.Convert.ToInt32(System.Enum.Parse(fmtType, "ASTC"));
                }

                fmt.intValue = astcValue;
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();

                Debug.Log($"[PicoBuildConfigurator] Android 纹理压缩已设为 ASTC（枚举值 {astcValue}）");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PicoBuildConfigurator] 设置 ASTC 失败：" + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 读取当前 Android 纹理压缩配置。走 SerializedObject 读内存态，
        /// 避免 SerializedObject 刚改完、文件还没落盘时读到旧值（会把 ASTC 报成 Generic）。
        /// </summary>
        static string ReadTextureCompressionYaml()
        {
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (assets == null || assets.Length == 0) return "(读不到 ProjectSettings.asset)";

                var so = new SerializedObject(assets[0]);
                var arr = so.FindProperty("m_BuildTargetDefaultTextureCompressionFormat");
                if (arr == null || arr.arraySize == 0)
                {
                    return "Generic（未按平台指定，回落到默认压缩）";
                }

                var names = new[] { "Unknown", "ETC", "ETC2", "ASTC", "PVRTC", "DXTC", "BPTC", "DXTC_RGTC" };
                var parts = new System.Collections.Generic.List<string>();

                for (int i = 0; i < arr.arraySize; i++)
                {
                    var e = arr.GetArrayElementAtIndex(i);
                    string target = e.FindPropertyRelative("m_BuildTarget")?.stringValue ?? "?";
                    int format = e.FindPropertyRelative("m_Format")?.intValue ?? -1;
                    string formatName = format >= 0 && format < names.Length ? names[format] : ("#" + format);
                    parts.Add($"{target} = {formatName}");
                }

                return string.Join("；", parts);
            }
            catch (System.Exception e)
            {
                return "(读取失败：" + e.Message + ")";
            }
        }
    }
}
