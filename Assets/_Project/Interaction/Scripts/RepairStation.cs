using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Interaction
{
    /// <summary>
    /// 通用维修工位：插槽吸附 + 按钮重启 + 手柄震动。
    /// 对应成员 B 手册 Prompt B-3，三个工位（能源 / 生保 / 实验舱）共用同一套脚本。
    ///
    /// 判定规则：
    /// 1. 插槽 selectEntered：记录 isModuleInserted 并给手柄一次震动；
    /// 2. 插槽 selectExited：本轮尚未修复成功时清空插入状态；
    /// 3. 按钮按下：以"当前插槽里确实有正确模块"为准，只有有件且本轮未修复才触发一次
    ///    OnStationRepaired，每站每轮只发一次；
    /// 4. ResetStation()：先释放手柄/插槽的选择，再复位配件与按钮，且复位期间屏蔽修复事件。
    /// </summary>
    [DisallowMultipleComponent]
    public class RepairStation : MonoBehaviour
    {
        [Header("工位标识")]
        [SerializeField] private string stationId = "Power";

        [Tooltip("插槽内只允许放对应系统的配件（PowerPart / LifePart / BioPart）")]
        [SerializeField] private InteractionLayerMask acceptedModules;

        [Header("交互铁三角")]
        [Tooltip("工位上的 XRSocketInteractor（球形 Trigger，半径建议 0.25 米起）")]
        [SerializeField] private XRSocketInteractor socket;

        [Tooltip("工位的 Restart / Launch 按钮，需挂 XRSimpleInteractable")]
        [SerializeField] private XRBaseInteractable restartButton;

        [Tooltip("配件吸附后对齐的插槽锚点")]
        [SerializeField] private Transform moduleAttachAnchor;

        [Header("震动反馈")]
        [Range(0f, 1f)]
        [SerializeField] private float hapticAmplitude = 0.5f;

        [SerializeField] private float hapticDuration = 0.2f;

        [Header("事件（成员 C / D 可在此绑定）")]
        [SerializeField] private UnityEvent onStationRepaired = new UnityEvent();

        /// <summary>插槽当前是否插着模块。</summary>
        public bool IsModuleInserted { get; private set; }

        /// <summary>本轮是否已经修复成功（防止重复触发）。</summary>
        public bool HasRepairedThisRound { get; private set; }

        /// <summary>完整模式：必须先完成合闸/锁环/自检，红钮才提交修复。</summary>
        public bool RequireOperationBeforeRepair { get; set; }

        /// <summary>合闸/锁环/自检是否已完成（由 StationOps 维护）。</summary>
        public bool OperationReady { get; set; }

        /// <summary>工位标识，日志与外部查询用。</summary>
        public string StationId => stationId;

        /// <summary>供外部（如成员 C 的状态机）绑定的修复成功事件。</summary>
        public UnityEvent OnStationRepaired => onStationRepaired;

        private bool isResetting;

        private void OnEnable()
        {
            InteractionSceneResetter.Register(this);

            if (socket != null)
            {
                if (moduleAttachAnchor != null)
                {
                    socket.attachTransform = moduleAttachAnchor;
                }

                socket.selectEntered.AddListener(OnSocketSelectEntered);
                socket.selectExited.AddListener(OnSocketSelectExited);
            }

            if (restartButton != null)
            {
                restartButton.activated.AddListener(OnRestartButtonActivated);
                restartButton.selectEntered.AddListener(OnRestartButtonSelected);
            }
        }

        private void OnDisable()
        {
            InteractionSceneResetter.Unregister(this);

            if (socket != null)
            {
                socket.selectEntered.RemoveListener(OnSocketSelectEntered);
                socket.selectExited.RemoveListener(OnSocketSelectExited);
            }

            if (restartButton != null)
            {
                restartButton.activated.RemoveListener(OnRestartButtonActivated);
                restartButton.selectEntered.RemoveListener(OnRestartButtonSelected);
            }
        }

        // ------------------------------------------------------------------
        // 插槽事件
        // ------------------------------------------------------------------

        private void OnSocketSelectEntered(SelectEnterEventArgs args)
        {
            if (isResetting || !IsCompatibleModule(args.interactableObject))
            {
                return;
            }

            IsModuleInserted = true;
            HapticUtil.Pulse(args.interactorObject, hapticAmplitude, hapticDuration);

            Debug.Log($"[RepairStation:{stationId}] 模块 {args.interactableObject.transform.name} 已插入插槽。", this);
        }

        private void OnSocketSelectExited(SelectExitEventArgs args)
        {
            if (isResetting)
            {
                return;
            }

            // 修复成功后保持"已修复"表现，只有启动前拔出才清空插入状态
            if (!HasRepairedThisRound)
            {
                IsModuleInserted = false;
                Debug.Log($"[RepairStation:{stationId}] 启动前模块被拔出，清空插入状态。", this);
            }
        }

        // ------------------------------------------------------------------
        // 按钮事件
        // ------------------------------------------------------------------

        private void OnRestartButtonActivated(ActivateEventArgs args)
        {
            HandleRestartButtonPress(args.interactorObject);
        }

        private void OnRestartButtonSelected(SelectEnterEventArgs args)
        {
            HandleRestartButtonPress(args.interactorObject);
        }

        private void HandleRestartButtonPress(IXRInteractor source)
        {
            if (isResetting || HasRepairedThisRound)
            {
                return;
            }

            var mission = StationMissionManager.Instance;
            if (mission != null && (!mission.IsMissionRunning || mission.IsMissionComplete))
            {
                return;
            }

            if (source != null && restartButton != null)
            {
                var gate = restartButton.GetComponent<ReachGate>();
                float maxRay = gate != null ? gate.MaxRayDistance : PhysicalReach.RayReach;
                var col = restartButton.GetComponentInChildren<Collider>();
                if (col != null)
                {
                    bool canReach = source is XRRayInteractor ray
                        ? PhysicalReach.CanReach(ray.transform, col, maxRay) && !PhysicalReach.BlockedByWall(ray.transform, col)
                        : PhysicalReach.HandCanReach(source.transform, col);
                    if (!canReach) return;
                }
            }

            var module = socket != null ? socket.firstInteractableSelected : null;
            if (!IsCompatibleModule(module))
            {
                Debug.Log($"[RepairStation:{stationId}] 插槽内没有正确的模块，修复失败。", this);
                return;
            }

            if (RequireOperationBeforeRepair && !OperationReady)
            {
                Debug.Log($"[RepairStation:{stationId}] 还未完成合闸/锁环/自检，红钮只做提示。", this);
                return;
            }

            IsModuleInserted = true;
            HasRepairedThisRound = true;

            HapticUtil.Pulse(source, hapticAmplitude, hapticDuration);

            Debug.Log($"[RepairStation:{stationId}] 模块就位，重启成功，OnStationRepaired 触发。", this);
            onStationRepaired?.Invoke();
        }

        private bool IsCompatibleModule(IXRSelectInteractable module)
        {
            return module != null && (module.interactionLayers.value & acceptedModules.value) != 0;
        }

        // ------------------------------------------------------------------
        // 对外接口
        // ------------------------------------------------------------------

        /// <summary>供编辑器一键搭建脚本调用，运行时等价于在 Inspector 里拖引用。</summary>
        public void Bind(XRSocketInteractor socketInteractor, XRBaseInteractable button, string id,
            InteractionLayerMask modulesMask, Transform attachAnchor = null)
        {
            socket = socketInteractor;
            restartButton = button;
            stationId = string.IsNullOrEmpty(id) ? stationId : id;
            acceptedModules = modulesMask;
            moduleAttachAnchor = attachAnchor;
            if (socket != null && attachAnchor != null)
            {
                socket.attachTransform = attachAnchor;
            }
        }

        /// <summary>
        /// 整局重置：先释放插槽/手柄上的选择，再把配件送回出生点，复位按钮与状态。
        /// 复位过程中 isResetting = true，屏蔽修复事件，避免重置瞬间误触发。
        /// </summary>
        public void ResetStation()
        {
            if (isResetting)
            {
                return;
            }

            isResetting = true;
            try
            {
                var module = socket != null ? socket.firstInteractableSelected : null;
                var moduleProp = module?.transform.GetComponentInParent<ZeroGProp>();
                if (moduleProp != null)
                {
                    moduleProp.ResetProp();
                }
                else
                {
                    ReleaseSocketSelection();
                }
            }
            finally
            {
                IsModuleInserted = false;
                HasRepairedThisRound = false;
                isResetting = false;
            }

            Debug.Log($"[RepairStation:{stationId}] 已复位（配件、插槽、按钮、修复标记）。", this);
        }

        /// <summary>松开插槽当前选择（供外部流程在重置前单独调用）。</summary>
        public void ReleaseSocketSelection()
        {
            if (socket == null || !socket.hasSelection)
            {
                return;
            }

            var module = socket.firstInteractableSelected;
            var manager = socket.interactionManager;
            if (module != null && manager != null)
            {
                manager.SelectExit(socket, module);
            }

            IsModuleInserted = false;
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(stationId))
            {
                stationId = name;
            }
        }
    }

    /// <summary>
    /// 手柄触觉工具：优先震动手持按键的那只手，拿不到时震所有已注册手柄。
    /// </summary>
    public static class HapticUtil
    {
        public static void Pulse(IXRInteractor source, float amplitude, float duration)
        {
            if (source is XRBaseControllerInteractor controllerInteractor)
            {
                var controller = controllerInteractor.xrController;
                if (controller != null)
                {
                    controller.SendHapticImpulse(amplitude, duration);
                    return;
                }
            }

            PulseAll(amplitude, duration);
        }

        public static void PulseAll(float amplitude, float duration)
        {
            var controllers = Object.FindObjectsOfType<XRBaseController>();
            for (int i = 0; i < controllers.Length; i++)
            {
                if (controllers[i] != null)
                {
                    controllers[i].SendHapticImpulse(amplitude, duration);
                }
            }
        }
    }

    /// <summary>
    /// 独立测试场景的全局复位入口。任务状态机也可以通过工位和配件的公开方法分阶段复位。
    /// </summary>
    public static class InteractionSceneResetter
    {
        private static readonly List<RepairStation> Stations = new List<RepairStation>();
        private static readonly List<ZeroGProp> Props = new List<ZeroGProp>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistries()
        {
            Stations.Clear();
            Props.Clear();
        }

        public static void Register(RepairStation station)
        {
            if (station != null && !Stations.Contains(station))
            {
                Stations.Add(station);
            }
        }

        public static void Unregister(RepairStation station)
        {
            Stations.Remove(station);
        }

        public static void Register(ZeroGProp prop)
        {
            if (prop != null && !Props.Contains(prop))
            {
                Props.Add(prop);
            }
        }

        public static void Unregister(ZeroGProp prop)
        {
            Props.Remove(prop);
        }

        /// <summary>
        /// 整局重置：先释放配件的选择，再清空工位状态并复位所有配件。
        /// 返回被复位的工位数量，便于日志核对。
        /// </summary>
        public static int ResetAllInteractions()
        {
            for (int i = 0; i < Props.Count; i++)
            {
                if (Props[i] != null)
                {
                    Props[i].ReleaseSelection();
                }
            }

            for (int i = 0; i < Stations.Count; i++)
            {
                if (Stations[i] != null)
                {
                    Stations[i].ResetStation();
                }
            }

            for (int i = 0; i < Props.Count; i++)
            {
                if (Props[i] != null)
                {
                    Props[i].ResetProp();
                }
            }

            return Stations.Count;
        }
    }
}
