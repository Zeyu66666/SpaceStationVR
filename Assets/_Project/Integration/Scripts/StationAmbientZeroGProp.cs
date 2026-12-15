using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内"周边失重物品群"微重力行为组件（按老师建议用周边漂浮物强化真实失重感）：
    /// - 严格独立于主线维修道具（不挂载 ZeroGProp，绝不干扰主线 3 个任务零件计数与流程）；
    /// - 支持三类真实空间站微重力视觉物件：天宫光学水球（表面张力形变脉动）、自由漂浮航天日用品/工具、通风飘动挂绳；
    /// - 具备真实舱壁防穿模弹性碰壁、玩家飘过时的气流尾流拨转扰动，以及 PC 左键 / VR 手柄轻拨弹飞交互。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationAmbientZeroGProp : MonoBehaviour
    {
        public enum AmbientKind
        {
            FreeFloatingProp = 0,
            WaterDroplet = 1,
            TetheredStrap = 2
        }

        [Header("物件配置")]
        [SerializeField] private string displayName = "失重悬浮物件";
        [SerializeField] private AmbientKind kind = AmbientKind.FreeFloatingProp;
        [SerializeField] private float boundingRadius = 0.06f;
        [SerializeField] private float wanderRadius = 0.42f;
        [SerializeField] private float baseSpinDegPerSec = 14f;
        [SerializeField] private float linearDrag = 0.32f;
        [SerializeField] private float angularDrag = 0.45f;
        [SerializeField] private float wakeInfluenceRadius = 1.25f;

        private const int BoundaryLayerMask = 1 << 2; // Cabin_BoundaryColliders

        private Vector3 homePosition;
        private Quaternion homeRotation;
        private Vector3 baseLocalScale;
        private Vector3 velocity;
        private Vector3 angularVelDeg;
        private Vector3 preferredSpinAxis;
        private float phase;
        private float wobbleEnergy;
        private Transform cachedPlayerCam;
        private Vector3 lastPlayerCamPos;
        private bool hasLastCamPos;
        private XRSimpleInteractable simpleInteractable;

        public string DisplayName => displayName;
        public AmbientKind Kind => kind;

        public void Configure(
            string label,
            AmbientKind propKind,
            float radius,
            float wander,
            float spinDegPerSec,
            float phaseSeed)
        {
            displayName = string.IsNullOrEmpty(label) ? name : label;
            kind = propKind;
            boundingRadius = Mathf.Max(0.025f, radius);
            wanderRadius = Mathf.Max(0.10f, wander);
            baseSpinDegPerSec = spinDegPerSec;
            phase = phaseSeed;
        }

        // Relocate the equilibrium as well as the object so ambient drift cannot pull it back over a control.
        public void MovePocket(Vector3 point)
        {
            homePosition = transform.position = point;
            velocity = Vector3.zero;
            wanderRadius = Mathf.Min(wanderRadius, .18f);
            hasLastCamPos = false;
        }

        private void Awake()
        {
            homePosition = transform.position;
            homeRotation = transform.rotation;
            baseLocalScale = transform.localScale;
            if (Mathf.Approximately(phase, 0f))
            {
                phase = Mathf.Abs(homePosition.x * 7.3f + homePosition.y * 11.1f + homePosition.z * 5.7f);
            }

            preferredSpinAxis = new Vector3(
                Mathf.Sin(phase * 1.7f + 0.4f),
                0.75f + 0.25f * Mathf.Cos(phase * 0.9f),
                Mathf.Cos(phase * 2.1f + 0.8f)).normalized;

            angularVelDeg = preferredSpinAxis * baseSpinDegPerSec;
            velocity = new Vector3(
                Mathf.Sin(phase * 1.3f) * 0.025f,
                Mathf.Cos(phase * 1.9f) * 0.022f,
                Mathf.Sin(phase * 0.8f) * 0.025f);

            simpleInteractable = GetComponent<XRSimpleInteractable>();
        }

        private void OnEnable()
        {
            if (simpleInteractable != null)
            {
                simpleInteractable.selectEntered.AddListener(OnXRSelectEntered);
                simpleInteractable.activated.AddListener(OnXRActivated);
            }
        }

        private void OnDisable()
        {
            if (simpleInteractable != null)
            {
                simpleInteractable.selectEntered.RemoveListener(OnXRSelectEntered);
                simpleInteractable.activated.RemoveListener(OnXRActivated);
            }
        }

        private void OnXRSelectEntered(SelectEnterEventArgs args)
        {
            Vector3 pushDir = args.interactorObject != null
                ? (transform.position - args.interactorObject.transform.position).normalized
                : Vector3.forward;
            Nudge(pushDir * 0.55f);
        }

        private void OnXRActivated(ActivateEventArgs args)
        {
            Vector3 pushDir = args.interactorObject != null
                ? (transform.position - args.interactorObject.transform.position).normalized
                : Vector3.forward;
            Nudge(pushDir * 0.65f);
        }

        /// <summary>轻拨/气流吹动失重物件，赋予微重力飘飞冲量与翻滚角速度。</summary>
        public void Nudge(Vector3 impulseVelocity)
        {
            if (kind == AmbientKind.TetheredStrap)
            {
                wobbleEnergy = Mathf.Clamp(wobbleEnergy + 1.35f, 0f, 2.2f);
                return;
            }

            velocity = Vector3.ClampMagnitude(velocity + impulseVelocity, 1.35f);
            Vector3 torqueAxis = Vector3.Cross(impulseVelocity.normalized, Vector3.up);
            if (torqueAxis.sqrMagnitude < 0.01f) torqueAxis = preferredSpinAxis;
            angularVelDeg = Vector3.ClampMagnitude(
                angularVelDeg + torqueAxis.normalized * Random.Range(75f, 145f),
                220f);
            wobbleEnergy = Mathf.Clamp(wobbleEnergy + 1.4f, 0f, 2.5f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 1e-6f || dt > 0.1f) return;

            float t = Time.time + phase;
            wobbleEnergy = Mathf.Max(0f, wobbleEnergy - dt * 0.65f);

            // 1. 探测玩家靠近时的微弱空气尾流扰动（飘过身边时物件自然被气流轻推旋转）
            Vector3 wakeAccel = SamplePlayerWake(dt);

            if (kind == AmbientKind.TetheredStrap)
            {
                UpdateTetheredStrap(t, wakeAccel);
                return;
            }

            // 2. 柔和通风微气流：围绕所属舱段轻缓浮动（绝不钉死在原地，也不会丢到死角）
            Vector3 gentlePocket = homePosition + new Vector3(
                Mathf.Sin(t * 0.42f) * (wanderRadius * 0.45f),
                Mathf.Sin(t * 0.58f + 1.1f) * (wanderRadius * 0.55f),
                Mathf.Cos(t * 0.36f + 0.6f) * (wanderRadius * 0.45f));

            Vector3 toPocket = gentlePocket - transform.position;
            float distFromHome = (transform.position - homePosition).magnitude;
            float restoreGain = distFromHome > wanderRadius ? 0.65f : 0.16f;
            velocity += (toPocket * restoreGain + wakeAccel) * dt;
            velocity *= Mathf.Exp(-linearDrag * dt);
            if (velocity.magnitude > 1.45f) velocity = velocity.normalized * 1.45f;

            // 3. 真实舱壁/隔墙球体碰撞弹性反射（永不穿模）
            Vector3 move = velocity * dt;
            float moveLen = move.magnitude;
            if (moveLen > 1e-5f)
            {
                Vector3 dir = move / moveLen;
                if (Physics.SphereCast(
                    transform.position,
                    boundingRadius,
                    dir,
                    out RaycastHit hit,
                    moveLen + 0.01f,
                    BoundaryLayerMask,
                    QueryTriggerInteraction.Ignore))
                {
                    float safeDist = Mathf.Max(0f, hit.distance - 0.01f);
                    transform.position += dir * safeDist;
                    velocity = Vector3.Reflect(velocity, hit.normal) * 0.52f;
                    angularVelDeg = Vector3.Cross(hit.normal, dir).normalized * Mathf.Max(45f, angularVelDeg.magnitude * 0.85f);
                    wobbleEnergy = Mathf.Clamp(wobbleEnergy + 0.85f, 0f, 2.2f);
                }
                else
                {
                    transform.position += move;
                }
            }

            // 4. 三轴微重力自转（自然回归柔和慢翻滚）
            Vector3 targetSpin = preferredSpinAxis * baseSpinDegPerSec;
            angularVelDeg = Vector3.Lerp(angularVelDeg, targetSpin, 1f - Mathf.Exp(-angularDrag * dt));
            transform.Rotate(angularVelDeg * dt, Space.World);

            // 5. 天宫水球表面张力毛细微震（呼吸形变）
            if (kind == AmbientKind.WaterDroplet)
            {
                float amp = 0.045f + wobbleEnergy * 0.055f;
                float sx = 1f + Mathf.Sin(t * 2.9f) * amp;
                float sy = 1f + Mathf.Sin(t * 3.4f + 2.09f) * amp;
                float sz = 1f / Mathf.Max(0.75f, sx * sy); // 保持体积近似守恒
                transform.localScale = new Vector3(
                    baseLocalScale.x * sx,
                    baseLocalScale.y * sy,
                    baseLocalScale.z * sz);
            }
        }

        private void UpdateTetheredStrap(float t, Vector3 wakeAccel)
        {
            if (wakeAccel.sqrMagnitude > 0.04f)
            {
                wobbleEnergy = Mathf.Clamp(wobbleEnergy + Time.deltaTime * 1.6f, 0f, 2.0f);
            }

            float swayAmp = 12f + wobbleEnergy * 18f;
            float pitch = Mathf.Sin(t * 1.15f) * swayAmp;
            float roll = Mathf.Cos(t * 0.85f + 0.7f) * (swayAmp * 0.72f);
            float yaw = Mathf.Sin(t * 0.62f + 1.4f) * (swayAmp * 0.45f);
            transform.rotation = homeRotation * Quaternion.Euler(pitch, yaw, roll);
        }

        private Vector3 SamplePlayerWake(float dt)
        {
            if (cachedPlayerCam == null)
            {
                var mainCam = Camera.main;
                if (mainCam != null) cachedPlayerCam = mainCam.transform;
                else return Vector3.zero;
            }

            Vector3 camPos = cachedPlayerCam.position;
            if (!hasLastCamPos)
            {
                lastPlayerCamPos = camPos;
                hasLastCamPos = true;
                return Vector3.zero;
            }

            Vector3 camVel = (camPos - lastPlayerCamPos) / Mathf.Max(dt, 1e-4f);
            lastPlayerCamPos = camPos;

            float camSpeed = camVel.magnitude;
            if (camSpeed < 0.14f || camSpeed > 12f) return Vector3.zero;

            Vector3 offset = transform.position - camPos;
            float dist = offset.magnitude;
            if (dist < 0.05f || dist > wakeInfluenceRadius) return Vector3.zero;

            float falloff = 1f - (dist / wakeInfluenceRadius);
            falloff *= falloff;

            // 切向微弱卷吸 + 轻柔推开，模拟宇航员飘过身旁的空气尾流
            Vector3 push = (camVel.normalized * 0.55f + offset.normalized * 0.45f).normalized;
            float strength = Mathf.Min(camSpeed, 2.5f) * falloff * 1.65f;
            angularVelDeg = Vector3.ClampMagnitude(
                angularVelDeg + Vector3.Cross(offset.normalized, camVel.normalized) * (falloff * 48f * dt * 10f),
                180f);
            return push * strength;
        }
    }
}
