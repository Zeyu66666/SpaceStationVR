using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

namespace SpaceStationVR.Interaction
{
    /// <summary>
    /// 失重漂浮 + 防卡死自动召回。
    /// 挂到可抓取配件（电池 / 氧滤芯 / 植物舱）上，会自动补齐 Rigidbody、
    /// Collider 与 XRGrabInteractable，并按手册要求配置物理参数。
    ///
    /// 行为约定：
    /// 1. 开局记录出生坐标并停靠，首次抓取后才自由漂浮；
    /// 2. 松手后不干预舱内位置，仅在距出生点超过有效防丢距离（至少 20 米）时平滑召回；
    /// 3. 召回途中被抓取或入槽立刻停止召回；到达后清空速度；
    /// 4. 提供 ResetProp() 供整局重置（由成员 C 的 RestartMission 调用）。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class ZeroGProp : MonoBehaviour, IXRSelectFilter
    {
        [Header("物理手感（手册固定值，请勿随意改）")]
        [Tooltip("线性阻尼，手册要求 1.2")]
        [SerializeField] private float linearDamping = 1.2f;

        [Tooltip("角阻尼，手册要求 0.8")]
        [SerializeField] private float angularDamping = 0.8f;

        [Header("失重漂浮")]
        [Tooltip("随机自转的角速度范围（度/秒），实际值在正负该范围内取")]
        [SerializeField] private Vector3 spinDegPerSecond = new Vector3(6f, 10f, 8f);

        [Tooltip("开局给一个极轻的线性漂移速度（米/秒）")]
        [SerializeField] private float driftSpeed = 0.02f;

        [Header("防卡死召回")]
        [Tooltip("离出生点超过该距离（米）才开始召回（舱内至少保留 20 米防误触）")]
        [SerializeField] private float recallTriggerDistance = 3.0f;

        // MainStation 内舱对角全长约 17.2 米；仅在真正穿模飞出舱外时兜底召回，
        // 避免玩家把零件带到工位或手动召回后一松手就飞回出生点。
        private const float CabinSafeRecallDistance = 20.0f;

        private float EffectiveRecallTriggerDistance => Mathf.Max(recallTriggerDistance, CabinSafeRecallDistance);

        [Tooltip("召回时的移动速度（米/秒）")]
        [SerializeField] private float recallSpeed = 2.5f;

        [Tooltip("认为已经回到出生点的距离阈值（米）")]
        [SerializeField] private float recallArriveThreshold = 0.05f;

        [Header("交互层防呆（PowerPart / LifePart / BioPart）")]
        [SerializeField] private InteractionLayerMask interactionLayers;

        private Rigidbody body;
        private XRGrabInteractable grab;

        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private bool spawnCaptured;

        private bool isRecalling;
        private bool everGrabbed;
        private bool awaitingPickup;
        private bool restoreThrowOnDetach;
        private bool throwOnDetachBeforeRelease;
        private int releaseFrame;
        private double selectionBlockedUntil = double.NegativeInfinity;

        /// <summary>当前是否被手柄抓住。</summary>
        public bool IsGrabbed
        {
            get
            {
                if (grab == null)
                {
                    return false;
                }

                var selectors = grab.interactorsSelecting;
                for (int i = 0; i < selectors.Count; i++)
                {
                    if (!(selectors[i] is XRSocketInteractor))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>当前是否已经插在某个维修插槽里。</summary>
        public bool IsInserted
        {
            get
            {
                if (grab == null)
                {
                    return false;
                }

                var selectors = grab.interactorsSelecting;
                for (int i = 0; i < selectors.Count; i++)
                {
                    if (selectors[i] is XRSocketInteractor)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>出生点世界坐标，重置与调试时可读。</summary>
        public Vector3 SpawnPosition => spawnPosition;

        /// <summary>出生点停靠态：首次抓取前不漂移、不自动入槽。</summary>
        public bool IsDocked => !everGrabbed;

        /// <summary>当前是否处于召回状态。</summary>
        public bool IsRecalling => isRecalling;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnEnable()
        {
            InteractionSceneResetter.Register(this);
            grab.selectFilters.Add(this);
            grab.selectEntered.AddListener(OnGrabSelected);
            grab.selectExited.AddListener(OnGrabReleased);
        }

        private void OnDisable()
        {
            InteractionSceneResetter.Unregister(this);
            if (grab != null)
            {
                grab.selectFilters.Remove(this);
                grab.selectEntered.RemoveListener(OnGrabSelected);
                grab.selectExited.RemoveListener(OnGrabReleased);
            }

            RestoreThrowOnDetach();
        }

        private void Start()
        {
            CaptureSpawnPointIfNeeded();
            // 首次抓取前停在出生点：不漂移、不自动入槽，玩家不需要先点召回。
            if (body) body.isKinematic = true;
        }

        private void OnGrabSelected(SelectEnterEventArgs args)
        {
            // 同一物理帧内抓起又放下时，FixedUpdate 看不到选中态，也必须立即结束召回。
            CancelRecall();
            if (!(args.interactorObject is XRSocketInteractor)) awaitingPickup = false;
            if (everGrabbed) return;
            everGrabbed = true;
            if (body)
            {
                body.isKinematic = false;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void OnGrabReleased(SelectExitEventArgs args)
        {
            // XRI saves the spawn cradle's kinematic state before the first grab callback.
            // Restore free drift after drop, before XRI applies the hand velocity in LateUpdate.
            if (everGrabbed && !awaitingPickup && body && !grab.isSelected && body.isKinematic)
                body.isKinematic = false;
        }

        private void FixedUpdate()
        {
            // 被抓取或已入槽时不干预使用者手感
            if (IsGrabbed || IsInserted)
            {
                if (isRecalling)
                {
                    CancelRecall();
                }

                return;
            }

            if (!everGrabbed) return;
            if (isRecalling)
            {
                StepRecall();
                return;
            }

            if (spawnCaptured && Vector3.Distance(transform.position, spawnPosition) > EffectiveRecallTriggerDistance)
            {
                BeginRecall();
            }
        }

        private void LateUpdate()
        {
            // XRI 在 LateUpdate 才应用抛出速度，至少等过释放所在帧再恢复配置。
            if (restoreThrowOnDetach && Time.frameCount > releaseFrame)
            {
                RestoreThrowOnDetach();
            }
        }

        // ------------------------------------------------------------------
        // 组件与初始化
        // ------------------------------------------------------------------

        private void EnsureComponents()
        {
            if (body == null)
            {
                body = GetComponent<Rigidbody>();
            }

            if (body != null)
            {
                body.useGravity = false;
                body.drag = linearDamping;
                body.angularDrag = angularDamping;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }

            // 兜底：至少保证有一个简单碰撞体，避免手柄抓不到
            var ownColliders = GetComponentsInChildren<Collider>();
            if (ownColliders == null || ownColliders.Length == 0)
            {
                gameObject.AddComponent<BoxCollider>();
            }

            if (grab == null)
            {
                grab = GetComponent<XRGrabInteractable>();
                if (grab == null)
                {
                    grab = gameObject.AddComponent<XRGrabInteractable>();
                }
            }

            if (grab != null)
            {
                // Velocity Tracking + 松手可抛，防穿模也防"抓起来就掉"
                grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
                grab.throwOnDetach = true;

                if (interactionLayers.value != 0)
                {
                    grab.interactionLayers = interactionLayers;
                }
            }
        }

        private void CaptureSpawnPointIfNeeded()
        {
            if (spawnCaptured)
            {
                return;
            }

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            spawnCaptured = true;
        }

        private void ApplyFloatSpin()
        {
            if (body == null || body.isKinematic)
            {
                return;
            }

            body.velocity = Random.onUnitSphere * driftSpeed;
            body.angularVelocity = new Vector3(
                Random.Range(-spinDegPerSecond.x, spinDegPerSecond.x),
                Random.Range(-spinDegPerSecond.y, spinDegPerSecond.y),
                Random.Range(-spinDegPerSecond.z, spinDegPerSecond.z)) * Mathf.Deg2Rad;
        }

        // ------------------------------------------------------------------
        // 召回
        // ------------------------------------------------------------------

        private void BeginRecall()
        {
            if (isRecalling)
            {
                return;
            }

            isRecalling = true;
            if (body != null && !body.isKinematic)
            {
                // 召回不切换运动学状态，避免 XRI 在抓取时把临时状态保存为松手后的状态。
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            Debug.Log($"[ZeroGProp] {name} 离出生点超过 {EffectiveRecallTriggerDistance:F1} 米，开始召回。", this);
        }

        private void StepRecall()
        {
            Vector3 nextPosition = Vector3.MoveTowards(
                body.position,
                spawnPosition,
                recallSpeed * Time.fixedDeltaTime);

            Quaternion nextRotation = Quaternion.Slerp(
                body.rotation,
                spawnRotation,
                Time.fixedDeltaTime * 6f);

            if (Vector3.Distance(nextPosition, spawnPosition) <= recallArriveThreshold)
            {
                FinishRecall();
                return;
            }

            body.MovePosition(nextPosition);
            body.MoveRotation(nextRotation);
        }

        private void FinishRecall()
        {
            isRecalling = false;
            RestoreSpawnPose();
        }

        private void CancelRecall()
        {
            if (!isRecalling)
            {
                return;
            }

            isRecalling = false;

            Debug.Log($"[ZeroGProp] {name} 召回被打断（被抓取或已入槽）。", this);
        }

        // ------------------------------------------------------------------
        // 对外接口
        // ------------------------------------------------------------------

        /// <summary>
        /// 重新记录出生点（例如在场景里挪过位置后调用）。
        /// </summary>
        public void SetSpawnPoint(Vector3 position, Quaternion rotation)
        {
            spawnPosition = position;
            spawnRotation = rotation;
            spawnCaptured = true;
        }

        /// <summary>
        /// 整局重置：强制释放所有选择，回出生点并清空速度。
        /// </summary>
        public void ResetProp()
        {
            awaitingPickup = false;
            isRecalling = false;
            everGrabbed = false;
            ReleaseSelection();
            CaptureSpawnPointIfNeeded();
            if (body) body.isKinematic = true;
            RestoreSpawnPose();
        }

        // A recalled part may overlap a socket when the operator leans over the rack.
        // Wait for a real hand selection before accepting any socket, even after physics ticks.
        public void PresentForPickup(Vector3 position)
        {
            if (IsGrabbed || IsInserted) return;
            ReleaseSelection();
            isRecalling = false;
            awaitingPickup = true;
            everGrabbed = false;
            body.isKinematic = true;
            body.position = transform.position = position;
        }

        /// <summary>给任务状态机调用的道具复位入口。</summary>
        public void ResetToSpawn() => ResetProp();

        /// <summary>给任务状态机调用的第一阶段复位，释放手柄或插槽选择。</summary>
        public void ReleaseSelection()
        {
            // 出生点已复位时，插槽仍可能保留上一帧的碰撞候选。等物理更新后再允许选中。
            selectionBlockedUntil = Time.fixedTimeAsDouble + Time.fixedDeltaTime;
            var manager = grab != null ? grab.interactionManager : null;
            if (grab != null)
            {
                // Reset may follow socket deselection in the same frame, before XRI's delayed Detach.

                if (!restoreThrowOnDetach)
                {
                    throwOnDetachBeforeRelease = grab.throwOnDetach;
                    restoreThrowOnDetach = true;
                }

                releaseFrame = Time.frameCount;
                grab.throwOnDetach = false;
                if (manager != null && grab.isSelected)
                    manager.CancelInteractableSelection((IXRSelectInteractable)grab);
            }
        }

        bool IXRSelectFilter.canProcess => isActiveAndEnabled;

        bool IXRSelectFilter.Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (Time.fixedTimeAsDouble <= selectionBlockedUntil) return false;
            // VR 射线抓物理零件也受臂长限制：远距离只能点菜单/移动，不能隔舱抓件。
            if (interactor is XRRayInteractor)
            {
                var col = GetComponent<Collider>();
                if (col != null && !PhysicalReach.RayCanReach(interactor.transform, col)) return false;
            }
            // 反向防呆：零件与插槽安装朝向相反时拒绝吸附，交由站点侧给出换向提示。
            if (interactor is XRSocketInteractor socket)
            {
                if (awaitingPickup) return false;
                var attach = socket.attachTransform ? socket.attachTransform : socket.transform;
                if (Quaternion.Angle(transform.rotation, attach.rotation) > 110f) return false;
            }
            return true;
        }

        private void RestoreSpawnPose()
        {
            body.position = spawnPosition;
            body.rotation = spawnRotation;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            if (!body.isKinematic)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void RestoreThrowOnDetach()
        {
            if (restoreThrowOnDetach && grab != null)
            {
                grab.throwOnDetach = throwOnDetachBeforeRelease;
            }

            restoreThrowOnDetach = false;
        }

        private void OnValidate()
        {
            linearDamping = Mathf.Max(0f, linearDamping);
            angularDamping = Mathf.Max(0f, angularDamping);
            recallTriggerDistance = Mathf.Max(0.1f, recallTriggerDistance);
            recallSpeed = Mathf.Max(0.1f, recallSpeed);
            recallArriveThreshold = Mathf.Max(0.001f, recallArriveThreshold);
        }
    }
}
