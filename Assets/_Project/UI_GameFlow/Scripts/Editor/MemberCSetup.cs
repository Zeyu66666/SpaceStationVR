using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;
using TMPro;

using UnityEngine.TextCore.LowLevel;
namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 成员 C 一键搭建（全部在 Assets/_Project/UI_GameFlow/ 内，不动别人文件）：
    ///   1) 生成中文字体资产 Font/simhei SDF.asset（读系统 C:\Windows\Fonts\simhei.ttf）
    ///   2) 生成 TestScene_C.unity（相机、灯光、地面、舷窗、全息终端、EventSystem、XR 模拟器）
    ///   3) 把终端与状态机存成 Prefab 到 Prefabs/
    /// </summary>
    public static class MemberCSetup
    {
        const string RootPath = "Assets/_Project/UI_GameFlow";
        const string ScenePath = RootPath + "/TestScene_C.unity";
        const string PrefabDir = RootPath + "/Prefabs";
        const string FontDir = RootPath + "/Font";
        const string FontAssetPath = FontDir + "/simhei SDF.asset";

        [MenuItem("星穹巡检官/① 一键搭建(字体+场景+Prefab)", false, 0)]
        public static void OneClickSetup()
        {
            EnsureFolders();
            EnsureTMPEssentials();
            var font = GetOrCreateChineseFont();

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = HoloBoardBuilder.BuildInActiveScene();
            AddXRDeviceSimulator();

            if (font != null) HoloBoardBuilder.SetFont(font);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            SavePrefabs(root);
            Debug.Log("[C] 一键搭建完成：场景 " + ScenePath + "，Prefab 已存入 " + PrefabDir);
            Selection.activeGameObject = root;
        }

        /// <summary>给命令行 -executeMethod 用的入口（图形界面请用上面 ① 菜单）</summary>
        public static void BatchSetup()
        {
            OneClickSetup();
        }

        [MenuItem("星穹巡检官/② 在当前场景补全全息终端", false, 1)]
        public static void BuildIntoCurrent()
        {
            EnsureFolders();
            EnsureTMPEssentials();
            var font = GetOrCreateChineseFont();
            if (font != null) HoloBoardBuilder.SetFont(font);
            var root = HoloBoardBuilder.BuildInActiveScene();
            AddXRDeviceSimulator();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Selection.activeGameObject = root;
        }

        [MenuItem("星穹巡检官/③ 仅重建中文字体资产", false, 2)]
        public static void RebuildFont()
        {
            EnsureFolders();
            var f = CreateFontAsset();
            Debug.Log(f != null ? "[C] 字体资产已生成：" + FontAssetPath : "[C] 字体生成失败，请检查 C:\\Windows\\Fonts\\simhei.ttf");
        }

        // ------------------------------------------------------------------
        static void EnsureFolders()
        {
            foreach (var p in new[] { "Assets/_Project", RootPath, RootPath + "/Scripts", RootPath + "/Scripts/Editor", RootPath + "/Scenes", PrefabDir, FontDir })
                CreateFolderIfMissing(p);
        }

        static void CreateFolderIfMissing(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            var name = Path.GetFileName(path);
            CreateFolderIfMissing(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static TMP_FontAsset GetOrCreateChineseFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (existing != null) return existing;
            return CreateFontAsset();
        }

        static TMP_FontAsset CreateFontAsset()
        {
            var src = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/simhei.ttf");
            if (src == null)
            {
                var sysPath = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Fonts), "simhei.ttf");
                if (File.Exists(sysPath))
                {
                    File.Copy(sysPath, Path.Combine(ProjectRoot(), FontDir, "simhei.ttf"), true);
                    AssetDatabase.ImportAsset(FontDir + "/simhei.ttf");
                    src = AssetDatabase.LoadAssetAtPath<Font>(FontDir + "/simhei.ttf");
                }
            }
            if (src == null)
            {
                Debug.LogWarning("[C] 未找到 simhei.ttf，将使用 TextMeshPro 默认字体（中文会显示成方块）");
                return null;
            }
            var fontAsset = TMP_FontAsset.CreateFontAsset(src, 90, 9, GlyphRenderMode.SDFAA,
                1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (fontAsset == null) return null;
            fontAsset.name = "simhei SDF";
            AssetDatabase.CreateAsset(fontAsset, FontAssetPath);
            fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            // 预置常用汉字 + 本工程文案，避免真机第一次显示时才补字（会瞬卡且大字号发糊）
            fontAsset.TryAddCharacters(PresetCharacters());
            if (fontAsset.material != null)
            {
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[C] 中文字体资产已生成：" + FontAssetPath);

            // 关键：重新从磁盘加载一次，拿到图集/材质子资源完整的那份，否则挂到 TMP 文本上会报 m_AtlasTextures 未赋值
            var reloaded = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            return reloaded != null ? reloaded : fontAsset;
        }

        /// <summary>新克隆的仓库没有 TMP Essentials（TMP Settings 与 SDF 着色器），缺了它们 CreateFontAsset 会崩</summary>
        static void EnsureTMPEssentials()
        {
            try
            {
                if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0) return;
                var pkgPath = "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage";
                if (!File.Exists(pkgPath))
                {
                    Debug.LogWarning("[C] 找不到 TMP Essential Resources 包：" + pkgPath);
                    return;
                }
                AssetDatabase.ImportPackage(pkgPath, false);
                AssetDatabase.Refresh();
                Debug.Log("[C] 已自动导入 TextMeshPro Essential Resources（TMP Settings + SDF 着色器）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[C] 自动导入 TMP Essentials 失败：" + e.Message +
                                 "，请手动执行 Window → TextMeshPro → Import TMP Essential Resources");
            }
        }

        /// <summary>只预置 ASCII 与中文标点；汉字全部交给 Dynamic 模式按需补字（图集与文件都保持很小）</summary>
        static string PresetCharacters()
        {
            return " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                   "，。、；：？！“”‘’（）《》【】—…·№℃×÷±≥≤%‰";
        }

        static string ProjectRoot()
        {
            var dir = Application.dataPath;
            return Path.GetDirectoryName(dir);
        }

        static void AddXRDeviceSimulator()
        {
            if (Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRDeviceSimulator>() != null) return;
            var sample = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Samples/XR Interaction Toolkit/2.6.4/Starter Assets/XRI Default Input Actions.inputactions");
            GameObject sim = null;

            // 先在场景里找 EventSystem，找不到就建
            var es = Object.FindObjectOfType<EventSystem>();
            if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();
            if (es.GetComponent<XRUIInputModule>() == null) es.gameObject.AddComponent<XRUIInputModule>();

            // 不依赖示例预制体：提示用户用 XR Device Simulator 手动测试（无头盔时）
            if (sample == null)
                Debug.Log("[C] 提示：没导入 XRI Starter Assets，无头盔时可用 Game 视图鼠标点击按钮自测；" +
                          "要模拟手柄请 Window → XR → XR Device Simulator。");
            else
                Debug.Log("[C] 可用 Window → XR → XR Device Simulator 模拟 Pico 手柄。");
        }

        static void SavePrefabs(GameObject root)
        {
            // 1) 状态机单独成一个 Prefab（只保留脚本）
            var manager = root.GetComponent<StationMissionManager>();
            if (manager != null)
            {
                var tmp = new GameObject("StationMissionManager");
                var copy = tmp.AddComponent<StationMissionManager>();
                EditorUtility.CopySerialized(manager, copy);
                PrefabUtility.SaveAsPrefabAsset(tmp, PrefabDir + "/StationMissionManager.prefab");
                Object.DestroyImmediate(tmp);
            }

            // 2) 全息终端
            PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Station_HoloTerminal.prefab");
            AssetDatabase.SaveAssets();
            Debug.Log("[C] Prefab 已保存：Station_HoloTerminal.prefab / StationMissionManager.prefab");
        }
    }
}
