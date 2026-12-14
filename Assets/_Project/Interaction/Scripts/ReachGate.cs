using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

namespace SpaceStationVR.Interaction
{
    /// <summary>
    /// 给物理按钮/手柄/扶手用的触及过滤器：VR 射线超过臂展、VR 手超过臂长时拒绝选择，
    /// 因此 select/activate 都不会触发；菜单、移动与安全返舱不挂此组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReachGate : MonoBehaviour, IXRSelectFilter
    {
        [SerializeField] private float maxRayDistance = PhysicalReach.RayReach;
        [SerializeField] private float maxHandDistance = PhysicalReach.ArmLength;

        public static event System.Action ReachBlocked;
        static float lastBlockedAt;

        public bool canProcess => isActiveAndEnabled;

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactor == null || interactor is XRSocketInteractor) return true;
            var col = GetComponentInChildren<Collider>();
            if (col == null && interactable != null) col = interactable.transform.GetComponentInChildren<Collider>();
            if (col == null) return true;

            bool reachable = interactor is XRRayInteractor
                ? PhysicalReach.CanReach(interactor.transform, col, maxRayDistance)
                : PhysicalReach.CanReach(interactor.transform, col, maxHandDistance);
            if (reachable && interactor is XRRayInteractor && PhysicalReach.BlockedByWall(interactor.transform, col))
                reachable = false;
            if (!reachable && Time.unscaledTime - lastBlockedAt > .8f)
            {
                lastBlockedAt = Time.unscaledTime;
                ReachBlocked?.Invoke();
            }
            return reachable;
        }

        public static void EnsureOn(XRBaseInteractable interactable)
        {
            if (interactable == null) return;
            var gate = interactable.GetComponent<ReachGate>();
            if (gate == null) gate = interactable.gameObject.AddComponent<ReachGate>();
            var filters = new List<IXRSelectFilter>();
            interactable.selectFilters.GetAll(filters);
            if (!filters.Contains(gate)) interactable.selectFilters.Add(gate);
        }
    }
}
