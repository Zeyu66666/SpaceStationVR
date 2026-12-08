using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using TMPro;

namespace StarPatrol.UI
{
    /// <summary>
    /// 纯代码搭建「Station_HoloTerminal + StationMissionManager + 占位舱室/舷窗」。
    /// 不依赖 XRI 示例预制体，不依赖美术资源，任何人拿到都能一键复现。
    /// </summary>
    public static class HoloBoardBuilder
    {
        public const string TerminalName = "Station_HoloTerminal";
        public const string SceneName = "TestScene_C";
        public const float CanvasScale = 0.002f;
        public const float PanelWidth = 720f;
        public const float PanelHeight = 480f;
        public const string StationRootName = "SpaceStation_Root";
        public static Vector3 TerminalPosition = new Vector3(0f, 1.55f, 2.4f);

        static readonly Color PanelBg = new Color(0.02f, 0.09f, 0.18f, 0.62f);
        static readonly Color BorderC = new Color(0.25f, 0.85f, 1f, 0.95f);
        static readonly Color TextMain = new Color(0.86f, 0.96f, 1f, 1f);
        static readonly Color BtnBg = new Color(0.10f, 0.55f, 0.85f, 0.9f);

        static readonly string[] ScienceTitles = { "能源系统 · 科普", "环控生保系统 · 科普", "微重力实验舱 · 科普" };
        static readonly string[] ScienceBodies =
        {
            "空间站依靠巨型柔性太阳翼把光能转化为电能，并由锂离子电池在地球阴影区持续供电。",
            "通过电解水制氧、分子筛去除二氧化碳，并实现冷凝水与尿液的再生循环，让航天员长期驻留太空。",
            "太空微重力消除了对流与沉淀，可以开展太空水稻育种、新材料晶体生长等地面无法完成的科学实验。"
        };

        static TMP_FontAsset _font;
        static Sprite _sprite;

        // ------------------------------------------------------------------ 入口
        /// <param name="createPlaceholders">
        /// true  = 测试场景：缺什么就补什么（相机/灯光/地面/舷窗）。
        /// false = 接到组长的 MainStation：只绑已有的东西，绝不新增占位物件，避免污染主场景。
        /// </param>
        public static GameObject BuildInActiveScene(bool createPlaceholders = true)
        {
            var old = GameObject.Find(TerminalName);
            if (old != null) Object.DestroyImmediate(old);

            if (createPlaceholders)
            {
                EnsureCamera();
                EnsureCabinLights();
                EnsureShutters();
                EnsureFloor();
            }
            EnsureEventSystem();   // 没有它，鼠标和手柄都点不了，任何场景都要有

            var shutters = new List<Transform>();
            var top = FindShutterNode("Window_Shutter_Top");
            var bottom = FindShutterNode("Window_Shutter_Bottom");
            if (top != null) shutters.Add(top);
            if (bottom != null) shutters.Add(bottom);

            var root = new GameObject(TerminalName, typeof(RectTransform));
            Build(root, top, bottom);
            return root;
        }

