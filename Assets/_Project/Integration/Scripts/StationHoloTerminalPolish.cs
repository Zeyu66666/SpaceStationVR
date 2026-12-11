using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 全息终端层叠清晰度守护组件（挂载在 MainStation 的 Station_HoloTerminal 实例上，不修改成员 C 源码）：
    /// 当结算面板（Panel_Result）或任意科普卡片弹出覆盖在巡检主界面（Panel_HUD）上方时，
    /// 通过 CanvasGroup 自动淡隐底层 Panel_HUD（保持其 activeSelf 完整不破坏状态机/验证断言），
    /// 彻底杜绝世界空间同平面 TMP 文字穿插重影。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationHoloTerminalPolish : MonoBehaviour
    {
        private HoloUIManager holoUI;
        private CanvasGroup hudCanvasGroup;

        private void Awake()
        {
            ResolveRefs();
        }

        private void ResolveRefs()
        {
            if (holoUI == null) holoUI = GetComponent<HoloUIManager>();
            if (holoUI != null && holoUI.hudPanel != null && hudCanvasGroup == null)
            {
                hudCanvasGroup = holoUI.hudPanel.GetComponent<CanvasGroup>();
                if (hudCanvasGroup == null)
                {
                    hudCanvasGroup = holoUI.hudPanel.AddComponent<CanvasGroup>();
                }
            }
        }

        private void LateUpdate()
        {
            ResolveRefs();
            if (holoUI == null || hudCanvasGroup == null) return;

            bool overlayVisible = holoUI.resultPanel != null && holoUI.resultPanel.activeSelf;
            if (!overlayVisible && holoUI.sciencePanels != null)
            {
                for (int i = 0; i < holoUI.sciencePanels.Length; i++)
                {
                    if (holoUI.sciencePanels[i] != null && holoUI.sciencePanels[i].activeSelf)
                    {
                        overlayVisible = true;
                        break;
                    }
                }
            }

            float targetAlpha = overlayVisible ? 0f : 1f;
            if (!Mathf.Approximately(hudCanvasGroup.alpha, targetAlpha))
            {
                hudCanvasGroup.alpha = targetAlpha;
                hudCanvasGroup.interactable = !overlayVisible;
                hudCanvasGroup.blocksRaycasts = !overlayVisible;
            }
        }
    }
}
