using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace StarPatrol.UI
{
    /// <summary>
    /// 3D 全息终端 UI 控制（成员 C）。
    /// 不用 emoji 状态灯（黑体没有 emoji 字形，Pico 真机会显示成方块），状态用富文本颜色表示。
    /// 触屏/鼠标在没有 XR 模拟器时也能点，方便 0 基础自测。
    /// </summary>
    [DisallowMultipleComponent]
    public class HoloUIManager : MonoBehaviour
    {
        [Header("引用")]
        public StationMissionManager mission;

        [Header("页签")]
        public GameObject welcomePanel;
        public GameObject hudPanel;
        public GameObject resultPanel;

        [Header("主界面")]
        public TMP_Text powerStateText;
        public TMP_Text lifeStateText;
        public TMP_Text bioStateText;
        public TMP_Text timerText;
        public TMP_Text progressText;

        [Header("科普卡片：能源 / 环控生保 / 微重力实验")]
        public GameObject[] sciencePanels = new GameObject[3];

        [Header("结算")]
        public TMP_Text resultTitleText;
        public TMP_Text resultDetailText;

        [Header("配色")]
        public string okColorHex = "#5CFF9D";
        public string faultColorHex = "#FF5A5A";

        static readonly string[] SystemNames = { "能源系统", "环控生保系统" , "微重力实验舱" };

        public bool orbitDisplay { get; internal set; }
        bool subscribed;
        int lastOpened = -1;
        readonly System.Collections.Generic.Queue<int> pending = new System.Collections.Generic.Queue<int>();
        int lastProgress = -1;
        int lastStageHash = -1;
        bool hasAirlock;
        GameObject scienceHint;
        TMP_Text scienceHintText;
        readonly bool[] scienceUnlocked = new bool[3];
        readonly bool[] scienceRead = new bool[3];
        int timerTick = -1;
        int hintIndex = -1;

        void Start()
        {
            hasAirlock = GetComponent<SpaceStationVR.Dawn.PatrolRoute>() != null;
            if (!hasAirlock || !welcomePanel) return;
            if (progressText)
            {
                progressText.fontSize = 27;
                progressText.rectTransform.sizeDelta = new Vector2(680,56);
            }
            var source = welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>();
            if (!source) return;
            var compact = Instantiate(source,source.transform.parent);
            compact.name = "Btn_ShortPatrol";
            compact.onClick = new Button.ButtonClickedEvent();
            compact.onClick.AddListener(OnClickStart);
            source.onClick.RemoveListener(OnClickStart);
            source.onClick.AddListener(OnClickFullPatrol);
            foreach (var btn in new[]{source,compact})
            {
                var rt = (RectTransform)btn.transform;
                rt.anchoredPosition = new Vector2(btn == source ? -150 : 150,-124);
                rt.sizeDelta = new Vector2(266,72);
                btn.GetComponentInChildren<TMP_Text>(true).text = btn == source ? "完整巡检" : "舱内演示";
            }
            foreach (var text in welcomePanel.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.name == "Text_Intro") text.text = "早上好，巡检官。三处系统告警。\n核对故障码，取件修复，再出舱检查三处设备。";
                if (text.name == "Text_Hint") text.text = "选择蓝色扶手移动    /    抓住后松手滑行";
            }
            BuildScienceHint();
        }

        void Awake()
        {
            BindButtons();
        }

        void OnEnable() { Subscribe(); }

        void OnDisable() { Unsubscribe(); }

        void Subscribe()
        {
            if (subscribed || mission == null) return;
            mission.OnPowerFixedEvent.AddListener(OnPowerFixed);
            mission.OnLifeFixedEvent.AddListener(OnLifeFixed);
            mission.OnBioFixedEvent.AddListener(OnBioFixed);
            mission.OnAllFixedEvent.AddListener(OnAllFixed);
            mission.OnMissionResetEvent.AddListener(RefreshAll);
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (!subscribed || mission == null) return;
            mission.OnPowerFixedEvent.RemoveListener(OnPowerFixed);
            mission.OnLifeFixedEvent.RemoveListener(OnLifeFixed);
            mission.OnBioFixedEvent.RemoveListener(OnBioFixed);
            mission.OnAllFixedEvent.RemoveListener(OnAllFixed);
            mission.OnMissionResetEvent.RemoveListener(RefreshAll);
            subscribed = false;
        }

        /// <summary>按物体名自动连 onClick；重复调用不会重复绑定</summary>
        public void BindButtons()
        {
            foreach (var b in GetComponentsInChildren<Button>(true))
            {
                b.onClick.RemoveAllListeners();
                string n = b.gameObject.name;
                if (n == "Btn_Start")
                {
                    if (hasAirlock) b.onClick.AddListener(OnClickFullPatrol);
                    else b.onClick.AddListener(OnClickStart);
                }
                else if (n == "Btn_ShortPatrol") b.onClick.AddListener(OnClickStart);
                else if (n == "Btn_Assay") b.onClick.AddListener(OnClickAssay);
                else if (n.StartsWith("Btn_CloseScience")) b.onClick.AddListener(OnClickCloseScience);
            }
        }

        // ---------------------------------------------------------------- 按钮
        public void OnClickStart()
        {
            if (mission == null) return;
            Begin(false);
        }

        public void OnClickFullPatrol()
        {
            if (mission == null) mission = StationMissionManager.Instance;
            if (mission == null) return;
            Begin(hasAirlock);
        }

        void Begin(bool full)
        {
            if (mission == null) mission = StationMissionManager.Instance;
            if (mission == null || mission.IsMissionRunning) return;
            if (full) mission.StartFullPatrol();
            else mission.StartMission();
            if (welcomePanel != null) welcomePanel.SetActive(false);
            if (resultPanel != null) resultPanel.SetActive(false);
            if (hudPanel != null) hudPanel.SetActive(true);
            RefreshAll();
            StartCoroutine(RebuildRaycaster());
        }

        public void OnClickAssay()
        {
            if (mission == null) return;
            bool full = mission.FullPatrol;
            mission.RestartMission();
            SpaceStationVR.Dawn.OrbitMenu.Current?.ResetRigForNewShift();
            if (full) mission.StartFullPatrol(); else mission.StartMission();
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
            lastOpened = -1;
            if (resultPanel != null) resultPanel.SetActive(false);
            if (welcomePanel != null) welcomePanel.SetActive(false);
            if (hudPanel != null) hudPanel.SetActive(true);
            RefreshAll();
            StartCoroutine(RebuildRaycaster());
        }

        public void OnClickCloseScience()
        {
            if (mission && lastOpened >= 0 && lastOpened < sciencePanels.Length)
            {
                int index = lastOpened;
                if (sciencePanels[index] != null) sciencePanels[index].SetActive(false);
                if (!scienceRead[index])
                {
                    scienceRead[index] = true;
                    mission.ReadCard();
                }
                lastOpened = -1;
                hintIndex = -1;
                ShowScienceHint("科普已读：" + SystemNames[index] + "（终端可回看）");
            }
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
            StartCoroutine(RebuildRaycaster());
        }

        // ---------------------------------------------------------------- 事件
        void OnPowerFixed() => UnlockScience(0);
        void OnLifeFixed() => UnlockScience(1);
        void OnBioFixed() => UnlockScience(2);

        void OnAllFixed()
        {
            if (mission.IsMissionComplete) ShowResult();
            else if (mission.FullPatrol)
            {
                SetHudTitle("三站恢复。到穹顶开窗，确认太阳翼根部");
                ShowScienceHint("下一步：抵近穹顶开窗 · 侧屏会显示 A 路");
            }
            StartCoroutine(RebuildRaycaster());
        }

        void UnlockScience(int index)
        {
            RefreshAll();
            if (index < 0 || index >= 3 || sciencePanels[index] == null) return;
            if (scienceUnlocked[index]) return;
            scienceUnlocked[index] = true;
            hintIndex = index;
            ShowScienceHint("科普已解锁：" + SystemNames[index] + " · 可展开");
        }

        public bool ScienceHintVisible => scienceHint && scienceHint.activeSelf;
        public int ScienceHintIndex => hintIndex;
        public bool IsScienceOpen(int i) => i >= 0 && i < sciencePanels.Length && sciencePanels[i] && sciencePanels[i].activeSelf;

        public void OnClickExpandScience()
        {
            if (hintIndex < 0 || hintIndex >= 3 || sciencePanels[hintIndex] == null) return;
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(i == hintIndex);
            lastOpened = hintIndex;
            if (scienceHint) scienceHint.SetActive(false);
            StartCoroutine(RebuildRaycaster());
        }

        void SetHudTitle(string text)
        {
            if (orbitDisplay) return;
            if (!hudPanel) return;
            var title = hudPanel.transform.Find("Text_HUDTitle");
            if (title) title.GetComponent<TMP_Text>().text = text;
        }

        void BuildScienceHint()
        {
            if (!hudPanel || !progressText || scienceHint) return;
            var root = new GameObject("ScienceHint", typeof(RectTransform));
            root.transform.SetParent(hudPanel.transform, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-26f, 26f);
            rect.sizeDelta = new Vector2(430f, 96f);
            var bg = root.AddComponent<Image>();
            bg.color = new Color(.015f, .05f, .075f, .9f);
            bg.raycastTarget = false;
            scienceHintText = Instantiate(progressText, root.transform, false);
            scienceHintText.name = "ScienceHintText";
            scienceHintText.fontSize = 21;
            scienceHintText.alignment = TextAlignmentOptions.Left;
            scienceHintText.rectTransform.anchorMin = Vector2.zero;
            scienceHintText.rectTransform.anchorMax = Vector2.one;
            scienceHintText.rectTransform.offsetMin = new Vector2(12f, 30f);
            scienceHintText.rectTransform.offsetMax = new Vector2(-12f, -8f);
            scienceHintText.raycastTarget = false;
            var source = hudPanel.transform.Find("Btn_Assay");
            if (source)
            {
                var expand = Instantiate(source.GetComponent<Button>(), root.transform);
                expand.name = "Btn_ExpandScience";
                expand.onClick = new Button.ButtonClickedEvent();
                expand.onClick.AddListener(OnClickExpandScience);
                var er = (RectTransform)expand.transform;
                er.anchorMin = er.anchorMax = new Vector2(1f, 0f);
                er.pivot = new Vector2(1f, 0f);
                er.anchoredPosition = new Vector2(-10f, 6f);
                er.sizeDelta = new Vector2(96f, 30f);
                var label = expand.GetComponentInChildren<TMP_Text>(true);
                if (label) { label.text = "展开"; label.fontSize = 20; }
            }
            root.SetActive(false);
            scienceHint = root;
        }

        void ShowScienceHint(string text)
        {
            // 默认游玩不弹科普小提示；卡片仍可解锁，由玩家自行查看。
            if (scienceHint) scienceHint.SetActive(false);
        }

        void Update()
        {
            if (mission == null) return;
            int stageHash = (int)mission.GetStage(0) * 100 + (int)mission.GetStage(1) * 10 + (int)mission.GetStage(2);
            if (stageHash != lastStageHash)
            {
                lastStageHash = stageHash;
                RefreshAll();
            }
            if (mission.FullPatrol)
            {
                int progress = mission.Diagnosed * 4 + mission.CheckpointsCompleted;
                if (progress != lastProgress) { lastProgress = progress; RefreshAll(); }
            }
            if (timerText != null && (!orbitDisplay || (hudPanel && hudPanel.activeSelf && (int)mission.ElapsedSeconds != timerTick)))
            {
                timerTick=(int)mission.ElapsedSeconds;
                if (!mission.IsMissionRunning) timerText.text = "计时 --:--";
                else
                {
                    float t = mission.ElapsedSeconds;
                    timerText.text = string.Format("已用时 {0:00}:{1:00}", Mathf.FloorToInt(t / 60f), Mathf.FloorToInt(t % 60f));
                }
            }
            if (resultPanel != null && resultPanel.activeSelf && !orbitDisplay) ShowResult();
        }

        /// <summary>World Space Canvas 增删子物体后，让射线投射组件重建内部缓存（否则点不到新出现的按钮）</summary>
        IEnumerator RebuildRaycaster()
        {
            yield return null;
            foreach (var rc in GetComponents<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>())
                if (rc != null) rc.enabled = true;
            foreach (var rc in GetComponents<GraphicRaycaster>()) rc.enabled = true;
        }

        public void RefreshAll()
        {
            if (mission == null) return;
            if (!mission.IsMissionRunning)
            {
                if (hudPanel)
                {
                    var title = hudPanel.transform.Find("Text_HUDTitle");
                    if (title) title.GetComponent<TMP_Text>().text = orbitDisplay?"飞控日志":"巡检主界面";
                }
                timerTick=-1;
                pending.Clear();
                lastOpened = lastProgress = -1;
                hintIndex = -1;
                for (int i = 0; i < 3; i++)
                {
                    scienceUnlocked[i] = scienceRead[i] = false;
                    if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
                }
                if (scienceHint) scienceHint.SetActive(false);
            }
            bool[] states = { mission.IsPowerFixed, mission.IsLifeFixed, mission.IsBioFixed };
            var texts = new[] { powerStateText, lifeStateText, bioStateText };
            var stages = new[] { mission.GetStage(0), mission.GetStage(1), mission.GetStage(2) };
            int done = 0;
            for (int i = 0; i < 3; i++)
            {
                if (states[i]) done++;
                if (texts[i] == null) continue;
                string hex = states[i] ? okColorHex : faultColorHex;
                string label = states[i] ? "运行正常" : "故障待修";
                if (!states[i])
                {
                    if (stages[i] == StationMissionManager.StationStage.Ready)
                        label = "已就绪";
                    else if (stages[i] == StationMissionManager.StationStage.Inserted)
                        label = "已接入";
                    else if (mission.FullPatrol && mission.IsDiagnosed(i))
                        label = "待处理";
                }
                texts[i].text = string.Format("{0}\n<size=70%><color={1}>{2}</color></size>", SystemNames[i], hex, label);
            }
            if (progressText != null) progressText.text = mission.FullPatrol ?
                $"排查 {(mission.IsDiagnosed(0)?1:0)+(mission.IsDiagnosed(1)?1:0)+(mission.IsDiagnosed(2)?1:0)}/3    修复 {done}/3    舱外 {mission.CheckpointsCompleted}/3" :
                string.Format("巡检进度 {0}/3", done);
        }

        void ShowResult()
        {
            // The expedition console signs the report once, after the window or airlock has settled.
            if (orbitDisplay) return;
            if (mission == null || resultTitleText == null) return;
            if (!mission.IsMissionComplete)
            {
                resultTitleText.text = "巡检进行中";
                if (resultDetailText != null)
                    resultDetailText.text = string.Format("完成进度 {0}/3\n继续修复剩余故障系统。", mission.FixedCount);
                return;
            }
            if (welcomePanel != null) welcomePanel.SetActive(false);
            if (hudPanel != null) hudPanel.SetActive(false);
            for (int i = 0; i < sciencePanels.Length; i++) if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
            if (mission.FullPatrol)
            {
                resultTitleText.text = "晨班交接完成";
                var inspect4 = FindObjectOfType<SpaceStationVR.EVA.EVAInspectController>();
                var stage4 = FindObjectOfType<SpaceStationVR.EVA.EVAStage4Controller>();
                string[] names = { "机械臂脚限位器", "太阳翼供电根部", "穹顶隔热盖板" };
                var doneNames = new System.Collections.Generic.List<string>();
                var missNames = new System.Collections.Generic.List<string>();
                for (int i = 0; i < 3; i++)
                {
                    bool done = inspect4 != null ? inspect4.IsCompleted(i) : mission.CheckpointsCompleted > i;
                    (done ? doneNames : missNames).Add(names[i]);
                }
                bool complete = mission.CheckpointsCompleted >= 3;
                string missing = complete
                    ? "已安全返舱 · 舱外核查 3/3"
                    : "已安全返舱 · 待交接 " + (3 - mission.CheckpointsCompleted) + " 项：" + string.Join("、", missNames);
                string route = (stage4 != null && stage4.SolarStable)
                    ? (mission.IsPowerFixed ? "舱内 P-01 已复电，太阳翼 A 路供电稳定" : "太阳翼 A 路供电稳定")
                    : "太阳翼 A 路待复核";
                string doneLine = doneNames.Count > 0 ? "已完成：" + string.Join("、", doneNames) : "已完成：无";
                float transfer = Mathf.Max(0f, mission.TotalTime - mission.IndoorTime - mission.EvaTime);
                string counts = complete
                    ? $"舱内恢复 {mission.FixedCount}/3"
                    : $"舱外核查 {mission.CheckpointsCompleted}/3 · 舱内恢复 {mission.FixedCount}/3";
                if (resultDetailText) resultDetailText.text =
                    missing + "\n" + route + "\n" + doneLine +
                    "\n" + counts +
                    $"\n舱内修复 {mission.IndoorTime:F0} 秒 · 舱外巡检 {mission.EvaTime:F0} 秒" +
                    $"\n转场整备 {transfer:F0} 秒 · 总用时 {mission.TotalTime:F0} 秒";
                return;
            }
            resultTitleText.text = "舱内值守已交接";
            if (resultDetailText != null)
                resultDetailText.text = string.Format("三系统全部恢复，站内环境稳定。\n本次用时 {0:F0} 秒\n科普徽章 {1}/3",
                    mission.TotalTime, mission.CardsRead);
        }
    }
}
