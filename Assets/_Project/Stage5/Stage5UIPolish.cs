using System.Collections;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceStationVR.Stage5
{
    [DefaultExecutionOrder(1002)]
    public sealed class Stage5UIPolish : MonoBehaviour
    {
        HoloUIManager holo;
        Transform terminal;
        Vector3 homePos;
        Quaternion homeRot;
        Vector3 homeScale;
        int lastState = -1;
        Coroutine welcomePlacement;
        Sprite panelSprite;
        Sprite buttonSprite;
        Sprite gridSprite;

        IEnumerator Start()
        {
            yield return new WaitForSeconds(.55f);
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
            if (!holo || !terminal) return;


            bool welcome = holo.welcomePanel && holo.welcomePanel.activeSelf;
            bool result = holo.resultPanel && holo.resultPanel.activeSelf;
            int state = result ? 2 : welcome ? 0 : 1;
            if (state == lastState) return;
            lastState = state;

            if (state == 0)
            {
                // Position once, after the berth opening has settled. From then on the board is
                // world-fixed so the player can turn their head and aim at it instead of chasing it.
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
                terminal.localScale = Vector3.one * .00150f;
                return;
            }

            terminal.position = homePos;
            terminal.rotation = homeRot;
            terminal.localScale = homeScale;
        }

        IEnumerator PlaceWelcomeOnce()
        {
            var dawn = FindObjectOfType<DawnSequence>();
            float deadline = Time.time + 12f;
            while (dawn && dawn.Opening && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(.25f);
            if (!holo || !holo.welcomePanel || !holo.welcomePanel.activeSelf || lastState != 0) yield break;

            var cam = Camera.main;
            if (!cam) yield break;
            terminal.position = cam.transform.position + cam.transform.forward * 1.38f - cam.transform.up * .03f;
            terminal.rotation = Quaternion.LookRotation(terminal.position - cam.transform.position, cam.transform.up);
            terminal.localScale = Vector3.one * .00145f;
            welcomePlacement = null;
        }

        void StyleTerminal()
        {
            if (!holo || !holo.welcomePanel) return;
            terminal = holo.transform;
            homePos = terminal.position;
            homeRot = terminal.rotation;
            homeScale = terminal.localScale;

            var scaler = terminal.GetComponent<CanvasScaler>();
            if (scaler) scaler.dynamicPixelsPerUnit = 32f;
            var canvas = terminal.GetComponent<Canvas>();
            if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;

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
            Text(p, "Text_Title", "星穹巡检官", new Vector2(0, 142), new Vector2(620, 88), TextAlignmentOptions.Left, 64, new Color(.90f, .97f, 1f));
            Text(p, "Text_Intro", "三处系统离线。\n完成舱内恢复，随后出舱核查三处设备。", new Vector2(0, 34), new Vector2(610, 100),
                TextAlignmentOptions.Left, 25, new Color(.68f, .82f, .88f));
            var hint = p.Find("Text_Hint");
            if (hint) hint.gameObject.SetActive(false);
            Kicker(p, "ORBITAL INSPECTION / MORNING SHIFT 05", new Vector2(0, 203), new Vector2(620, 24),
                TextAlignmentOptions.Left, 15, new Color(.36f, .82f, .9f));
            Kicker(p, "P-01   L-02   B-03", new Vector2(0, -211), new Vector2(620, 22),
                TextAlignmentOptions.Left, 14, new Color(.30f, .55f, .62f));
            LayoutButton(p, "Btn_Start", new Vector2(-150, -122), new Vector2(278, 66), "完整巡检", true);
            LayoutButton(p, "Btn_ShortPatrol", new Vector2(150, -122), new Vector2(278, 66), "舱内演示", false);
            AccentLine(p, new Vector2(-310, 0), new Vector2(3, 330), new Color(.29f, .82f, .9f, .9f));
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
            var canvas = FindT("EVA_WristHUD_Canvas");
            if (!canvas) return;
            var bg = canvas.Find("Wrist_BG") as RectTransform;
            if (bg)
            {
                bg.sizeDelta = new Vector2(460, 370);
                StyleImage(bg.GetComponent<Image>(), panelSprite, new Color(1, 1, 1, .97f));
            }
            var rt = canvas as RectTransform;
            if (rt) rt.sizeDelta = new Vector2(460, 370);

            var check = FindT("Text_WristChecklist");
            if (check)
            {
                var t = check.GetComponent<TMP_Text>();
                if (t)
                {
                    t.fontSize = 20;
                    t.lineSpacing = 5f;
                    t.alignment = TextAlignmentOptions.Left;
                    t.color = new Color(.82f, .94f, .97f);
                    t.rectTransform.anchoredPosition = new Vector2(0, 50);
                    t.rectTransform.sizeDelta = new Vector2(420, 176);
                }
            }
            Kicker(canvas, "EVA / 舱外作业", new Vector2(0, 160), new Vector2(420, 20), TextAlignmentOptions.Left, 15, new Color(.35f, .82f, .9f));
            StyleWristButton(canvas, "Btn_EVA_Visor", "滤光镜", new Vector2(-96, -35), new Vector2(174, 44), new Color(.28f, .24f, .08f), new Color(1f, .78f, .32f));
            StyleWristButton(canvas, "Btn_EVA_Jetpack", "喷气开关", new Vector2(96, -35), new Vector2(174, 44), new Color(.06f, .24f, .34f), new Color(.46f, .86f, 1f));
            StyleWristButton(canvas, "Btn_EVA_ArmTour", "观景一圈，返回此处", new Vector2(0, -88), new Vector2(374, 44), new Color(.06f, .28f, .23f), new Color(.56f, .94f, .79f), 18);
            StyleWristButton(canvas, "Btn_EVA_Reel", "收绳返航", new Vector2(-96, -140), new Vector2(174, 44), new Color(.30f, .17f, .07f), new Color(1f, .66f, .32f));
            StyleWristButton(canvas, "Btn_EVA_Return", "一键返舱", new Vector2(96, -140), new Vector2(174, 44), new Color(.06f, .28f, .16f), new Color(.55f, .94f, .70f));
            AccentLine(canvas, new Vector2(-226, 18), new Vector2(2, 330), new Color(.29f, .82f, .9f, .75f));
        }

        void StyleHelmet()
        {
            var canvas = FindT("EVA_HelmetHUD_Canvas");
            if (!canvas) return;
            foreach (var name in new[] { "HUD_LeftBox", "HUD_RightBox", "HUD_AlertBar" })
            {
                var box = canvas.Find(name) as RectTransform;
                if (box) StyleImage(box.GetComponent<Image>(), panelSprite, new Color(1, 1, 1, .44f));
            }
            foreach (var name in new[] { "Text_LeftStats", "Text_RightStats", "Text_Alert" })
            {
                var t = FindT(name, canvas);
                if (!t) continue;
                var tmp = t.GetComponent<TMP_Text>();
                if (!tmp) continue;
                tmp.fontSize = 23;
                tmp.lineSpacing = 3f;
                tmp.color = new Color(.78f, .94f, 1f);
            }
        }

        void StyleReturnPrompt()
        {
            var prompt = FindT("Stage4_ReturnPrompt");
            if (!prompt) return;
            var bg = prompt.Find("Bg");
            if (bg)
            {
                var r = bg.GetComponent<Renderer>();
                if (r) r.sharedMaterial = Stage5Surface.DarkMetal;
            }
            foreach (var pair in new[] { ("Title", 26f), ("Body", 22f) })
            {
                var child = prompt.Find(pair.Item1);
                if (!child) continue;
                var t = child.GetComponentInChildren<TMP_Text>(true);
                if (t) { t.fontSize = pair.Item2; t.color = pair.Item1 == "Title" ? new Color(1f, .82f, .48f) : new Color(.80f, .92f, .96f); }
            }
            foreach (var btnName in new[] { "Stage4_ContinueButton", "Stage4_ReturnButton" })
            {
                var btn = prompt.Find(btnName);
                if (!btn) continue;
                var t = btn.GetComponentInChildren<TMP_Text>(true);
                if (t) t.fontSize = 20;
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

        void StyleWristButton(Transform canvas, string name, string label, Vector2 pos, Vector2 size, Color bg, Color fg, float font = 19)
        {
            var b = canvas.Find(name);
            if (!b) return;
            var rt = (RectTransform)b;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = b.GetComponent<Image>();
            if (img)
            {
                img.sprite = buttonSprite;
                img.type = Image.Type.Sliced;
                img.color = bg;
                img.pixelsPerUnitMultiplier = 1f;
            }
            var t = b.GetComponentInChildren<TMP_Text>(true);
            if (t)
            {
                if (name != "Btn_EVA_ArmTour") t.text = label;
                t.fontSize = font;
                t.color = fg;
                t.characterSpacing = 1f;
                t.enableWordWrapping = false;
                t.alignment = TextAlignmentOptions.Center;
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(.5f, .5f);
                t.rectTransform.pivot = new Vector2(.5f, .5f);
                t.rectTransform.anchoredPosition = Vector2.zero;
                t.rectTransform.sizeDelta = new Vector2(size.x - 12f, size.y - 4f);
            }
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

        static void Kicker(Transform panel, string text, Vector2 pos, Vector2 size, TextAlignmentOptions align, float font, Color color)
        {
            var existing = panel.Find("S5_Kicker") as RectTransform;
            TMP_Text t;
            if (existing)
            {
                t = existing.GetComponent<TMP_Text>();
            }
            else
            {
                var go = new GameObject("S5_Kicker", typeof(RectTransform));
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

