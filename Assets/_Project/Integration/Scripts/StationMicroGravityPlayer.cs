using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内真实微重力悬浮、扶手/蹬壁借力飘行与全舱物理防穿模系统（支持 VR 与 PC）：
    /// 1. 头部球体（0.27m）+ 躯干球体（0.24m）真实物理 SphereCast + ClosestPoint 防穿模与顺滑贴壁滑移，
    ///    彻底杜绝相机穿入八角斜顶、顶棚储物柜、起居舱睡眠舱隔墙与机柜；
    /// 2. 默认启用「真实微重力 · 扶手/蹬壁借力」模式：悬空无支点时无法凭空喷气直飞，需抓取/点击全舱 30+ 根天和蓝扶手
    ///    或贴壁借力推送/按 Space 蹬壁弹射，配合低空气阻尼（0.24）实现真实空间站失重滑行；随时可按 V 切换自由演示模式；
    /// 3. 出舱（SpaceStation_Interior 隐藏）时自动休眠并同步关闭内舱碰撞盒与舱内失重摆件，绝不干扰 EVA 舱外漫步。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationMicroGravityPlayer : MonoBehaviour
    {
        [Header("核心引用")]
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private GameObject spaceStationInterior;
        [SerializeField] private GameObject cabinBoundaryRoot;
        [SerializeField] private GameObject ambientZeroGPropsRoot;

        [Header("真实微重力（扶手/蹬壁借力）参数")]
        [SerializeField] private bool realisticZeroGMode = true;
        [SerializeField] private float realisticWallAccel = 2.45f;
        [SerializeField] private float realisticMaxSpeed = 1.45f;
        [SerializeField] private float realisticLinearDrag = 0.24f;
        [SerializeField] private float midAirSwimAccel = 0.18f;
        [SerializeField] private float midAirMaxSwimSpeed = 0.24f;
        [SerializeField] private float pushOffImpulseSpeed = 1.38f;
        [SerializeField] private float leverageReachRadius = 0.62f;

        [Header("演示自由漫游模式参数（按 V 切换）")]
        [SerializeField] private float freeFlyAcceleration = 3.0f;
        [SerializeField] private float freeFlyMaxSpeed = 1.75f;
        [SerializeField] private float freeFlyLinearDrag = 1.45f;

        [Header("扶手抓拉与防穿模物理球体")]
        [SerializeField] private float handrailPullMultiplier = 1.25f;
        [SerializeField] private float handrailGlideDuration = 0.52f;
        [SerializeField] private float headCollisionRadius = 0.27f;
        [SerializeField] private float bodyCollisionRadius = 0.24f;
        [SerializeField] private float bodyVerticalOffset = 0.44f;

        [Header("防晕动微重力悬浮呼吸微荡")]
        [SerializeField] private bool enableMicroBob = true;
        [SerializeField] private float bobVerticalAmplitude = 0.018f;
        [SerializeField] private float bobLateralAmplitude = 0.008f;
        [SerializeField] private float bobFrequency = 1.35f;

        private const int BoundaryLayerMask = 1 << 2; // Cabin_BoundaryColliders

        private readonly List<StationInteriorHandrail> handrails = new List<StationInteriorHandrail>();
        private readonly Collider[] overlapBuffer = new Collider[32];

        private Vector3 velocity;
        private Vector3 appliedBobOffset;
        private IXRInteractor activeGrabHand;
        private Vector3 lastHandLocalPos;
        private Vector3 lastPullVelocity;
        private bool isGlidingToHandrail;
        private Vector3 glideStartPos;
        private Vector3 glideTargetPos;
        private float glideElapsed;
        private StationInteriorHandrail anchoredHandrail;
        private Vector3 anchoredHandrailPos;
        private Transform cachedMainCam;

        public Vector3 CurrentVelocity => velocity;
        public bool IsIndoorsActive => spaceStationInterior == null || spaceStationInterior.activeInHierarchy;
        public bool IsFloatingOffFloor => playerRig != null && playerRig.position.y > -1.45f;
        public bool RealisticZeroGMode
        {
            get => realisticZeroGMode;
            set
            {
                realisticZeroGMode = value;
                if (!value) anchoredHandrail = null;
            }
        }
        public bool IsAnchoredToHandrail => anchoredHandrail != null;
        public bool HasSurfaceLeverage { get; private set; }
        public string CurrentLeverageLabel { get; private set; } = "贴近舱壁/扶手";

        public void Bind(
            Transform rig,
            Transform camOffset,
            GameObject interiorRoot,
            IEnumerable<StationInteriorHandrail> railList,
            GameObject boundaryRoot = null,
            GameObject ambientPropsRoot = null)
        {
            playerRig = rig;
            cameraOffset = camOffset;
            spaceStationInterior = interiorRoot;
            if (boundaryRoot != null) cabinBoundaryRoot = boundaryRoot;
            if (ambientPropsRoot != null) ambientZeroGPropsRoot = ambientPropsRoot;
            RegisterHandrails(railList);
        }

        private void Awake()
        {
            ResolveFallbackRefs();
            var existing = FindObjectsOfType<StationInteriorHandrail>(true);
            if (existing.Length > 0) RegisterHandrails(existing);
        }

        private void OnDestroy()
        {
            UnregisterHandrails();
            ClearAppliedBob();
        }

        private void ResolveFallbackRefs()
        {
            if (playerRig == null)
            {
                var rigGo = GameObject.Find("VR_Player_Rig");
                if (rigGo != null) playerRig = rigGo.transform;
            }
            if (playerRig != null && cachedMainCam == null)
            {
                var cam = playerRig.GetComponentInChildren<Camera>(true);
                if (cam != null)
                {
                    cachedMainCam = cam.transform;
                    if (cameraOffset == null) cameraOffset = cam.transform.parent;
                }
            }
            if (spaceStationInterior == null)
            {
                spaceStationInterior = GameObject.Find("SpaceStation_Interior");
            }
            if (cabinBoundaryRoot == null)
            {
                var b = GameObject.Find("Cabin_BoundaryColliders");
                if (b != null) cabinBoundaryRoot = b;
            }
            if (ambientZeroGPropsRoot == null)
            {
                var a = GameObject.Find("Station_AmbientZeroGProps");
                if (a != null) ambientZeroGPropsRoot = a;
            }
        }

        public void RegisterHandrails(IEnumerable<StationInteriorHandrail> railList)
        {
            UnregisterHandrails();
            if (railList == null) return;
            foreach (var r in railList)
            {
                if (r == null || handrails.Contains(r)) continue;
                handrails.Add(r);
                r.GrabStarted += OnHandrailGrabStarted;
                r.GrabEnded += OnHandrailGrabEnded;
                r.AnchorActivated += OnHandrailActivated;
            }
        }

        private void UnregisterHandrails()
        {
            for (int i = 0; i < handrails.Count; i++)
            {
                var r = handrails[i];
                if (r == null) continue;
                r.GrabStarted -= OnHandrailGrabStarted;
                r.GrabEnded -= OnHandrailGrabEnded;
                r.AnchorActivated -= OnHandrailActivated;
            }
            handrails.Clear();
        }

        /// <summary>施加 3D 微重力推进输入（真实微重力下区分扶手/贴壁借力与悬空微调；自由模式全向推进）。</summary>
        public void ApplyIndoorThrust(Vector3 worldDir, float speedMultiplier, float dt)
        {
            if (!IsIndoorsActive || playerRig == null || dt <= 1e-6f) return;
            if (worldDir.sqrMagnitude <= 1e-4f) return;

            isGlidingToHandrail = false;
            Vector3 dir = worldDir.normalized;
            float mult = Mathf.Max(0.5f, speedMultiplier);

            if (!realisticZeroGMode)
            {
                float maxSpeed = freeFlyMaxSpeed * mult;
                float accel = freeFlyAcceleration * mult;
                velocity += dir * (accel * dt);
                if (velocity.magnitude > maxSpeed) velocity = velocity.normalized * maxSpeed;
                return;
            }

            // 真实微重力模式：若抓住扶手或身旁有舱壁/扶手可借力，则可沿壁/扶手顺畅推动爬行；
            // 若完全悬空在舱中央无任何支点，则仅允许极微弱的"划水姿态微调"
            RefreshSurfaceLeverage();
            if (HasSurfaceLeverage)
            {
                if (anchoredHandrail != null)
                {
                    Vector3 headPos = GetHeadWorldPosition();
                    if (Vector3.Distance(headPos, anchoredHandrailPos) > 0.95f)
                    {
                        anchoredHandrail = null;
                    }
                }

                float maxSpeed = realisticMaxSpeed * Mathf.Min(mult, 1.35f);
                velocity += dir * (realisticWallAccel * dt);
                if (velocity.magnitude > maxSpeed) velocity = velocity.normalized * maxSpeed;
            }
            else
            {
                // 悬空无支点：仅极微弱的姿态微调（防止彻底死锁，同时强烈传递"没抓扶手推不动"的失重真实感）
                float curAlong = Vector3.Dot(velocity, dir);
                if (curAlong < midAirMaxSwimSpeed)
                {
                    velocity += dir * (midAirSwimAccel * dt);
                }
            }
        }

        /// <summary>蹬壁/推扶手弹射：在抓握扶手或贴近舱壁时朝目标方向借力反推，进入低阻尼失重滑行。</summary>
        public bool TryPushOffLaunch(Vector3 launchDir)
        {
            if (!IsIndoorsActive || playerRig == null) return false;
            if (launchDir.sqrMagnitude < 1e-4f) return false;

            RefreshSurfaceLeverage();
            if (realisticZeroGMode && !HasSurfaceLeverage)
            {
                return false;
            }

            isGlidingToHandrail = false;
            anchoredHandrail = null;
            velocity = launchDir.normalized * pushOffImpulseSpeed;
            return true;
        }

        /// <summary>抓稳制动：瞬间清零漂移惯性（模拟手抓住扶手停稳）。</summary>
        public void Brake()
        {
            velocity = Vector3.zero;
            lastPullVelocity = Vector3.zero;
            isGlidingToHandrail = false;
        }

        /// <summary>平滑飘向指定舱内扶手旁并抓稳停靠（自动经物理防穿模解算，绝不撞进顶棚或墙壁）。</summary>
        public void GlideToHandrail(StationInteriorHandrail rail)
        {
            if (!IsIndoorsActive || playerRig == null || rail == null) return;
            var col = rail.GetComponentInChildren<Collider>();
            Vector3 railCenter = col != null ? col.bounds.center : rail.transform.position;

            // 计算从扶手指向舱室中轴线的安全内缩停靠点（保证头部距扶手 0.42~0.55 m 且远离斜顶/侧壁）
            Vector3 headOffset = GetHeadWorldPosition() - playerRig.position;
            Vector3 desiredHead = railCenter;

            if (Mathf.Abs(railCenter.x) > 0.65f)
            {
                desiredHead.x -= Mathf.Sign(railCenter.x) * 0.48f;
            }
            if (railCenter.y > 0.95f)
            {
                desiredHead.y -= 0.46f;
            }
            else if (railCenter.y < -0.75f)
            {
                desiredHead.y += 0.42f;
            }

            Vector3 desiredRigPos = ResolveSafeRigPosition(desiredHead - headOffset, out _);
            glideStartPos = playerRig.position;
            glideTargetPos = desiredRigPos;
            glideElapsed = 0f;
            isGlidingToHandrail = true;
            anchoredHandrail = rail;
            anchoredHandrailPos = railCenter;
            velocity = Vector3.zero;
        }

        private void OnHandrailGrabStarted(StationInteriorHandrail rail, SelectEnterEventArgs args)
        {
            if (!IsIndoorsActive || playerRig == null) return;
            isGlidingToHandrail = false;
            activeGrabHand = args.interactorObject;
            anchoredHandrail = rail;
            var col = rail != null ? rail.GetComponentInChildren<Collider>() : null;
            anchoredHandrailPos = col != null ? col.bounds.center : (rail != null ? rail.transform.position : GetHeadWorldPosition());
            if (activeGrabHand != null)
            {
                lastHandLocalPos = playerRig.InverseTransformPoint(activeGrabHand.transform.position);
            }
            velocity = Vector3.zero;
            lastPullVelocity = Vector3.zero;
        }

        private void OnHandrailGrabEnded(StationInteriorHandrail rail, SelectExitEventArgs args)
        {
            if (activeGrabHand == args.interactorObject)
            {
                activeGrabHand = null;
                anchoredHandrail = null;
                velocity = Vector3.ClampMagnitude(lastPullVelocity, realisticMaxSpeed);
            }
        }

        private void OnHandrailActivated(StationInteriorHandrail rail, ActivateEventArgs args)
        {
            GlideToHandrail(rail);
        }

        private void Update()
        {
            if (playerRig == null) ResolveFallbackRefs();
            if (playerRig == null) return;

            bool indoors = IsIndoorsActive;
            if (cabinBoundaryRoot != null && cabinBoundaryRoot.activeSelf != indoors)
            {
                cabinBoundaryRoot.SetActive(indoors);
            }
            if (ambientZeroGPropsRoot != null && ambientZeroGPropsRoot.activeSelf != indoors)
            {
                ambientZeroGPropsRoot.SetActive(indoors);
            }

            if (!indoors)
            {
                velocity = Vector3.zero;
                activeGrabHand = null;
                anchoredHandrail = null;
                isGlidingToHandrail = false;
                HasSurfaceLeverage = false;
                ClearAppliedBob();
                return;
            }

            if (Application.isBatchMode) return;

            float dt = Time.deltaTime;
            if (dt <= 1e-6f) return;

            // 1. 扶手平滑停靠缓动（每帧过物理碰撞解算，绝不穿过隔墙或斜顶）
            if (isGlidingToHandrail)
            {
                glideElapsed += dt;
                float u = Mathf.Clamp01(glideElapsed / Mathf.Max(0.15f, handrailGlideDuration));
                float eased = u * u * (3f - 2f * u);
                Vector3 desired = Vector3.Lerp(glideStartPos, glideTargetPos, eased);
                MoveRigSafely(desired - playerRig.position);
                if (u >= 1f)
                {
                    isGlidingToHandrail = false;
                    velocity = Vector3.zero;
                }
            }
            // 2. VR 双手抓扶手拉动反推
            else if (activeGrabHand != null)
            {
                Vector3 currentLocal = playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                Vector3 localDelta = currentLocal - lastHandLocalPos;
                lastHandLocalPos = currentLocal;

                Vector3 worldMove = -playerRig.TransformVector(localDelta) * handrailPullMultiplier;
                Vector3 before = playerRig.position;
                MoveRigSafely(worldMove);
                Vector3 actualMove = playerRig.position - before;
                lastPullVelocity = Vector3.Lerp(lastPullVelocity, actualMove / dt, 0.45f);
            }
            // 3. 3D 失重惯性滑行 + 物理碰撞滑动 + 空气阻尼
            else if (velocity.sqrMagnitude > 1e-5f)
            {
                MoveRigSafely(velocity * dt);

                float activeDrag = realisticZeroGMode ? realisticLinearDrag : freeFlyLinearDrag;
                if (realisticZeroGMode && anchoredHandrail != null)
                {
                    activeDrag = 2.6f; // 手扶着扶手时容易稳住
                }

                float damp = Mathf.Exp(-activeDrag * dt);
                velocity *= damp;
                if (velocity.sqrMagnitude < 0.0002f) velocity = Vector3.zero;
            }
            else
            {
                // 静止时也做一次轻量防穿模校正（避免 VR 实体走动把头探进墙壁）
                playerRig.position = ResolveSafeRigPosition(playerRig.position, out _);
            }

            RefreshSurfaceLeverage();

            // 4. 极轻微失重悬浮呼吸微荡（叠加到 CameraOffset，零翻滚防晕动）
            UpdateMicroBob();
        }

        private void RefreshSurfaceLeverage()
        {
            if (playerRig == null)
            {
                HasSurfaceLeverage = false;
                CurrentLeverageLabel = "失重悬空";
                return;
            }

            Vector3 headPos = GetHeadWorldPosition();
            Vector3 bodyPos = headPos - Vector3.up * bodyVerticalOffset;

            if (anchoredHandrail != null)
            {
                if (Vector3.Distance(headPos, anchoredHandrailPos) <= 0.95f)
                {
                    HasSurfaceLeverage = true;
                    CurrentLeverageLabel = "已抓稳 " + anchoredHandrail.DisplayLabel + "（WASD爬行 / Space蹬壁弹射）";
                    return;
                }
                anchoredHandrail = null;
            }

            // 检测是否贴近任意舱内蓝色扶手
            float reachSq = leverageReachRadius * leverageReachRadius;
            for (int i = 0; i < handrails.Count; i++)
            {
                var r = handrails[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                var col = r.GetComponentInChildren<Collider>();
                Vector3 closest = col != null ? col.ClosestPoint(headPos) : r.transform.position;
                if ((closest - headPos).sqrMagnitude <= reachSq || (closest - bodyPos).sqrMagnitude <= reachSq)
                {
                    HasSurfaceLeverage = true;
                    CurrentLeverageLabel = "贴近 " + r.DisplayLabel + "（可借力推送 / Space弹射）";
                    return;
                }
            }

            // 检测是否贴近任意实心舱壁/地板/顶棚/机柜
            int hitsHead = Physics.OverlapSphereNonAlloc(headPos, leverageReachRadius, overlapBuffer, BoundaryLayerMask, QueryTriggerInteraction.Ignore);
            if (hitsHead > 0)
            {
                HasSurfaceLeverage = true;
                CurrentLeverageLabel = "贴近舱壁/设备（WASD扶壁爬行 / Space蹬壁弹射）";
                return;
            }
            int hitsBody = Physics.OverlapSphereNonAlloc(bodyPos, leverageReachRadius, overlapBuffer, BoundaryLayerMask, QueryTriggerInteraction.Ignore);
            if (hitsBody > 0 || playerRig.position.y <= -1.32f)
            {
                HasSurfaceLeverage = true;
                CurrentLeverageLabel = "贴近舱壁/地板（WASD借力移动 / Space蹬壁弹射）";
                return;
            }

            HasSurfaceLeverage = false;
            CurrentLeverageLabel = "失重悬空（无支点 · 请点击蓝色扶手抓拉借力）";
        }

        private Vector3 GetHeadWorldPosition()
        {
            if (cachedMainCam == null && playerRig != null)
            {
                var cam = playerRig.GetComponentInChildren<Camera>(true);
                if (cam != null) cachedMainCam = cam.transform;
            }
            if (cachedMainCam != null) return cachedMainCam.position;
            return playerRig != null ? playerRig.position + Vector3.up * 1.36f : Vector3.zero;
        }

        /// <summary>
        /// 带 SphereCast 防隧穿 + 多轮 ClosestPoint 物理去穿透的安全位移，
        /// 碰壁时自动消掉法向分速度实现顺滑贴壁滑行（绝不穿顶棚、隔墙或机柜）。
        /// </summary>
        private void MoveRigSafely(Vector3 delta)
        {
            if (playerRig == null) return;
            float dist = delta.magnitude;
            if (dist < 1e-6f) return;

            Vector3 headOffset = GetHeadWorldPosition() - playerRig.position;
            Vector3 currentRig = playerRig.position;

            // 分步步进（单步不超过 0.12m），防止高帧间隔穿过 7cm 薄隔墙
            int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 0.12f), 1, 8);
            Vector3 stepDelta = delta / steps;

            for (int s = 0; s < steps; s++)
            {
                Vector3 candidateRig = currentRig;
                Vector3 stepDir = stepDelta.normalized;
                float stepLen = stepDelta.magnitude;

                Vector3 headStart = currentRig + headOffset;
                if (Physics.SphereCast(
                    headStart,
                    headCollisionRadius * 0.92f,
                    stepDir,
                    out RaycastHit hit,
                    stepLen + 0.01f,
                    BoundaryLayerMask,
                    QueryTriggerInteraction.Ignore))
                {
                    float allowed = Mathf.Max(0f, hit.distance - 0.01f);
                    candidateRig += stepDir * allowed;

                    // 剩余步长投影到切平面实现丝滑贴壁滑行
                    Vector3 remainder = stepDir * Mathf.Max(0f, stepLen - allowed);
                    Vector3 slide = Vector3.ProjectOnPlane(remainder, hit.normal);
                    candidateRig += slide;

                    if (Vector3.Dot(velocity, hit.normal) < 0f)
                    {
                        velocity = Vector3.ProjectOnPlane(velocity, hit.normal);
                    }
                }
                else
                {
                    candidateRig += stepDelta;
                }

                currentRig = ResolveSafeRigPosition(candidateRig, out Vector3 pushNormal);
                if (pushNormal.sqrMagnitude > 1e-4f && Vector3.Dot(velocity, pushNormal) < 0f)
                {
                    velocity = Vector3.ProjectOnPlane(velocity, pushNormal);
                }
            }

            playerRig.position = currentRig;
        }

        private Vector3 ResolveSafeRigPosition(Vector3 rigPos, out Vector3 accumulatedNormal)
        {
            accumulatedNormal = Vector3.zero;
            Vector3 headOffset = playerRig != null ? (GetHeadWorldPosition() - playerRig.position) : (Vector3.up * 1.36f);

            // 1. 分段八角形几何硬兜底
            rigPos = ClampIndoorRigPosition(rigPos, headOffset);

            // 2. 3 轮头部球体 + 躯干球体精确物理去穿透（对 Cabin_BoundaryColliders 所有 BoxCollider）
            for (int iter = 0; iter < 3; iter++)
            {
                Vector3 corrHead = DepenetrateSphere(rigPos + headOffset, headCollisionRadius, out Vector3 nH);
                if (corrHead.sqrMagnitude > 1e-8f)
                {
                    rigPos += corrHead;
                    accumulatedNormal += nH;
                }

                Vector3 corrBody = DepenetrateSphere(rigPos + headOffset - Vector3.up * bodyVerticalOffset, bodyCollisionRadius, out Vector3 nB);
                if (corrBody.sqrMagnitude > 1e-8f)
                {
                    rigPos += corrBody;
                    accumulatedNormal += nB;
                }
            }

            rigPos = ClampIndoorRigPosition(rigPos, headOffset);
            if (accumulatedNormal.sqrMagnitude > 1e-6f) accumulatedNormal.Normalize();
            return rigPos;
        }

        private Vector3 DepenetrateSphere(Vector3 center, float radius, out Vector3 avgNormal)
        {
            avgNormal = Vector3.zero;
            int count = Physics.OverlapSphereNonAlloc(center, radius, overlapBuffer, BoundaryLayerMask, QueryTriggerInteraction.Ignore);
            if (count == 0) return Vector3.zero;

            Vector3 totalPush = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var col = overlapBuffer[i];
                if (col == null) continue;

                Vector3 closest = col.ClosestPoint(center);
                Vector3 diff = center - closest;
                float distSq = diff.sqrMagnitude;
                if (distSq >= radius * radius) continue;

                Vector3 pushDir;
                float pen;
                if (distSq > 1e-8f)
                {
                    float dist = Mathf.Sqrt(distSq);
                    pushDir = diff / dist;
                    pen = radius - dist;
                }
                else
                {
                    // 球心已落入 BoxCollider 内部：沿局部最近表面法线推出
                    pushDir = ComputeBoxEscapeDirection(col, center, out float insideDepth);
                    pen = radius + insideDepth;
                }

                totalPush += pushDir * pen;
                avgNormal += pushDir;
            }
            return totalPush;
        }

        private static Vector3 ComputeBoxEscapeDirection(Collider col, Vector3 worldPos, out float depth)
        {
            depth = 0.05f;
            if (col is BoxCollider box)
            {
                Vector3 local = box.transform.InverseTransformPoint(worldPos) - box.center;
                Vector3 half = box.size * 0.5f;
                float dx = half.x - Mathf.Abs(local.x);
                float dy = half.y - Mathf.Abs(local.y);
                float dz = half.z - Mathf.Abs(local.z);
                Vector3 localDir;
                if (dx <= dy && dx <= dz)
                {
                    localDir = new Vector3(local.x >= 0f ? 1f : -1f, 0f, 0f);
                    depth = Mathf.Max(0f, dx);
                }
                else if (dy <= dz)
                {
                    localDir = new Vector3(0f, local.y >= 0f ? 1f : -1f, 0f);
                    depth = Mathf.Max(0f, dy);
                }
                else
                {
                    localDir = new Vector3(0f, 0f, local.z >= 0f ? 1f : -1f);
                    depth = Mathf.Max(0f, dz);
                }
                return box.transform.TransformDirection(localDir).normalized;
            }

            Vector3 fallback = (worldPos - col.bounds.center);
            return fallback.sqrMagnitude > 1e-5f ? fallback.normalized : Vector3.up;
        }

        private void UpdateMicroBob()
        {
            if (!enableMicroBob || cameraOffset == null)
            {
                ClearAppliedBob();
                return;
            }

            cameraOffset.localPosition -= appliedBobOffset;

            float t = Time.time;
            float vy = Mathf.Sin(t * bobFrequency) * bobVerticalAmplitude;
            float vx = Mathf.Sin(t * bobFrequency * 0.63f + 1.2f) * bobLateralAmplitude;
            float vz = Mathf.Cos(t * bobFrequency * 0.51f + 0.4f) * bobLateralAmplitude * 0.7f;
            appliedBobOffset = new Vector3(vx, vy, vz);

            cameraOffset.localPosition += appliedBobOffset;
        }

        private void ClearAppliedBob()
        {
            if (cameraOffset != null && appliedBobOffset.sqrMagnitude > 1e-9f)
            {
                cameraOffset.localPosition -= appliedBobOffset;
            }
            appliedBobOffset = Vector3.zero;
        }

        /// <summary>
        /// 兼容旧接口的舱内分段八角形活动包络兜底：按眼部真实坐标约束，
        /// 严格避开核心舱斜顶吊柜、起居舱左右睡眠舱隔墙与穹顶端壁。
        /// </summary>
        public static Vector3 ClampIndoorRigPosition(Vector3 pos)
        {
            return ClampIndoorRigPosition(pos, Vector3.up * 1.36f);
        }

        public static Vector3 ClampIndoorRigPosition(Vector3 rigPos, Vector3 headOffset)
        {
            Vector3 head = rigPos + headOffset;
            head.z = Mathf.Clamp(head.z, -7.45f, 9.75f);

            float maxX;
            float maxEyeY;
            float minEyeY = -1.18f;

            if (head.z < -5.15f)
            {
                // 穹顶观景舱
                maxX = 1.48f;
                maxEyeY = 1.38f;
            }
            else if (head.z <= 2.15f)
            {
                // 核心实验大厅（八角斜顶：高度越高水平宽度越收窄，避开 Overhead_Locker）
                maxEyeY = 1.48f;
                float roofCut = Mathf.Max(0f, head.y - 0.78f) * 0.85f;
                maxX = Mathf.Max(0.55f, 1.24f - roofCut);
            }
            else if (head.z <= 6.80f)
            {
                // 生活起居舱（左右为睡眠舱/卫生间隔墙 x=±0.95，眼部安全通道 ±0.64m）
                maxEyeY = 1.18f;
                bool inSleepAlcoveZone = head.z >= 3.50f && head.z <= 6.55f;
                maxX = inSleepAlcoveZone ? 0.66f : 1.08f;
            }
            else
            {
                // 节点气闸舱
                maxEyeY = 1.32f;
                float roofCut = Mathf.Max(0f, head.y - 0.68f) * 0.85f;
                maxX = Mathf.Max(0.58f, 1.24f - roofCut);
            }

            head.x = Mathf.Clamp(head.x, -maxX, maxX);
            head.y = Mathf.Clamp(head.y, minEyeY, maxEyeY);
            return head - headOffset;
        }
    }
}