        /// <summary>按名字找遮光板节点（含未激活对象，FBX 里的板件初始可能是关闭状态）</summary>
        static Transform FindShutterNode(string name)
        {
            var all = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || !t.gameObject.scene.IsValid()) continue;
                if (t.name == name) return t;
            }
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || !t.gameObject.scene.IsValid()) continue;
                if (t.name.StartsWith(name)) return t;
            }
            return null;
        }

        public static void Build(GameObject root, Transform shutterTop, Transform shutterBottom)
        {
            // ---------- 状态机
            var manager = root.GetComponent<StationMissionManager>();
            if (manager == null) manager = root.AddComponent<StationMissionManager>();
            manager.cabinLights = new List<Light>(Object.FindObjectsOfType<Light>());
            for (int i = manager.cabinLights.Count - 1; i >= 0; i--)
                if (manager.cabinLights[i] == null || manager.cabinLights[i].type == LightType.Directional)
                    manager.cabinLights.RemoveAt(i);
            if (shutterTop != null && shutterBottom != null)
            {
                var topSetup = ReadShutterSetup(shutterTop);
                var bottomSetup = ReadShutterSetup(shutterBottom);
                if (topSetup.board != null && topSetup.closedMarker != null && topSetup.openMarker != null &&
                    bottomSetup.board != null && bottomSetup.closedMarker != null && bottomSetup.openMarker != null)
                    manager.SetShutters(topSetup, bottomSetup);
                else
                    Debug.LogWarning("[C] 遮光板标记没找全，先留空，运行时由 Awake 自动绑定再试一次");
            }

            // ---------- Canvas
            var canvas = root.GetComponent<Canvas>();
            if (canvas == null) canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 10;

            var scaler = root.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.dynamicPixelsPerUnit = 20f;

            // 手柄射线用 TrackedDeviceGraphicRaycaster，鼠标/键鼠自测用 GraphicRaycaster，两者并存互不干扰
            if (root.GetComponent<TrackedDeviceGraphicRaycaster>() == null) root.AddComponent<TrackedDeviceGraphicRaycaster>();
            var mouseRc = root.GetComponent<GraphicRaycaster>();
            if (mouseRc == null) mouseRc = root.AddComponent<GraphicRaycaster>();
            mouseRc.enabled = true;
            // 默认只命中正面；关掉以后即使画布被摆反了，鼠标/手柄也能点中（评审 P2）
            mouseRc.ignoreReversedGraphics = false;

            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            root.transform.position = TerminalPosition;
            root.transform.localScale = Vector3.one * CanvasScale;
            // 画布正面（+Z）必须朝向相机：直接用 LookRotation(相机-画布)，不要再多转 180°，
// 否则正面朝里、鼠标射线会被 ignoreReversedGraphics 过滤掉（评审 P2）
            if (Camera.main != null)
            {
                Vector3 toCam = Camera.main.transform.position - root.transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude < 1e-4f) toCam = Vector3.back;
                root.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }
            else root.transform.rotation = Quaternion.identity;

            // ---------- 页签
            var welcome = Panel(root.transform, "Panel_Welcome", new Vector2(PanelWidth, PanelHeight));
            var hud = Panel(root.transform, "Panel_HUD", new Vector2(PanelWidth, PanelHeight));
            var result = Panel(root.transform, "Panel_Result", new Vector2(PanelWidth, PanelHeight));
            hud.SetActive(false);
            result.SetActive(false);

            // 欢迎页
            Label(welcome.transform, "Text_Title", "星穹巡检官", 72, new Vector2(0, 150), new Vector2(640, 110), TextAlignmentOptions.Center);
            Label(welcome.transform, "Text_Intro",
                  "空间站三处系统告警：能源、环控生保与微重力实验舱均已离线。\n请带上手柄，沿舱室完成巡检与修复。",
                  26, new Vector2(0, 20), new Vector2(620, 150), TextAlignmentOptions.Center);
            Button(welcome.transform, "Btn_Start", "开始巡检", new Vector2(0, -130), new Vector2(280, 80));
            Label(welcome.transform, "Text_Hint", "左手摇杆瞬移 · 右手扳机射线点击", 22, new Vector2(0, -195), new Vector2(620, 40), TextAlignmentOptions.Center);

            // 主界面
            Label(hud.transform, "Text_HUDTitle", "巡检主界面", 42, new Vector2(0, 190), new Vector2(640, 60), TextAlignmentOptions.Center);
            var p = Label(hud.transform, "Text_PowerState", "能源系统", 30, new Vector2(-220, 70), new Vector2(200, 130), TextAlignmentOptions.Center);
            var l = Label(hud.transform, "Text_LifeState", "环控生保系统", 30, new Vector2(0, 70), new Vector2(200, 130), TextAlignmentOptions.Center);
            var b = Label(hud.transform, "Text_BioState", "微重力实验舱", 30, new Vector2(220, 70), new Vector2(200, 130), TextAlignmentOptions.Center);
            var timer = Label(hud.transform, "Text_Timer", "计时 --:--", 32, new Vector2(0, -60), new Vector2(640, 50), TextAlignmentOptions.Center);
            var progress = Label(hud.transform, "Text_Progress", "巡检进度 0/3", 26, new Vector2(0, -115), new Vector2(640, 50), TextAlignmentOptions.Center);
            Button(hud.transform, "Btn_Assay", "重新开始", new Vector2(0, -180), new Vector2(220, 66));

            // 结算页
            Label(result.transform, "Text_ResultTitle", "巡检进行中", 48, new Vector2(0, 120), new Vector2(640, 80), TextAlignmentOptions.Center);
            Label(result.transform, "Text_ResultDetail", "", 26, new Vector2(0, 0), new Vector2(640, 160), TextAlignmentOptions.Center);
            Button(result.transform, "Btn_Assay", "再次巡检", new Vector2(0, -165), new Vector2(280, 80));

            // 科普卡片
            var panels = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                var card = Panel(root.transform, "Panel_Science_" + i, new Vector2(PanelWidth, PanelHeight));
                Label(card.transform, "Text_ScienceTitle", ScienceTitles[i], 42, new Vector2(0, 150), new Vector2(640, 70), TextAlignmentOptions.Center);
                Label(card.transform, "Text_ScienceBody", ScienceBodies[i], 26, new Vector2(0, 20), new Vector2(620, 190), TextAlignmentOptions.Center);
                Button(card.transform, "Btn_CloseScience_" + i, "我懂了", new Vector2(0, -165), new Vector2(240, 76));
                card.SetActive(false);
                panels[i] = card;
            }

            // 结算页要盖在科普卡之上（否则开窗后两张面板叠在一起，用户只看到科普卡）
            result.transform.SetAsLastSibling();

            // ---------- UI 控制器
            var ui = root.GetComponent<HoloUIManager>();
            if (ui == null) ui = root.AddComponent<HoloUIManager>();
            ui.mission = manager;
            ui.welcomePanel = welcome;
            ui.hudPanel = hud;
            ui.resultPanel = result;
            ui.powerStateText = p;
            ui.lifeStateText = l;
            ui.bioStateText = b;
            ui.timerText = timer;
            ui.progressText = progress;
            ui.sciencePanels = panels;
            ui.resultTitleText = result.transform.Find("Text_ResultTitle").GetComponent<TMP_Text>();
            ui.resultDetailText = result.transform.Find("Text_ResultDetail").GetComponent<TMP_Text>();
            ui.BindButtons();

            manager.sciencePanels = new List<GameObject>(panels);
            manager.resultPanel = result;
            manager.resultSummaryText = ui.resultDetailText;

            Label(root.transform, "Text_Footer", "成员 C · " + SceneName + " · UI_GameFlow", 15,
                  new Vector2(0, -PanelHeight * 0.5f + 12f), new Vector2(640, 26), TextAlignmentOptions.Right);
        }

        // ------------------------------------------------------------------ 环境兜底
        static void EnsureCamera()
        {
            if (Camera.main != null) return;
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            go.transform.position = new Vector3(0f, 1.6f, -1.5f);
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.06f, 1f);
        }

        static void EnsureEventSystem()
        {
            var es = Object.FindObjectOfType<EventSystem>();
            if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();

            var xrModule = es.GetComponent<XRUIInputModule>();
            if (xrModule == null) xrModule = es.gameObject.AddComponent<XRUIInputModule>();
            // 桌面自测：XRUIInputModule 本身能处理鼠标/触摸，打开后鼠标就能点 World Space 按钮
            xrModule.enableXRInput = true;
            xrModule.enableMouseInput = true;
            xrModule.enableTouchInput = true;

            // 同时挂着 StandaloneInputModule 会与 XRUIInputModule 抢指针，统一交给 XRUIInputModule
            var legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null) legacy.enabled = false;
        }

        static void EnsureCabinLights()
        {
            foreach (var lt in Object.FindObjectsOfType<Light>())
                if (lt.type == LightType.Point) return;
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Cabin_Light_" + (i + 1));
                go.transform.position = new Vector3(-3f + 3f * i, 3f, 1.5f);
                var lt = go.AddComponent<Light>();
                lt.type = LightType.Point;
                lt.range = 9f;
                lt.intensity = 1.8f;
                lt.color = new Color(0.45f, 0.03f, 0.03f);
            }
        }

        static Transform[] EnsureShutters()
        {
            var top = GameObject.Find("Window_Shutter_Top");
            var bottom = GameObject.Find("Window_Shutter_Bottom");
            if (top == null || bottom == null)
            {
                var rig = GameObject.Find(StationRootName);
                if (rig == null) rig = new GameObject(StationRootName);
                // 与真实 FBX 一致：板件与四个标记全部平级挂在 SpaceStation_Root 下
                if (top == null) top = MakeShutter(rig.transform, "Window_Shutter_Top", 1f);
                if (bottom == null) bottom = MakeShutter(rig.transform, "Window_Shutter_Bottom", -1f);
            }
            return new[] { top.transform, bottom.transform };
        }

        /// <summary>
        /// 生成一块遮光板：板件 = Window_Shutter_xxx 节点本身，
        /// Closed / Open 两个标记与板件同级，名字形如 Window_Shutter_Top_Closed。
        /// </summary>
        static GameObject MakeShutter(Transform parent, string name, float direction)
        {
            Vector3 origin = new Vector3(0f, 1.7f, -3.6f);

            var board = new GameObject(name);
            board.transform.SetParent(parent, false);
            board.transform.position = origin;

            // 板件本体用子网格，方便看到形状；位移与缩放作用在 board 节点上
            var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = name + "_Mesh";
            mesh.transform.SetParent(board.transform, false);
            mesh.transform.localScale = new Vector3(3.6f, 1.25f, 0.08f);
            mesh.GetComponent<Renderer>().sharedMaterial = CreateMaterial(new Color(0.18f, 0.22f, 0.28f, 1f));

            var closed = new GameObject(name + "_Closed");
            closed.transform.SetParent(parent, false);
            closed.transform.position = origin;

            var open = new GameObject(name + "_Open");
            open.transform.SetParent(parent, false);
            // 真实 FBX 实测每块板移动 0.85 米
            open.transform.position = origin + new Vector3(0f, direction * 0.85f, 0f);

            return board;
        }

        /// <summary>
        /// 读出一块遮光板的三件：板件就是传入的节点本身，Closed/Open 标记按完整名称在同级里找。
        /// 与运行时的自动绑定规则保持一致，避免“编辑器里能跑、运行时空”的两套逻辑。
        /// </summary>
        public static StationMissionManager.ShutterSetup ReadShutterSetup(Transform board)
        {
            var setup = new StationMissionManager.ShutterSetup { label = board != null ? board.name : "?" };
            if (board == null) return setup;

            setup.board = board;
            string side = board.name.ToLowerInvariant().Contains("bottom") ? "bottom" : "top";
            setup.closedMarker = FindMarker(board, "closed", side);
            setup.openMarker = FindMarker(board, "open", side);
            return setup;
        }

        static Transform FindMarker(Transform board, string kind, string side)
        {
            Transform Search(Transform scope, bool requireSide)
            {
                foreach (var t in scope.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || t == board || t.IsChildOf(board)) continue;
                    string n = t.name.ToLowerInvariant();
                    if (!n.Contains(kind)) continue;
                    if (requireSide && !n.Contains(side)) continue;
                    return t;
                }
                return null;
            }

            if (board.parent != null)
            {
                var t = Search(board.parent, true);
                if (t != null) return t;
            }
            var t2 = Search(board.root, true);
            if (t2 != null) return t2;
            // 兼容旧结构：标记是板件的子节点且只叫 Closed / Open
            foreach (var c in board.GetComponentsInChildren<Transform>(true))
            {
                if (c == board) continue;
                if (c.name.ToLowerInvariant().Contains(kind)) return c;
            }
            return null;
        }

        static void EnsureFloor()
        {
            if (GameObject.Find("Cabin_Floor") != null) return;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Cabin_Floor";
            floor.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
            floor.transform.position = new Vector3(0f, 0f, 0f);
            floor.GetComponent<Renderer>().sharedMaterial = CreateMaterial(new Color(0.12f, 0.14f, 0.18f, 1f));
        }

        static Material CreateMaterial(Color c)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "Mat_C_Generated" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        // ------------------------------------------------------------------ UI 基元
        static GameObject Panel(Transform parent, string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;

            var bg = go.AddComponent<Image>();
            bg.sprite = UISprite();
            bg.color = PanelBg;
            bg.raycastTarget = false;

            var border = new GameObject("Border", typeof(RectTransform));
            border.transform.SetParent(go.transform, false);
            var brt = border.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(-4f, -4f);
            brt.offsetMax = new Vector2(4f, 4f);
            var bimg = border.AddComponent<Image>();
            bimg.sprite = UISprite();
            bimg.color = BorderC;
            bimg.raycastTarget = false;
            border.transform.SetAsFirstSibling();
            return go;
        }

        public static TMP_Text Label(Transform parent, string name, string text, float size, Vector2 pos, Vector2 rect, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = rect;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            var f = Font();
            if (f != null) t.font = f;
            t.fontSize = size;
            t.color = TextMain;
            t.alignment = align;
            t.enableWordWrapping = true;
            t.text = text;
            t.raycastTarget = false;
            return t;
        }

        static Button Button(Transform parent, string name, string label, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;

            var img = go.AddComponent<Image>();
            img.sprite = UISprite();
            img.color = BtnBg;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.35f, 0.9f, 1f);
            colors.pressedColor = new Color(0.05f, 0.35f, 0.6f);
            btn.colors = colors;

            // 注意：同一个 GameObject 只能挂一个 Graphic，文字必须放到子物体上
            var textGo = new GameObject("Text (TMP)", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<TextMeshProUGUI>();
            var f = Font();
            if (f != null) t.font = f;
            t.fontSize = 34;
            t.alignment = TextAlignmentOptions.Center;
            t.color = Color.white;
            t.text = label;
            t.raycastTarget = false;
            return btn;
        }

        static Sprite UISprite()
        {
            if (_sprite == null)
            {
                var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                var px = new Color32[64];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply();
                tex.name = "Tex_UI_White";
                tex.wrapMode = TextureWrapMode.Clamp;
                _sprite = Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 100f);
                _sprite.name = "Sprite_UI_White";
            }
            return _sprite;
        }

        /// <summary>中文字体：优先用 UI_GameFlow/Font/simhei SDF.asset，其次 Resources 里的中文 TMP 资产，再次 TMP 默认</summary>
        public static TMP_FontAsset Font()
        {
            if (_font != null) return _font;

            var byName = Resources.Load<TMP_FontAsset>("simhei SDF");
            if (byName != null) { _font = byName; return _font; }

#if UNITY_EDITOR
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets/_Project/UI_GameFlow" }))
            {
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) { _font = asset; return _font; }
            }
#endif
            _font = LoadAnyTmpFontAsset();
            return _font;
        }

        /// <summary>
        /// 兜底：不经过 TMP_Settings，直接在工程里找任意一个可用的 TMP 字体资产
        /// （TMP Settings 未加载时 TMP_Settings.defaultFontAsset 会抛空引用，首次导入/批处理尤易踩到）
        /// </summary>
        static TMP_FontAsset LoadAnyTmpFontAsset()
        {
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) return all[i];
#if UNITY_EDITOR
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:TMP_FontAsset"))
            {
                var a = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) return a;
            }
#endif
            Debug.LogWarning("[C] 工程里没有任何 TMP 字体资产，文字可能不显示。请执行 ③ 仅重建中文字体资产");
            return null;
        }

        public static void SetFont(TMP_FontAsset font) { _font = font; }
    }
}

