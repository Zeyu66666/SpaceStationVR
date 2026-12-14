using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内 20 根蓝色扶手的轻量交互锚点（挂在 SpaceStation_Interior 下的 Handrail_* 上）。
    /// VR 中手柄抓拉可像《Mission: ISS》一样借力飘行；电脑试玩左键点击可平滑飘到扶手旁抓稳制动。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationInteriorHandrail : MonoBehaviour
    {
        [SerializeField] private XRSimpleInteractable interactable;
        [SerializeField] private string displayLabel = "舱内蓝色扶手";

        public XRSimpleInteractable Interactable => interactable;
        private Collider cachedCollider;
        public Collider ContactCollider => cachedCollider ? cachedCollider : (cachedCollider = GetComponentInChildren<Collider>());
        public string DisplayLabel => displayLabel;

        public event Action<StationInteriorHandrail, SelectEnterEventArgs> GrabStarted;
        public event Action<StationInteriorHandrail, SelectExitEventArgs> GrabEnded;
        public event Action<StationInteriorHandrail, ActivateEventArgs> AnchorActivated;

        public void Bind(XRSimpleInteractable simple, string label)
        {
            interactable = simple;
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
