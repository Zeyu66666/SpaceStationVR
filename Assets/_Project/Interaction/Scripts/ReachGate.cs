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

        public float MaxRayDistance => maxRayDistance;
        public static event System.Action ReachBlocked;
        public static event System.Action<IXRSelectInteractable, float> ReachBlockedTarget;
        static float lastBlockedAt;

        public bool canProcess => isActiveAndEnabled;

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactor == null || interactor is XRSocketInteractor) return true;
            var col = GetComponentInChildren<Collider>();
            if (col == null && interactable != null) col = interactable.transform.GetComponentInChildren<Collider>();
            if (col == null) return true;

            float dist = PhysicalReach.DistanceTo(col, interactor.transform.position);
            bool reachable = interactor is XRRayInteractor
                ? dist <= maxRayDistance
                : dist <= maxHandDistance;
            if (reachable && interactor is XRRayInteractor && PhysicalReach.BlockedByWall(interactor.transform, col))
                reachable = false;
            if (!reachable && interactor.isSelectActive && Time.unscaledTime - lastBlockedAt > .8f)
            {
                lastBlockedAt = Time.unscaledTime;
                ReachBlocked?.Invoke();
                ReachBlockedTarget?.Invoke(interactable, dist);
            }
            return reachable;
        }

        public static void EnsureOn(XRBaseInteractable interactable, float? maxRay = null)
        {
            if (interactable == null) return;
            var gate = interactable.GetComponent<ReachGate>();
            if (gate == null) gate = interactable.gameObject.AddComponent<ReachGate>();
            if (maxRay.HasValue) gate.maxRayDistance = maxRay.Value;
            var filters = new List<IXRSelectFilter>();
            interactable.selectFilters.GetAll(filters);
            if (!filters.Contains(gate)) interactable.selectFilters.Add(gate);
        }
    }
}
