using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内真实微重力悬浮、扶手/蹬壁借力飘行与全舱物理防穿模系统（支持 VR 与 PC）：
    /// 1. 头部球体（0.27m）+ 躯干球体（0.24m）真实物理 SphereCast + ClosestPoint 防穿模与顺滑贴壁滑移，
    ///    彻底杜绝相机穿入八角斜顶、顶棚储物柜、起居舱睡眠舱隔墙与机柜；
    /// 2. 默认启用「真实微重力 · 扶手/蹬壁借力」模式：悬空无支点时无法凭空喷气直飞，需抓取/点击全舱 30+ 根天和蓝扶手
    ///    或贴壁借力推送/按 Space 蹬壁弹射，配合低空气阻尼（0.13）实现真实空间站失重滑行；随时可按 V 切换自由演示模式；
    /// 3. 出舱（SpaceStation_Interior 隐藏）时自动休眠并同步关闭内舱碰撞盒与舱内失重摆件，绝不干扰 EVA 舱外漫步。
    /// </summary>
    [DefaultExecutionOrder(100)]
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
        [SerializeField] private float realisticMaxSpeed = 1.05f;
        [SerializeField] private float realisticLinearDrag = 0.13f;
        [SerializeField] private float midAirSwimAccel = 0.18f;
        [SerializeField] private float midAirMaxSwimSpeed = 0.24f;
        [SerializeField] private float pushOffImpulseSpeed = 1.0f;
        [SerializeField] private float leverageReachRadius = 0.62f;

        [Header("演示自由漫游模式参数（按 V 切换）")]
        [SerializeField] private float freeFlyAcceleration = 3.0f;
        [SerializeField] private float freeFlyMaxSpeed = 1.75f;
        [SerializeField] private float freeFlyLinearDrag = 1.45f;

        [Header("扶手抓拉与防穿模物理球体")]
        [SerializeField] private float handrailPullMultiplier = 1f;
        [SerializeField] private float handrailGlideDuration = 0.52f;
        [SerializeField] private float headCollisionRadius = 0.27f;
        [SerializeField] private float bodyCollisionRadius = 0.24f;
        [SerializeField] private float bodyVerticalOffset = 0.44f;

        private const int BoundaryLayerMask = 1 << 2; // Cabin_BoundaryColliders

        private readonly List<StationInteriorHandrail> handrails = new List<StationInteriorHandrail>();
        private readonly Collider[] overlapBuffer = new Collider[32];

        private Vector3 velocity;

        private IXRInteractor activeGrabHand;
        private Vector3 lastHandLocalPos;
        private Vector3 lastPullVelocity;
        private bool isGlidingToHandrail;
        private StationInteriorHandrail glideRail;
        private float blockedTime;
        private bool lastPush, lastBrake;
        private readonly List<IXRInteractor> gripOrder = new List<IXRInteractor>(2);
        private readonly Dictionary<IXRInteractor, StationInteriorHandrail> grabs = new Dictionary<IXRInteractor, StationInteriorHandrail>();
        public bool IsGliding => isGlidingToHandrail;
        public float CruiseLimit => Mathf.Min(realisticMaxSpeed,1.05f);
        private Vector3 glideTargetPos;

        private StationInteriorHandrail anchoredHandrail;

        private Transform cachedMainCam;
        private GameObject cabinAirMotes;

        public Vector3 CurrentVelocity => velocity;
        public bool IsIndoorsActive => spaceStationInterior == null || spaceStationInterior.activeInHierarchy;
        public bool IsFloatingOffFloor => playerRig && IsIndoorsActive &&
            !Sweep(GetHeadWorldPosition() - Vector3.up*bodyVerticalOffset,.08f,Vector3.down,out _,1.04f);
        public bool RealisticZeroGMode
        {
            get => realisticZeroGMode;
            set
            {
                Brake();
                realisticZeroGMode = value;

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
            if (cabinAirMotes == null)
            {
                cabinAirMotes = GameObject.Find("VFX_CabinAirMotes");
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

        // Keep XR Starter Assets from applying a second displacement or gravity.
        private void Start()
        {
            if (!playerRig) return;
            foreach (var provider in playerRig.GetComponentsInChildren<LocomotionProvider>(true))
                if (provider is ContinuousMoveProviderBase || provider is GrabMoveProvider ||
                    provider is TwoHandedGrabMoveProvider) provider.enabled = false;
        }

        public void ApplyIndoorThrust(Vector3 worldDir, float speedMultiplier, float dt)
        {
            if (!isActiveAndEnabled || !IsIndoorsActive || !playerRig || activeGrabHand != null ||
                dt <= 0 || worldDir.sqrMagnitude < .0001f) return;
            CancelGlide();
            dt = Mathf.Min(dt,.05f);
            var input = Vector3.ClampMagnitude(worldDir,1);
            if (!realisticZeroGMode)
            {
                velocity = Vector3.MoveTowards(velocity,input * freeFlyMaxSpeed * Mathf.Clamp(speedMultiplier,.5f,1.45f),freeFlyAcceleration*dt);
                return;
            }
            RefreshSurfaceLeverage();
            if (HasSurfaceLeverage)
            {
                anchoredHandrail = null;
                velocity = Vector3.MoveTowards(velocity,input * CruiseLimit,realisticWallAccel * dt);
            }
            else
            {
                // Very low assisted steering prevents stranding in the middle of a bay.
                // A matching input must never brake a faster coast.
                float goal = midAirMaxSwimSpeed * input.magnitude;
                float along = Vector3.Dot(velocity,input.normalized);
                if (along < goal) velocity += input.normalized * Mathf.Min(goal-along,midAirSwimAccel*dt);
                velocity = Vector3.ClampMagnitude(velocity,CruiseLimit);
            }
        }

        public bool TryPushOffLaunch(Vector3 launchDir)
        {
            if (!isActiveAndEnabled || !IsIndoorsActive || !playerRig || launchDir.sqrMagnitude < .0001f) return false;
            RefreshSurfaceLeverage();
            if (realisticZeroGMode && !HasSurfaceLeverage) return false;
            Brake();
            velocity = launchDir.normalized * Mathf.Min(pushOffImpulseSpeed,1f);
            return true;
        }

        void CancelGlide()
        {
            isGlidingToHandrail = false;
            glideRail = null;
            blockedTime = 0;
        }

        public void Brake()
        {
            velocity = lastPullVelocity = Vector3.zero;
            CancelGlide();
            activeGrabHand = null;
            anchoredHandrail = null;
            gripOrder.Clear();
            grabs.Clear();
        }

        void OnDisable() => Brake();

        static Vector3 RailPoint(StationInteriorHandrail rail, Vector3 origin)
        {
            var col = rail.ContactCollider;
            return col ? col.ClosestPoint(origin) : rail.transform.position;
        }

        public void GlideToHandrail(StationInteriorHandrail rail)
        {
            if (!isActiveAndEnabled || !IsIndoorsActive || !playerRig || !rail || activeGrabHand != null) return;
            var head = GetHeadWorldPosition();
            var point = RailPoint(rail,head);
            var inward = new Vector3(-point.x,-point.y,0);
            if (inward.sqrMagnitude < .01f) inward = head-point;
            Brake();
            glideTargetPos = ResolveSafeRigPosition(point + inward.normalized*.46f - (head-playerRig.position),out _);
            glideRail = rail;
            isGlidingToHandrail = true;
        }

        void SetGrip(IXRInteractor interactor)
        {
            anchoredHandrail = grabs[interactor];
            activeGrabHand = interactor;
            lastHandLocalPos = playerRig.InverseTransformPoint(interactor.transform.position);
            velocity = lastPullVelocity = Vector3.zero;
            CancelGlide();
        }

        void OnHandrailGrabStarted(StationInteriorHandrail rail, SelectEnterEventArgs args)
        {
            if (!isActiveAndEnabled || !IsIndoorsActive || !playerRig) return;
            var hand = args.interactorObject;
            if (hand == null) return;
            var pos = hand.transform.position;
            if ((RailPoint(rail,pos)-pos).sqrMagnitude > .32f*.32f) { GlideToHandrail(rail); return; }
            gripOrder.Remove(hand);
            gripOrder.Add(hand);
            grabs[hand] = rail;
            SetGrip(hand);
        }

        void OnHandrailGrabEnded(StationInteriorHandrail rail, SelectExitEventArgs args)
        {
            var hand = args.interactorObject;
            if (hand == null || !grabs.Remove(hand)) return;
            gripOrder.Remove(hand);
            if (activeGrabHand != hand) return;
            if (gripOrder.Count > 0) { SetGrip(gripOrder[gripOrder.Count-1]); return; }
            activeGrabHand = null;
            anchoredHandrail = null;
            velocity = args.isCanceled || lastPullVelocity.magnitude < .055f ? Vector3.zero :
                Vector3.ClampMagnitude(lastPullVelocity,CruiseLimit);
            lastPullVelocity = Vector3.zero;
        }

        void OnHandrailActivated(StationInteriorHandrail rail, ActivateEventArgs args) => GlideToHandrail(rail);

        void ReadStick(float dt)
        {
            if (!XRSettings.isDeviceActive || !cachedMainCam) return;
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            left.TryGetFeatureValue(CommonUsages.primaryButton,out bool push);
            left.TryGetFeatureValue(CommonUsages.secondaryButton,out bool brake);
            if (brake && !lastBrake) Brake();
            else if (push && !lastPush) TryPushOffLaunch(cachedMainCam.forward);
            lastBrake = brake;
            lastPush = push;
            if (brake || !left.TryGetFeatureValue(CommonUsages.primary2DAxis,out var axis) || axis.magnitude < .19f) return;
            float strength = Mathf.InverseLerp(.19f,1f,axis.magnitude);
            ApplyIndoorThrust((cachedMainCam.forward*axis.y+cachedMainCam.right*axis.x).normalized*strength,1,dt);
        }

        void Update()
        {
            if (!playerRig) ResolveFallbackRefs();
            if (!playerRig) return;
            bool indoors = IsIndoorsActive;
            if (cabinBoundaryRoot && cabinBoundaryRoot.activeSelf != indoors) cabinBoundaryRoot.SetActive(indoors);
            if (ambientZeroGPropsRoot && ambientZeroGPropsRoot.activeSelf != indoors) ambientZeroGPropsRoot.SetActive(indoors);
            if (cabinAirMotes && cabinAirMotes.activeSelf != indoors) cabinAirMotes.SetActive(indoors);
            if (!indoors)
            {
                Brake();
                HasSurfaceLeverage = false;
                return;
            }
            if (SpaceStationVR.Dawn.OrbitMenu.Blocked || SpaceStationVR.Dawn.OrbitTraverse.HasControl) return;
            float dt = Mathf.Min(Time.deltaTime,.05f);
            if (dt <= 0) return;
            ReadStick(dt);
            if (isGlidingToHandrail) TickGlide(dt);
            else if (activeGrabHand != null)
            {
                var local = playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                var delta = lastHandLocalPos - local;
                lastHandLocalPos = local;
                // Reject a tracking recenter instead of converting it to a throw.
                if (delta.magnitude > .18f) { lastPullVelocity = Vector3.zero; return; }
                var before = playerRig.position;
                MoveRigSafely(Vector3.ClampMagnitude(playerRig.TransformVector(delta)*handrailPullMultiplier,CruiseLimit*dt));
                var measured = (playerRig.position-before)/dt;
                lastPullVelocity = Vector3.Lerp(lastPullVelocity,measured,1-Mathf.Exp(-22*dt));
            }
            else if (velocity.sqrMagnitude > .0001f)
            {
                float drag = Mathf.Max(.001f, realisticZeroGMode ? realisticLinearDrag : freeFlyLinearDrag);
                float decay = Mathf.Exp(-drag*dt);
                MoveRigSafely(velocity*((1-decay)/drag));
                velocity *= decay;
                if (velocity.sqrMagnitude < .0001f) velocity = Vector3.zero;
            }
            else playerRig.position = ResolveSafeRigPosition(playerRig.position,out _);
            RefreshSurfaceLeverage();
        }

        void TickGlide(float dt)
        {
            if (!glideRail || !glideRail.isActiveAndEnabled) { Brake(); return; }
            Vector3 to = glideTargetPos-playerRig.position;
            float distance = to.magnitude;
            if (distance < .018f)
            {
                var rail = glideRail;
                Brake();
                var head = GetHeadWorldPosition();
                if (Vector3.Distance(head,RailPoint(rail,head)) <= leverageReachRadius) anchoredHandrail = rail;
                return;
            }
            float accel = CruiseLimit / Mathf.Max(.3f,handrailGlideDuration);
            float speed = Mathf.Min(CruiseLimit, Mathf.Sqrt(2*accel*distance));
            velocity = Vector3.MoveTowards(velocity,to.normalized*speed,accel*dt);
            MoveRigSafely(Vector3.ClampMagnitude(velocity*dt,distance));
            float progress = distance - Vector3.Distance(glideTargetPos,playerRig.position);
            blockedTime = progress < dt*.022f ? blockedTime + dt : 0;
            if (blockedTime > .3f) Brake();
        }

        // The XR rig also uses Ignore Raycast. Its CharacterController must never
        // count as a wall, a foothold or a penetration against the player's body.
        readonly RaycastHit[] sweeps = new RaycastHit[32];
        bool IsWall(Collider c) => c && cabinBoundaryRoot && c.transform.IsChildOf(cabinBoundaryRoot.transform);

        bool NearWall(Vector3 point)
        {
            int n = Physics.OverlapSphereNonAlloc(point,leverageReachRadius,overlapBuffer,BoundaryLayerMask,QueryTriggerInteraction.Ignore);
            for (int i=0;i<n;i++) if (IsWall(overlapBuffer[i])) return true;
            return false;
        }

        bool Sweep(Vector3 point,float radius,Vector3 direction,out RaycastHit first,float distance)
        {
            int n = Physics.SphereCastNonAlloc(point,radius,direction,sweeps,distance,BoundaryLayerMask,QueryTriggerInteraction.Ignore);
            first = default;
            for (int i=0;i<n;i++)
                if (IsWall(sweeps[i].collider) && (!first.collider || sweeps[i].distance < first.distance)) first = sweeps[i];
            return first.collider != null;
        }

        void RefreshSurfaceLeverage()
        {
            var head = GetHeadWorldPosition();
            var body = head - Vector3.up*bodyVerticalOffset;
            HasSurfaceLeverage = true;
            if (anchoredHandrail && (activeGrabHand != null || Vector3.Distance(head,RailPoint(anchoredHandrail,head)) <= leverageReachRadius))
            {
                CurrentLeverageLabel = "扶手停靠 · 可推离";
                return;
            }
            anchoredHandrail = null;
            float reach = leverageReachRadius*leverageReachRadius;
            foreach (var rail in handrails)
            {
                if (!rail || !rail.isActiveAndEnabled) continue;
                if ((RailPoint(rail,head)-head).sqrMagnitude <= reach || (RailPoint(rail,body)-body).sqrMagnitude <= reach)
                {
                    CurrentLeverageLabel = "扶手可达 · 可借力";
                    return;
                }
            }
            if (NearWall(head) || NearWall(body) || Sweep(body,.08f,Vector3.down,out _,1.04f))
            {
                CurrentLeverageLabel = "舱壁可达 · 可推离";
                return;
            }
            HasSurfaceLeverage = false;
            CurrentLeverageLabel = isGlidingToHandrail ? "正在靠近扶手" : "惯性漂移 · 可点选扶手";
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
                bool headHit = Sweep(headStart,headCollisionRadius*.98f,stepDir,out var hit,stepLen+.01f);
                bool bodyHit = Sweep(headStart - Vector3.up*bodyVerticalOffset,
                    bodyCollisionRadius*.98f,stepDir,out var body,stepLen+.01f);
                if (bodyHit && (!headHit || body.distance < hit.distance)) hit = body;
                if (headHit || bodyHit)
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
                var correction = currentRig - candidateRig;
                if (correction.sqrMagnitude > .00000001f && Vector3.Dot(velocity,correction)<0)
                    velocity = Vector3.ProjectOnPlane(velocity,correction.normalized);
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
                if (!IsWall(col)) continue;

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
                maxEyeY = 1.0f;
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
