using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    public enum EVAHandrailRole
    {
        ExteriorHandrail = 0,
        AirlockLadder = 1,
        RoboticArmMount = 2,
        AirlockReturn = 3
    }

    /// <summary>
    /// 挂在 12 根舱外金色扶手（EVA_Handrail_01~12）、气闸爬梯与机械臂脚限位器上：
    /// - 抓取（Select）用于双手抓扶手攀爬，并触发真空骨传导闷响与手柄震动；
    /// - 射线点击（Activate）用于安全锚点定向跃迁或进出气闸/上机械臂。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAHandrail : MonoBehaviour
    {
        [SerializeField] private EVAHandrailRole role = EVAHandrailRole.ExteriorHandrail;
        [SerializeField] private Transform anchorTransform;
        [SerializeField] private XRSimpleInteractable interactable;
        [SerializeField] private string displayLabel = "舱外金色扶手";

        public EVAHandrailRole Role => role;
        public Transform AnchorTransform => anchorTransform != null ? anchorTransform : transform;
        public XRSimpleInteractable Interactable => interactable;
        public string DisplayLabel => displayLabel;

        public event Action<EVAHandrail, SelectEnterEventArgs> GrabStarted;
        public event Action<EVAHandrail, SelectExitEventArgs> GrabEnded;
        public event Action<EVAHandrail, ActivateEventArgs> AnchorActivated;

        public void Bind(EVAHandrailRole handrailRole, Transform anchor, XRSimpleInteractable simpleInteractable, string label)
        {
            role = handrailRole;
            anchorTransform = anchor;
            interactable = simpleInteractable;
            displayLabel = string.IsNullOrEmpty(label) ? name : label;
        }

        private void Awake()
        {
            if (interactable == null) interactable = GetComponent<XRSimpleInteractable>();
        }

        private void OnEnable()
        {
            if (interactable == null) return;
            interactable.selectEntered.AddListener(OnSelectEntered);
            interactable.selectExited.AddListener(OnSelectExited);
            interactable.activated.AddListener(OnActivated);
        }

        private void OnDisable()
        {
            if (interactable == null) return;
            interactable.selectEntered.RemoveListener(OnSelectEntered);
            interactable.selectExited.RemoveListener(OnSelectExited);
            interactable.activated.RemoveListener(OnActivated);
        }

        private void OnSelectEntered(SelectEnterEventArgs args) => GrabStarted?.Invoke(this, args);
        private void OnSelectExited(SelectExitEventArgs args) => GrabEnded?.Invoke(this, args);
        private void OnActivated(ActivateEventArgs args) => AnchorActivated?.Invoke(this, args);
    }
}
