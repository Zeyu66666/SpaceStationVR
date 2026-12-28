using System.Collections;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Symbol=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Stage5
{
    [DefaultExecutionOrder(1002)]
    public sealed class Stage5UIPolish : MonoBehaviour
    {
        HoloUIManager holo;
        Transform terminal;
        int lastState = -1;
        Coroutine welcomePlacement;
        OrbitMenu flightMenu;
        Sprite panelSprite;
        Sprite buttonSprite;
        Sprite gridSprite;

        CanvasGroup welcomeGate;

        void Awake()
        {
            holo = FindObjectOfType<HoloUIManager>();
            if (!holo || !holo.welcomePanel) return;
            welcomeGate = holo.welcomePanel.AddComponent<CanvasGroup>();
            SetWelcomeVisible(false);
        }

        void SetWelcomeVisible(bool visible)
        {
            if (!welcomeGate) return;
            welcomeGate.alpha = visible ? 1f : 0f;
            welcomeGate.interactable = visible;
            welcomeGate.blocksRaycasts = visible;
        }

        void OnDisable() => SetWelcomeVisible(true);

        // Execution order 1002 runs after HoloUIManager creates the patrol buttons,
        // while still preceding the first camera render.
        void Start()
        {
            panelSprite = MakeSprite("UI_Panel_Industrial", new Vector4(24, 24, 24, 24));
            buttonSprite = MakeSprite("UI_Button_Industrial", new Vector4(20, 20, 20, 20));
            gridSprite = MakeSprite("UI_Grid_Fine", Vector4.zero);
            holo = FindObjectOfType<HoloUIManager>();
            StyleTerminal();
            StyleWrist();
            StyleHelmet();
            StyleReturnPrompt();
        }

        void LateUpdate()
        {
            if (!holo || !terminal || flightMenu) return;


            bool welcome = holo.welcomePanel && holo.welcomePanel.activeSelf;
            bool result = holo.resultPanel && holo.resultPanel.activeSelf;
            int state = result ? 2 : welcome ? 0 : 1;
            if (state == lastState) return;
            lastState = state;

            if (state == 0)
            {
                // Position once, after the berth opening has settled. From then on the board is
                // world-fixed so the player can turn their head and aim at it instead of chasing it.
                SetWelcomeVisible(false);
                if (welcomePlacement != null) StopCoroutine(welcomePlacement);
                welcomePlacement = StartCoroutine(PlaceWelcomeOnce());
                return;
            }

            if (state == 2)
            {
                var cam = Camera.main;
                if (!cam) return;
                terminal.position = cam.transform.position + cam.transform.forward * 1.44f;
                terminal.rotation = Quaternion.LookRotation(terminal.position - cam.transform.position, cam.transform.up);
                terminal.localScale = Vector3.one * .0015f;
                var user=FindObjectOfType<EVADesktopPreviewController>();
                if(user) user.ReleaseMenuCursor();
                return;
            }

            // The live log is a workstation on the flight desk across from P-01.
            // Keep the central transit aisle clear, including during free flight.
            terminal.SetPositionAndRotation(new Vector3(-1.597f, -.026f, .35f),
                Quaternion.LookRotation(Vector3.left, Vector3.up));
            terminal.localScale = Vector3.one * .00150f;
        }

        IEnumerator PlaceWelcomeOnce()
        {
            var dawn = FindObjectOfType<DawnSequence>();
            float deadline = Time.time + 12f;
            while (Time.time < deadline && ((dawn && dawn.Opening) ||
                (FlightControlVoice.Instance && FlightControlVoice.Instance.CurrentId == "wake_00")))
                yield return null;
            yield return new WaitForSeconds(.25f);
            if (!holo || !holo.welcomePanel || !holo.welcomePanel.activeSelf || lastState != 0) yield break;

            var cam = Camera.main;
            if (!cam) { SetWelcomeVisible(true); yield break; }
            terminal.position = cam.transform.position + cam.transform.forward * 1.38f - cam.transform.up * .03f;
            terminal.rotation = Quaternion.LookRotation(terminal.position - cam.transform.position, cam.transform.up);
            terminal.localScale = Vector3.one * .00145f;
            SetWelcomeVisible(true);
            welcomePlacement = null;
        }

        void StyleTerminal()
        {
            if (!holo || !holo.welcomePanel) return;
            terminal = holo.transform;
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.name.StartsWith("FlightCtrl_Mon") || r.name.StartsWith("FlightCtrl_Label"))
                    r.enabled = false;

            var scaler = terminal.GetComponent<CanvasScaler>();
            if (scaler) scaler.dynamicPixelsPerUnit = 32f;
            var canvas = terminal.GetComponent<Canvas>();
            if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;

            if (holo.mission && holo.welcomePanel.transform.Find("Btn_ShortPatrol") &&
                holo.resultPanel && holo.hudPanel && PhaseBinder.Instance)
            {
                var console=holo.gameObject.AddComponent<OrbitTerminal>();
                console.Install(holo);
                flightMenu=gameObject.AddComponent<OrbitMenu>();
                flightMenu.Install(holo,console,welcomeGate);
                return;
            }
            StylePanel(holo.welcomePanel.transform, true);
            if (holo.hudPanel) StylePanel(holo.hudPanel.transform, false);
            if (holo.resultPanel) StylePanel(holo.resultPanel.transform, false);
            for (int i = 0; i < holo.sciencePanels.Length; i++)
                if (holo.sciencePanels[i]) StylePanel(holo.sciencePanels[i].transform, false);

            StyleWelcome();
            StyleHud();
            StyleResult();
            StyleScience();
            StyleFooter();
            StyleStationOverlays();
        }

        void StyleStationOverlays()
        {
            foreach (var label in FindObjectsOfType<TMP_Text>(true))
            {
                if (!label || label.text != "召回配件") continue;
                var canvas = label.GetComponentInParent<Canvas>();
                if (canvas) canvas.transform.localScale = Vector3.one * .00105f;
                label.fontSize = 21;
                label.color = new Color(.78f, .95f, 1f);
                label.rectTransform.sizeDelta = new Vector2(240, 48);
                label.rectTransform.anchoredPosition = Vector2.zero;
            }
            foreach (var canvas in FindObjectsOfType<Canvas>(true))
            {
                if (!canvas || !canvas.name.StartsWith("Dawn_Readout_")) continue;
                canvas.transform.localScale = Vector3.one * .00086f;
                var bgTr = canvas.transform.Find("Bg");
                var bg = bgTr ? bgTr.GetComponent<UnityEngine.UI.Image>() : null;
                if (bg && panelSprite) StyleImage(bg, panelSprite, new Color(1f, 1f, 1f, .93f));
            }
        }

        void StyleWelcome()
        {
            var p = holo.welcomePanel.transform;
            Kicker(p, "晨班   /   07:00", new Vector2(0, 185), new Vector2(564, 32),
                TextAlignmentOptions.Left, 21, new Color(.36f, .82f, .9f));
            Text(p, "Text_Title", "星穹巡检官", new Vector2(0, 117), new Vector2(564, 84),
                TextAlignmentOptions.Left, 62, new Color(.90f, .97f, 1f));
            Text(p, "Text_Intro", "三套系统离线。\n先恢复舱内设备，再出舱核查。", new Vector2(0, 15), new Vector2(564, 92),
                TextAlignmentOptions.Left, 29, new Color(.78f, .90f, .95f));
            var hint = p.Find("Text_Hint");
            if (hint) hint.gameObject.SetActive(false);
            Kicker(p, "P-01 电源     L-02 生保     B-03 实验", new Vector2(0, -64), new Vector2(564, 36),
                TextAlignmentOptions.Left, 22, new Color(1f, .74f, .39f), "S5_OfflineSystems");
            LayoutButton(p, "Btn_Start", new Vector2(-146, -151), new Vector2(270, 76), "完整巡检", true);
            LayoutButton(p, "Btn_ShortPatrol", new Vector2(146, -151), new Vector2(270, 76), "舱内演示", false);
        }

        void StyleHud()
        {
            if (!holo.hudPanel) return;
            var p = holo.hudPanel.transform;
            var rt = (RectTransform)p;
            rt.sizeDelta = new Vector2(720, 360);
            Text(p, "Text_HUDTitle", "值班状态", new Vector2(0, 132), new Vector2(600, 50), TextAlignmentOptions.Center, 34, new Color(.88f, .96f, 1f));
            Text(p, "Text_PowerState", holo.powerStateText ? holo.powerStateText.text : "能源系统", new Vector2(-220, 34), new Vector2(205, 100), TextAlignmentOptions.Center, 24, new Color(.84f, .93f, .97f));
            Text(p, "Text_LifeState", holo.lifeStateText ? holo.lifeStateText.text : "环控生保系统", new Vector2(0, 34), new Vector2(205, 100), TextAlignmentOptions.Center, 24, new Color(.84f, .93f, .97f));
            Text(p, "Text_BioState", holo.bioStateText ? holo.bioStateText.text : "微重力实验舱", new Vector2(220, 34), new Vector2(205, 100), TextAlignmentOptions.Center, 24, new Color(.84f, .93f, .97f));
            Text(p, "Text_Timer", holo.timerText ? holo.timerText.text : "计时 --:--", new Vector2(0, -62), new Vector2(500, 42), TextAlignmentOptions.Center, 25, new Color(.69f, .85f, .91f));
            Text(p, "Text_Progress", holo.progressText ? holo.progressText.text : "巡检进度 0/3", new Vector2(0, -104), new Vector2(640, 42), TextAlignmentOptions.Center, 21, new Color(.50f, .80f, .88f));
            LayoutButton(p, "Btn_Assay", new Vector2(0, -151), new Vector2(220, 44), "结束并重置", false);
            Kicker(p, "STATION SYSTEMS / LIVE", new Vector2(0, 160), new Vector2(640, 20), TextAlignmentOptions.Center, 13, new Color(.35f, .78f, .86f));
        }

        void StyleResult()
        {
            if (!holo.resultPanel) return;
            var p = holo.resultPanel.transform;
            var rt = (RectTransform)p;
            rt.sizeDelta = new Vector2(720, 480);
            Kicker(p, "HANDOVER / STATION LOG", new Vector2(0, 202), new Vector2(640, 22), TextAlignmentOptions.Center, 14, new Color(.36f, .82f, .9f));
            Text(p, "Text_ResultTitle", holo.resultTitleText ? holo.resultTitleText.text : "晨班交接完成", new Vector2(0, 158), new Vector2(650, 58), TextAlignmentOptions.Center, 38, new Color(.92f, .97f, 1f));
            if (holo.resultDetailText)
            {
                var t = holo.resultDetailText;
                t.fontSize = 22;
                t.lineSpacing = 4f;
                t.color = new Color(.75f, .87f, .91f);
                t.alignment = TextAlignmentOptions.Left;
                t.enableWordWrapping = true;
                var trt = t.rectTransform;
                trt.anchoredPosition = new Vector2(0, -12);
                trt.sizeDelta = new Vector2(640, 238);
            }
            LayoutButton(p, "Btn_Assay", new Vector2(0, -198), new Vector2(260, 56), "再次巡检", true);
        }

        void StyleScience()
        {
            for (int i = 0; i < holo.sciencePanels.Length; i++)
            {
                var panel = holo.sciencePanels[i];
                if (!panel) continue;
                var p = panel.transform;
                Text(p, "Text_ScienceTitle", null, new Vector2(0, 145), new Vector2(620, 60), TextAlignmentOptions.Left, 34, new Color(.88f, .96f, 1f));
                var body = p.Find("Text_ScienceBody");
                if (body)
                {
                    var t = body.GetComponent<TMP_Text>();
                    if (t) { t.fontSize = 25; t.lineSpacing = 8f; t.alignment = TextAlignmentOptions.Left; t.rectTransform.anchoredPosition = new Vector2(0, 16); t.rectTransform.sizeDelta = new Vector2(620, 190); }
                }
                LayoutButton(p, "Btn_CloseScience_" + i, new Vector2(0, -168), new Vector2(250, 58), "关闭", true);
            }
        }

        void StyleFooter()
        {
            var footer = terminal.Find("Text_Footer");
            if (!footer) return;
            var t = footer.GetComponent<TMP_Text>();
            if (!t) return;
            t.text = "STATION OPS  /  06:40 UTC  /  SHIFT 05";
            t.fontSize = 13;
            t.color = new Color(.28f, .52f, .59f);
        }

        void StyleWrist()
        {
            var canvas=FindT("EVA_WristHUD_Canvas") as RectTransform;
            if(!canvas) return;
            var bg=canvas.Find("Wrist_BG") as RectTransform;
            if(!bg) return;
            var img=bg.GetComponent<Image>();
            img.sprite=null;
            img.type=Image.Type.Simple;
            img.color=new Color(0.020f,0.044f,0.078f,0.95f);
            canvas.sizeDelta=bg.sizeDelta=new Vector2(494,410);
            var trim=FlightPanel.OpticalFrame(bg,"WristTrim",0,0,494,410,OrbitView.Ice,0f,true,16f);
            trim.color=Color.clear;
            trim.transform.SetAsFirstSibling();
            var t=bg.Find("Text_WristChecklist")?.GetComponent<TMP_Text>();
            if(t)
            {
                t.font=DawnFonts.Get();
                t.fontSize=21;
                t.lineSpacing=10;
                t.alignment=TextAlignmentOptions.Left;
                t.color=OrbitView.Paper;
                t.enableWordWrapping=false;
                t.rectTransform.anchoredPosition=new Vector2(8,82);
                t.rectTransform.sizeDelta=new Vector2(417,155);
            }
            FlightPanel.Icon(bg,Symbol.Orbit,-192,163,30,OrbitView.Ice);
            var wTitle=OrbitView.Text(bg,"Link","舱外作业",-82,164,164,36,23,OrbitView.Paper);
            wTitle.fontStyle=FontStyles.Bold;
            OrbitView.Text(bg,"Signal","E V A   //   0 1",34,163,140,34,14,OrbitView.Ice,TextAlignmentOptions.Right);
            OrbitView.Box(bg,"Rule",0,139,426,1.4f,new Color(OrbitView.Ice.r,OrbitView.Ice.g,OrbitView.Ice.b,0.30f));
            var closeTf=bg.Find("Btn_EVA_Close") as RectTransform;
            if(!closeTf)
            {
                var closeGo=new GameObject("Btn_EVA_Close",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(Button));
                closeGo.transform.SetParent(bg,false);
                closeTf=closeGo.GetComponent<RectTransform>();
                closeTf.anchorMin=closeTf.anchorMax=closeTf.pivot=Vector2.one*.5f;
            }
            closeTf.anchoredPosition=new Vector2(176,164);
            closeTf.sizeDelta=new Vector2(96,38);
            var closeBtn=closeTf.GetComponent<Button>();
            if(closeBtn)
            {
                closeBtn.targetGraphic=closeTf.GetComponent<Image>();
                FlightPanel.Button(closeBtn,false);
            }
            var closeLbl=closeTf.Find("Label")?.GetComponent<TMP_Text>() ??
                OrbitView.Text(closeTf,"Label","关闭",0,0,88,34,20,OrbitView.Paper,TextAlignmentOptions.Center);
            closeLbl.font=DawnFonts.Get();
            closeLbl.text="关闭";
            closeLbl.fontSize=20;
            closeLbl.fontStyle=FontStyles.Bold;
            closeLbl.color=OrbitView.Paper;
            closeLbl.alignment=TextAlignmentOptions.Center;
            var wristHud=FindObjectOfType<EVAWristAndHelmetHUD>(true);
            if(wristHud) wristHud.RefreshWristControls();
            void Key(string name,string text,float x,float y,float w,Symbol mark,bool hot=false)
            {
                var tr=bg.Find("Btn_EVA_"+name) as RectTransform;
                if(!tr || !tr.TryGetComponent<Button>(out var button)) return;
                tr.anchoredPosition=new Vector2(x,y);
                tr.sizeDelta=new Vector2(w,57);
                FlightPanel.Button(button,hot);
                FlightPanel.Icon(tr,mark,31-w/2,0,27,hot?OrbitView.Ink:OrbitView.Ice);
                var label=tr.GetComponentInChildren<TMP_Text>(true);
                if(!label) return;
                label.font=DawnFonts.Get();
                label.text=text;
                label.alignment=TextAlignmentOptions.Center;
                label.enableAutoSizing=true;
                label.fontSizeMax=label.fontSize=22;
                label.fontSizeMin=16;
                label.color=hot?OrbitView.Ink:OrbitView.Paper;
                label.enableWordWrapping=false;
                var rect=label.rectTransform;
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(w-60,43);
                rect.anchoredPosition=new Vector2(16,0);
            }
            Key("Visor","滤光镜",-106,-24,205,Symbol.Sun);
            Key("Jetpack","喷气开关",106,-24,205,Symbol.Jet);
            Key("ArmTour","机械臂巡游",0,-85,417,Symbol.Orbit);
            Key("Reel","收绳返航",-106,-146,205,Symbol.Reel);
            Key("Return","返回气闸",106,-146,205,Symbol.Home,true);
        }

        void StyleHelmet()
        {
            var hud=FindObjectOfType<EVAWristAndHelmetHUD>(true);
            if(hud) hud.InstallVisor();
        }

        void StyleReturnPrompt()
        {
            var p=FindT("Stage4_ReturnPrompt");
            if(!p) return;
            foreach(var name in new[]{"Bg","Stage4_ContinueButton","Stage4_ReturnNowButton"})
            {
                var part=p.Find(name);
                if(part && part.TryGetComponent<MeshRenderer>(out var r)) r.enabled=false;
            }
            var back=DawnFonts.WorldCanvas(p,p.TransformPoint(0,0,.012f),p.rotation*Quaternion.Euler(0,180,0),664,350);
            back.sortingOrder=-2;
            var t=back.transform;
            FlightPanel.Panel(t,"ReturnCase",0,0,684,359,FlightPanel.Case,1.28f);
            FlightPanel.Icon(t,Symbol.Home,-100,108,43,OrbitView.Gold);
            OrbitView.Box(t,"Rule",0,70,554,2,OrbitView.Tile);
            foreach(string name in new[]{"Title","Body"})
            {
                var c=p.Find(name);
                if(!c) continue;
                c.localRotation=Quaternion.Euler(0,180,0);
                c.localPosition=new Vector3(0,name=="Title"?.108f:.022f,.018f);
                var txt=c.GetComponentInChildren<TMP_Text>(true);
                txt.fontSize=name=="Title"?30:25;
                txt.color=OrbitView.Paper;
            }
            foreach(bool stay in new[]{true,false})
            {
                var b=p.Find(stay?"Stage4_ContinueButton":"Stage4_ReturnNowButton");
                var cap=p.Find(b.name+"_Label");
                b.localPosition=new Vector3(stay?.147f:-.147f,-.085f,.026f);
                cap.localPosition=b.localPosition+Vector3.forward*.018f;
                FlightPanel.Bezel(cap.GetComponentInChildren<TMP_Text>(true),stay?Symbol.Route:Symbol.Home,275,88,stay,25);
                FlightKey.Connect(b,cap,264,86);
            }
        }

        static void StylePanel(Transform panel, bool accent)
        {
            if (!panel) return;
            var bg = panel.GetComponent<Image>();
            if (bg)
            {
                var self = FindObjectOfType<Stage5UIPolish>();
                if (self) StyleImage(bg, self.panelSprite, new Color(1, 1, 1, .99f));
            }
            var backdrop = panel.Find("S5_Backdrop") as RectTransform;
            if (!backdrop)
            {
                var go = new GameObject("S5_Backdrop", typeof(RectTransform)).AddComponent<Image>();
                go.transform.SetParent(panel, false);
                go.transform.SetAsFirstSibling();
                backdrop = go.rectTransform;
                backdrop.anchorMin = Vector2.zero;
                backdrop.anchorMax = Vector2.one;
                backdrop.offsetMin = new Vector2(3, 3);
                backdrop.offsetMax = new Vector2(-3, -3);
                go.color = new Color(.012f, .042f, .058f, .93f);
                go.raycastTarget = false;
            }
            var border = panel.Find("Border");
            if (border)
            {
                var img = border.GetComponent<Image>();
                if (img)
                {
                    var self = FindObjectOfType<Stage5UIPolish>();
                    if (self) { img.sprite = self.gridSprite; img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 2.2f; img.color = new Color(.55f, .9f, .98f, .24f); img.raycastTarget = false; }
                }
            }
            if (accent) AccentLine(panel, new Vector2(-310, 0), new Vector2(3, 330), new Color(.29f, .82f, .9f, .85f));
        }

        static void StyleImage(Image img, Sprite sprite, Color color)
        {
            if (!img || !sprite) return;
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.pixelsPerUnitMultiplier = 1f;
        }

        void LayoutButton(Transform panel, string name, Vector2 pos, Vector2 size, string label, bool primary)
        {
            var b = panel.Find(name);
            if (!b) return;
            var rt = (RectTransform)b;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = b.GetComponent<Image>();
            if (img && buttonSprite)
            {
                img.sprite = buttonSprite;
                img.type = Image.Type.Sliced;
                img.color = primary ? new Color(1f, 1f, 1f, 1f) : new Color(.72f, .84f, .88f, .94f);
                img.pixelsPerUnitMultiplier = 1f;
            }
            var btn = b.GetComponent<Button>();
            if (btn)
            {
                var c = btn.colors;
                c.normalColor = Color.white;
                c.highlightedColor = new Color(.72f, .97f, 1f);
                c.pressedColor = new Color(.45f, .80f, .88f);
                c.selectedColor = new Color(.72f, .97f, 1f);
                c.disabledColor = new Color(.45f, .49f, .52f, .55f);
                btn.colors = c;
            }
            var t = b.GetComponentInChildren<TMP_Text>(true);
            if (t) { t.text = label; t.fontSize = 27; t.color = primary ? new Color(.94f, .99f, 1f) : new Color(.77f, .91f, .95f); t.characterSpacing = 2f; }
        }

        static TMP_Text Text(Transform panel, string name, string value, Vector2 pos, Vector2 size, TextAlignmentOptions align, float font, Color color)
        {
            var tr = panel.Find(name);
            if (!tr) return null;
            var t = tr.GetComponent<TMP_Text>();
            if (!t) return null;
            if (value != null) t.text = value;
            t.fontSize = font;
            t.alignment = align;
            t.color = color;
            t.lineSpacing = 5f;
            t.characterSpacing = 1.5f;
            t.enableWordWrapping = true;
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
            return t;
        }

        static void Kicker(Transform panel, string text, Vector2 pos, Vector2 size, TextAlignmentOptions align, float font, Color color, string id = "S5_Kicker")
        {
            var existing = panel.Find(id) as RectTransform;
            TMP_Text t;
            if (existing)
            {
                t = existing.GetComponent<TMP_Text>();
            }
            else
            {
                var go = new GameObject(id, typeof(RectTransform));
                go.transform.SetParent(panel, false);
                t = go.AddComponent<TextMeshProUGUI>();
                t.font = DawnFonts.Get();
            }
            t.text = text;
            t.fontSize = font;
            t.color = color;
            t.alignment = align;
            t.characterSpacing = 4f;
            t.raycastTarget = false;
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
        }

        static void AccentLine(Transform panel, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject("S5_Accent", typeof(RectTransform));
            go.transform.SetParent(panel, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        Sprite MakeSprite(string resource, Vector4 border)
        {
            var tex = Resources.Load<Texture2D>("Stage5/" + resource);
            if (!tex) return null;
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        static Transform FindT(string name, Transform root = null)
        {
            foreach (var t in (root ? root.GetComponentsInChildren<Transform>(true) : FindObjectsOfType<Transform>(true)))
                if (t.name == name) return t;
            return null;
        }
    }
}

