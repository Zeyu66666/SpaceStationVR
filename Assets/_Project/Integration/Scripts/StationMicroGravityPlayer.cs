using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内真实微重力悬浮与扶手飘行系统（同时支持 VR 手柄抓扶手与 PC 3D 失重漂浮）：
    /// 1. 舱内 3D 微重力惯性漂浮（动量守恒 + 柔和空气阻尼制动 + 可随时一键制动，锁死水平零翻滚防晕动）；
    /// 2. 静止悬浮时极轻微的微重力呼吸飘荡（振幅 1.8 cm，零翻滚，让大脑立刻感知"悬浮在太空中"）；
    /// 3. 20 根天和蓝色扶手支持 VR 抓拉反推漂移，以及点击平滑飘向扶手抓稳停靠；
    /// 4. 出舱（SpaceStation_Interior 隐藏）时自动休眠，把舱外控制权完全交给 EVA 舱外移动系统。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationMicroGravityPlayer : MonoBehaviour
    {
        [Header("核心引用")]
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private GameObject spaceStationInterior;

        [Header("失重漂浮手感")]
        [SerializeField] private float indoorAcceleration = 3.2f;
        [SerializeField] private float maxIndoorDriftSpeed = 1.85f;
        [SerializeField] private float indoorLinearDrag = 1.45f;
        [SerializeField] private float handrailPullMultiplier = 1.15f;
        [SerializeField] private float handrailGlideDuration = 0.55f;

        [Header("防晕动微重力悬浮呼吸微荡")]
        [SerializeField] private bool enableMicroBob = true;
        [SerializeField] private float bobVerticalAmplitude = 0.018f;
        [SerializeField] private float bobLateralAmplitude = 0.008f;
        [SerializeField] private float bobFrequency = 1.35f;

        private readonly List<StationInteriorHandrail> handrails = new List<StationInteriorHandrail>();
        private Vector3 velocity;
        private Vector3 appliedBobOffset;
        private IXRInteractor activeGrabHand;
        private Vector3 lastHandLocalPos;
        private Vector3 lastPullVelocity;
        private bool isGlidingToHandrail;
        private Vector3 glideStartPos;
        private Vector3 glideTargetPos;
        private float glideElapsed;

        public Vector3 CurrentVelocity => velocity;
        public bool IsIndoorsActive => spaceStationInterior == null || spaceStationInterior.activeInHierarchy;
        public bool IsFloatingOffFloor => playerRig != null && playerRig.position.y > -1.45f;

        public void Bind(Transform rig, Transform camOffset, GameObject interiorRoot, IEnumerable<StationInteriorHandrail> railList)
        {
            playerRig = rig;
            cameraOffset = camOffset;
            spaceStationInterior = interiorRoot;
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
            if (cameraOffset == null && playerRig != null)
            {
                var cam = playerRig.GetComponentInChildren<Camera>(true);
                if (cam != null) cameraOffset = cam.transform.parent;
            }
            if (spaceStationInterior == null)
            {
                spaceStationInterior = GameObject.Find("SpaceStation_Interior");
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

        /// <summary>施加 3D 微重力推进输入（方向为世界空间单位向量）。</summary>
        public void ApplyIndoorThrust(Vector3 worldDir, float speedMultiplier, float dt)
        {
            if (!IsIndoorsActive || playerRig == null || dt <= 1e-6f) return;

            isGlidingToHandrail = false;
            float maxSpeed = maxIndoorDriftSpeed * Mathf.Max(0.5f, speedMultiplier);
            float accel = indoorAcceleration * Mathf.Max(0.5f, speedMultiplier);

            if (worldDir.sqrMagnitude > 1e-4f)
            {
                velocity += worldDir.normalized * (accel * dt);
                if (velocity.magnitude > maxSpeed)
                {
                    velocity = velocity.normalized * maxSpeed;
                }
            }
        }

        /// <summary>抓稳制动：瞬间清零漂移惯性（模拟手抓住扶手停稳）。</summary>
        public void Brake()
        {
            velocity = Vector3.zero;
            lastPullVelocity = Vector3.zero;
            isGlidingToHandrail = false;
        }

        /// <summary>平滑飘向指定舱内扶手旁并停稳。</summary>
        public void GlideToHandrail(StationInteriorHandrail rail)
        {
            if (!IsIndoorsActive || playerRig == null || rail == null) return;
            var col = rail.GetComponentInChildren<Collider>();
            Vector3 railCenter = col != null ? col.bounds.center : rail.transform.position;

            // 让眼部停在扶手内侧约 0.55 m 处（面向中轴，不贴进墙里）
            Vector3 inward = new Vector3(-Mathf.Sign(railCenter.x) * 0.52f, -1.25f, 0f);
            if (Mathf.Abs(railCenter.x) < 0.7f) inward.x = 0f; // 顶棚扶手保持在正下方

            Vector3 desiredRigPos = ClampIndoorRigPosition(railCenter + inward);
            glideStartPos = playerRig.position;
            glideTargetPos = desiredRigPos;
            glideElapsed = 0f;
            isGlidingToHandrail = true;
            velocity = Vector3.zero;
        }

        private void OnHandrailGrabStarted(StationInteriorHandrail rail, SelectEnterEventArgs args)
        {
            if (!IsIndoorsActive || playerRig == null) return;
            isGlidingToHandrail = false;
            activeGrabHand = args.interactorObject;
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
                velocity = Vector3.ClampMagnitude(lastPullVelocity, maxIndoorDriftSpeed * 0.75f);
            }
        }

        private void OnHandrailActivated(StationInteriorHandrail rail, ActivateEventArgs args)
        {
            GlideToHandrail(rail);
        }

        private void Update()
        {
            if (playerRig == null) return;

            if (!IsIndoorsActive)
            {
                // 出舱期间完全休眠并清掉微荡偏移，绝不干扰 EVA 舱外系统
                velocity = Vector3.zero;
                activeGrabHand = null;
                isGlidingToHandrail = false;
                ClearAppliedBob();
                return;
            }

            if (Application.isBatchMode) return;

            float dt = Time.deltaTime;
            if (dt <= 1e-6f) return;

            // 1. 扶手平滑停靠缓动
            if (isGlidingToHandrail)
            {
                glideElapsed += dt;
                float u = Mathf.Clamp01(glideElapsed / Mathf.Max(0.15f, handrailGlideDuration));
                float eased = u * u * (3f - 2f * u);
                playerRig.position = Vector3.Lerp(glideStartPos, glideTargetPos, eased);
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
                playerRig.position = ClampIndoorRigPosition(playerRig.position + worldMove);
                lastPullVelocity = Vector3.Lerp(lastPullVelocity, worldMove / dt, 0.45f);
            }
            // 3. 3D 失重惯性滑行 + 温和空气阻尼
            else if (velocity.sqrMagnitude > 1e-5f)
            {
                Vector3 rawNext = playerRig.position + velocity * dt;
                Vector3 clampedNext = ClampIndoorRigPosition(rawNext);

                // 碰到舱壁/顶棚/地板边界时自动消掉法向分速度，顺滑贴壁滑行
                if (!Mathf.Approximately(rawNext.x, clampedNext.x)) velocity.x = 0f;
                if (!Mathf.Approximately(rawNext.y, clampedNext.y)) velocity.y = 0f;
                if (!Mathf.Approximately(rawNext.z, clampedNext.z)) velocity.z = 0f;

                playerRig.position = clampedNext;

                float damp = Mathf.Exp(-indoorLinearDrag * dt);
                velocity *= damp;
                if (velocity.sqrMagnitude < 0.0004f) velocity = Vector3.zero;
            }

            // 4. 极轻微失重悬浮呼吸微荡（叠加到 CameraOffset，零翻滚防晕动）
            UpdateMicroBob();
        }

        private void UpdateMicroBob()
        {
            if (!enableMicroBob || cameraOffset == null)
            {
                ClearAppliedBob();
                return;
            }

            // 先扣掉上一帧加过的偏移，保证与 XROrigin 相机高度零漂移叠加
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
        /// 舱内 3D 悬浮活动包络（允许自由上下悬浮到高处去拿漂浮零件，同时防穿出四舱外壳）：
        /// 地板 Y=-1.55，眼高约 Rig.y + 1.36，故大柱段可上浮至 Rig.y = +0.42（眼高 +1.78，直达顶棚扶手与高空零件）。
        /// </summary>
        public static Vector3 ClampIndoorRigPosition(Vector3 pos)
        {
            pos.z = Mathf.Clamp(pos.z, -7.55f, 9.75f);
            bool inCoreHall = pos.z >= -5.20f && pos.z <= 1.55f;
            float halfX = inCoreHall ? 1.32f : 1.02f;
            float minY = -1.55f;
            float maxY = inCoreHall ? 0.45f : -0.15f;

            pos.x = Mathf.Clamp(pos.x, -halfX, halfX);
            pos.y = Mathf.Clamp(pos.y, minY, maxY);
            return pos;
        }
    }
}
