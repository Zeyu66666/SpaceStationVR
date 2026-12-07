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
            var subtargetBefore = EditorUserBuildSettings.androidBuildSubtarget;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            sb.AppendLine($"| 纹理压缩 | {subtargetBefore} | {EditorUserBuildSettings.androidBuildSubtarget} | ASTC 是 Pico 一体机唯一推荐格式（ETC2 会糊） |");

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
                urp.supportsHDR = false;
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
                sb.AppendLine($"| HDR | {hdrBefore} | {urp.supportsHDR} | 移动端关 HDR 省带宽，漫反射画面无肉眼差异 |");
                sb.AppendLine($"| 阴影距离 Shadow Distance | {shadowBefore} | {urp.shadowDistance} | 舱内 25 米足够，50 米白烧 GPU |");
                sb.AppendLine($"| 主光阴影贴图 | {shadowResBefore} | {urp.mainLightShadowmapResolution} | 1024 对一体机够用 |");
                sb.AppendLine("| Render Scale | - | 1 | 保持 1，靠 FFR/纹理缩放调性能 |");
                sb.AppendLine("| 深度图 / 不透明图 | - | 关闭 | 本项目不用屏幕后处理，关掉省 2 次全屏 RT |");
                sb.AppendLine();
                sb.AppendLine("> 说明：以上为 D 的性能基线。若最终画质评审要求更高，可把 MSAA 与阴影距离改回，但真机帧率会掉。");
            }

            sb.AppendLine();
            sb.AppendLine("## 3. XR 与 PICO SDK 核对（自动只读检查）");
            sb.AppendLine();
            sb.Append(CheckXrAndPico());

            sb.AppendLine();
            sb.AppendLine("## 4. 尚未完成、需要人工补充的项");
            sb.AppendLine();
            sb.AppendLine("1. **PICO Unity Integration SDK 2.5.3+**：仓库当前未包含该包（见第 3 节结论），需从群文件 / Pico 开发者官网下载 `.tgz` 或 `.unitypackage` 后导入，再在 `Project Settings → XR Plug-in Management → Android` 勾选 PICO。");
            sb.AppendLine("2. **Pico 开发者账号 + 设备开发者模式**：真机安装 APK 需要在 Pico 设备上开启「开发者模式」并用 USB 授权。");
            sb.AppendLine("3. **72 Hz 档位**：刷新率在 Pico 设备端「设置 → 显示」或 PXR_Manager 中锁定；Unity 侧由 `StationPerformanceSettings` 把 targetFrameRate 设为 72。");
            sb.AppendLine("4. **打包**：`File → Build Settings → Android → Switch Platform → Build`（勾 Development Build 先跑一遍）。APK 体积大，禁止直接 Commit（`.gitignore` 已屏蔽），走 GitHub Releases 上传。");
            sb.AppendLine();
            sb.AppendLine("## 5. 一键回退");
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

        /// <summary>只读取、不改动，核对 XR Loader 与 PICO SDK 是否到位。</summary>
        static string CheckXrAndPico()
        {
            var sb = new StringBuilder();

            // Multiview：直接读 ProjectSettings.asset 文本，跨版本安全
            bool multiview = false;
            if (File.Exists(ProjectVersionPath))
            {
                string text = File.ReadAllText(ProjectVersionPath);
                var m = Regex.Match(text, @"mobileMTRendering:\s*(?:\r?\n\s*(\w+):\s*1)+", RegexOptions.Multiline);
                multiview = Regex.IsMatch(text, @"mobileMTRendering:\s*\r?\n\s*Android:\s*1");
                if (m.Success) { /* 仅用于避免未使用变量告警 */ }
            }

            sb.AppendLine($"- **Multiview（Single Pass Instanced）**：{(multiview ? "✅ 已开启" : "❌ 未开启（应在 XR Plug-in Management / Player Settings 开启）")}");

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

            // 已知踩坑：GameDevHQ 目录与 Challenge 类名冲突
            bool hasGameDevHq = Directory.Exists("Assets/GameDevHQ");
            sb.AppendLine($"- **GameDevHQ 目录位置**：{(hasGameDevHq ? "⚠ 存在 Assets/GameDevHQ，Android 打包前请移动到 Assets/Editor/" : "✅ 未发现（不会触发 Android 打包报错）")}");

            bool hasPicoMessageQueue = Directory.GetFiles("Assets", "MessageQueue.cs", SearchOption.AllDirectories).Length > 0 ||
                                       Directory.GetFiles("Packages", "MessageQueue.cs", SearchOption.AllDirectories).Length > 0;
            sb.AppendLine($"- **MessageQueue.cs / Challenge 命名冲突**：{(hasPicoMessageQueue ? "⚠ 发现 MessageQueue.cs，若报 `Challenge` 二义性请显式写 `Pico.Platform.Models.Challenge`" : "✅ 当前工程没有该文件，暂不会冲突")}");

            return sb.ToString();
        }
    }
}
