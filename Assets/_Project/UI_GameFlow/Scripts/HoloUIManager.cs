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

        bool subscribed;
        int lastOpened = -1;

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
                if (n == "Btn_Start") b.onClick.AddListener(OnClickStart);
                else if (n == "Btn_Assay") b.onClick.AddListener(OnClickAssay);
                else if (n.StartsWith("Btn_CloseScience")) b.onClick.AddListener(OnClickCloseScience);
            }
        }

        // ---------------------------------------------------------------- 按钮
        public void OnClickStart()
        {
            if (mission == null) return;
            mission.StartMission();
            if (welcomePanel != null) welcomePanel.SetActive(false);
            if (resultPanel != null) resultPanel.SetActive(false);
            if (hudPanel != null) hudPanel.SetActive(true);
            RefreshAll();
            StartCoroutine(RebuildRaycaster());
        }

        public void OnClickAssay()
        {
            if (mission == null) return;
            mission.RestartMission();
            mission.StartMission();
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
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
            StartCoroutine(RebuildRaycaster());
        }

        // ---------------------------------------------------------------- 事件
        void OnPowerFixed() => PopupFix(0);
        void OnLifeFixed() => PopupFix(1);
        void OnBioFixed() => PopupFix(2);

        void OnAllFixed()
        {
            ShowResult();
            StartCoroutine(RebuildRaycaster());
        }

        void PopupFix(int index)
        {
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(i == index);
            lastOpened = index;
            RefreshAll();
            RefreshStateVisibility();
            StartCoroutine(RebuildRaycaster());
        }

        void RefreshStateVisibility()
        {
            for (int i = 0; i < sciencePanels.Length; i++)
                if (sciencePanels[i] != null && sciencePanels[i].activeSelf && i != lastOpened)
                    sciencePanels[i].SetActive(false);
        }

        void Update()
        {
            if (mission == null) return;
            if (timerText != null)
            {
                if (!mission.IsMissionRunning) timerText.text = "计时 --:--";
                else
                {
                    float t = mission.ElapsedSeconds;
                    timerText.text = string.Format("已用时 {0:00}:{1:00}", Mathf.FloorToInt(t / 60f), Mathf.FloorToInt(t % 60f));
                }
            }
            if (resultPanel != null && resultPanel.activeSelf) ShowResult();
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
            bool[] states = { mission.IsPowerFixed, mission.IsLifeFixed, mission.IsBioFixed };
            var texts = new[] { powerStateText, lifeStateText, bioStateText };
            int done = 0;
            for (int i = 0; i < 3; i++)
            {
                if (states[i]) done++;
                if (texts[i] == null) continue;
                string hex = states[i] ? okColorHex : faultColorHex;
                string label = states[i] ? "运行正常" : "故障待修";
                texts[i].text = string.Format("{0}\n<size=70%><color={1}>{2}</color></size>", SystemNames[i], hex, label);
            }
            if (progressText != null) progressText.text = string.Format("巡检进度 {0}/3", done);
        }

        void ShowResult()
        {
            if (mission == null || resultTitleText == null) return;
            if (!mission.IsMissionComplete)
            {
                resultTitleText.text = "巡检进行中";
                if (resultDetailText != null)
                    resultDetailText.text = string.Format("完成进度 {0}/3\n继续修复剩余故障系统。", mission.FixedCount);
                return;
            }
            bool s = mission.Grade == "S";
            resultTitleText.text = s ? "评级 S · 星穹巡检官" : "评级 A · 见习巡检员";
            if (resultDetailText != null)
                resultDetailText.text = string.Format("总耗时 {0:F1} 秒\n航天科普徽章：空间站运行守护者\n{1}",
                    mission.TotalTime,
                    s ? "三系统全部恢复，站内环境稳定。" : "完成巡检，保持节奏可在 120 秒内挑战 S 级。");
        }
    }
}
