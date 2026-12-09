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
            if (font != null) HoloBoardBuilder.SetFont(font);   // 必须先设字体再建 UI，否则文字用的是上一个字体

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = HoloBoardBuilder.BuildInActiveScene(createPlaceholders: true);
            AddXRDeviceSimulator();

            PreBakeGlyphs(root, font);   // 把界面用到的汉字一次性烘进字体图集，后续运行不再改写字体资产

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

        /// <summary>
        /// 接到组长的主场景：只补终端，**不生成**占位相机/灯光/地面/舷窗，避免污染 MainStation。
        /// </summary>
        [MenuItem("星穹巡检官/② 接入当前主场景(不生成占位物)", false, 1)]
        public static void BuildIntoCurrent()
        {
            EnsureFolders();
            EnsureTMPEssentials();
            var font = GetOrCreateChineseFont();
            if (font != null) HoloBoardBuilder.SetFont(font);

            var root = HoloBoardBuilder.BuildInActiveScene(createPlaceholders: false);
            AddXRDeviceSimulator();
            PreBakeGlyphs(root, font);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Selection.activeGameObject = root;
            Debug.Log("[C] 已把 Station_HoloTerminal 接入当前场景（未新增任何占位物件）。" +
                      "请确认 ④ 自检的遮光板绑定为 ✔，再保存场景。");
        }

        /// <summary>
        /// 把界面上出现的所有字符预先加进字体图集，避免运行时改写资产、真机首帧补字卡顿。
        /// 字符来源三处：① 场景里已生成的文案；② 脚本里所有字符串字面量中的中文（结算页、评级等运行时才显示的）；
        /// ③ 整段可打印 ASCII（计时器的秒数、分数等数字是运行时拼出来的）。
        /// </summary>
        static void PreBakeGlyphs(GameObject root, TMP_FontAsset font)
        {
            if (root == null || font == null) return;

            var set = new System.Collections.Generic.HashSet<char>();
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
                if (t != null && !string.IsNullOrEmpty(t.text))
                    foreach (char c in t.text) set.Add(c);
            foreach (char c in CollectSourceCharacters()) set.Add(c);

            var chars = new char[set.Count];
            set.CopyTo(chars);

            if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
            {
                // 已经是静态图集：只补新增的字符
                try
                {
                    font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                    font.TryAddCharacters(new string(chars));
                    font.atlasPopulationMode = AtlasPopulationMode.Static;
                    EditorUtility.SetDirty(font);
                    AssetDatabase.SaveAssets();
                }
                catch (System.Exception e) { Debug.LogWarning("[C] 补字符失败：" + e.Message); }
                return;
            }

            try
            {
                font.TryAddCharacters(new string(chars));
                // 烘完转静态：界面文案是固定的，静态图集更省显存，而且运行/Play 时不会再改写这个资产
                // （否则每跑一次 Play，字体 .asset 的哈希都会变，提交时全是噪声）
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(FontAssetPath);
                Debug.Log("[C] 已预烘 " + chars.Length + " 个字符进字体图集（并转为静态图集）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[C] 预烘字符失败（不影响动态补字）：" + e.Message);
            }
        }

        /// <summary>
        /// 扫描 UI_GameFlow/Scripts 下所有 .cs，**只取字符串字面量**里的中文与全角标点（跳过注释），
        /// 再加上可打印 ASCII。注释里的大段中文不参与预烘，否则图集会膨胀到十几 MB。
        /// </summary>
        public static string CollectSourceCharacters()
        {
            var sb = new System.Text.StringBuilder();
            for (int c = 32; c < 127; c++) sb.Append((char)c);

            string dir = "Assets/_Project/UI_GameFlow/Scripts";
            if (!System.IO.Directory.Exists(dir)) return sb.ToString();

            foreach (var file in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                // 只扫运行时脚本：Editor 目录里的文字（自检报告、核对清单）永远不会渲染到界面
                string normalized = file.Replace('\\', '/');
                if (normalized.Contains("/Editor/")) continue;

                string text;
                try { text = System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8); }
                catch { continue; }

                int i = 0, n = text.Length;
                while (i < n)
                {
                    char c = text[i];

                    // 调试日志里的中文永远不会渲染到界面，跳过整个调用（省图集空间）
                    if (c == 'D' && Matches(text, i, "Debug."))
                    {
                        i = SkipCall(text, i);
                        continue;
                    }
                    // 行注释
                    if (c == '/' && i + 1 < n && text[i + 1] == '/')
                    {
                        while (i < n && text[i] != '\n') i++;
                        continue;
                    }
                    // 块注释
                    if (c == '/' && i + 1 < n && text[i + 1] == '*')
                    {
                        i += 2;
                        while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++;
                        i += 2;
                        continue;
                    }
                    // 字符串字面量（含 @"..." 与转义）
                    if (c == '"')
                    {
                        bool verbatim = i > 0 && text[i - 1] == '@';
                        i++;
                        while (i < n)
                        {
                            char ch = text[i];
                            if (!verbatim && ch == '\\') { i += 2; continue; }
                            if (ch == '"')
                            {
                                if (verbatim && i + 1 < n && text[i + 1] == '"') { i += 2; continue; }
                                break;
                            }
                            if (ch == '\n' && !verbatim) break;
                            if (ch >= 0x4E00 && ch <= 0x9FFF) sb.Append(ch);
                            else if (ch >= 0x3000 && ch <= 0x303F) sb.Append(ch);
                            else if (ch >= 0xFF00 && ch <= 0xFFEF) sb.Append(ch);
                            i++;
                        }
                        i++;
                        continue;
                    }
                    i++;
                }
            }
            return sb.ToString();
        }

        static bool Matches(string text, int index, string token)
        {
            if (index + token.Length > text.Length) return false;
            return string.CompareOrdinal(text, index, token, 0, token.Length) == 0;
        }

        /// <summary>从 index 开始跳过一个调用（跳到配对的右括号之后），字符串里的内容一并忽略</summary>
        static int SkipCall(string text, int index)
        {
            int i = index;
            while (i < text.Length && text[i] != '(') i++;
            if (i >= text.Length) return text.Length;

            int depth = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    i++;
                    while (i < text.Length && text[i] != '"') { if (text[i] == '\\') i++; i++; }
                    i++;
                    continue;
                }
                if (c == '(') depth++;
                else if (c == ')')
                {
                    depth--;
                    if (depth == 0) return i + 1;
                }
                i++;
            }
            return text.Length;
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
            var fontAsset = TMP_FontAsset.CreateFontAsset(src, 64, 6, GlyphRenderMode.SDFAA,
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
            // EventSystem 任何场景都必须有，否则鼠标和手柄都点不了 UI
            var es = Object.FindObjectOfType<EventSystem>();
            if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();
            var xr = es.GetComponent<XRUIInputModule>();
            if (xr == null) xr = es.gameObject.AddComponent<XRUIInputModule>();
            xr.enableXRInput = true;
            xr.enableMouseInput = true;
            xr.enableTouchInput = true;

            var hasSimulator = Object.FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRDeviceSimulator>() != null;
            if (hasSimulator) return;

            var sample = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Samples/XR Interaction Toolkit/2.6.4/Starter Assets/XRI Default Input Actions.inputactions");

            // 不依赖示例预制体：提示用户用 XR Device Simulator 手动测试（无头盔时）
            if (sample == null)
                Debug.Log("[C] 提示：没导入 XRI Starter Assets，无头盔时可用 Game 视图鼠标点击 UI；" +
                          "要模拟手柄请 Window → XR → XR Device Simulator。");
            else
                Debug.Log("[C] 可用 Window → XR → XR Device Simulator 模拟 Pico 手柄。");
        }

        static void SavePrefabs(GameObject root)
        {
            // 只保存一个全息终端 Prefab：状态机就在终端上，全场景唯一实例。
            // 不再单独保存 StationMissionManager.prefab —— 那样会和终端里的这份形成两套状态，
            // 维修事件接到独立实例后 UI 那局收不到（评审 P1）。
            PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Station_HoloTerminal.prefab");
            AssetDatabase.SaveAssets();

            // 清理历史遗留的重复状态机 Prefab（含 .meta），避免被再次拖进场景
            var stale = PrefabDir + "/StationMissionManager.prefab";
            if (System.IO.File.Exists(stale))
            {
                AssetDatabase.DeleteAsset(stale);
                Debug.Log("[C] 已删除重复的状态机 Prefab：" + stale + "（状态机只保留终端上的唯一实例）");
            }
            Debug.Log("[C] Prefab 已保存：" + PrefabDir + "/Station_HoloTerminal.prefab（内含唯一 StationMissionManager）");
        }
    }
}

