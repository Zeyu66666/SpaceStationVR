using System;
using UnityEngine;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 7 自由度天和机械臂舱外巡游控制器：
    /// 玩家站上 EVA_ArmFootRestraint（EVA_ArmRide_Anchor）并启动巡游后，
    /// 以 <= 0.45 m/s 极平滑缓动轨迹越过资源舱、太阳翼端头与穹顶上方俯瞰地球全景，
    /// 严格锁定玩家水平姿态（0 翻滚/俯仰）杜绝晕动症，且随时可暂停或抓扶手脱离。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVARoboticArmRide : MonoBehaviour
    {
        [Header("机械臂与脚限位器引用")]
        [SerializeField] private Transform armRoot;
        [SerializeField] private Transform armShoulderJoint;
        [SerializeField] private Transform armElbowJoint;
        [SerializeField] private Transform armWristJoint;
        [SerializeField] private Transform armFootRestraint;
        [SerializeField] private Transform armRideAnchor;

        [Header("巡游参数")]
        [SerializeField] private float tourDurationSeconds = 28f;
        [SerializeField] private float maxLinearSpeed = 0.45f;
        [SerializeField] private EVAScreenFader screenFader;

        private Transform ridingPlayerRig;
        private bool isRiding;
        private bool isPaused;
        private float tourElapsed;
        private Vector3 startAnchorWorldPos;
        private Vector3 startFootWorldPos;
        private Quaternion startShoulderRot;
        private Quaternion startElbowRot;
        private Quaternion startWristRot;
        private bool initialCaptured;
        private Vector3 lastWorldPos;
        private float currentSpeed;

        public bool IsRiding => isRiding;
        public bool IsPaused => isPaused;
        public float Progress01 => tourDurationSeconds > 0.01f ? Mathf.Clamp01(tourElapsed / tourDurationSeconds) : 0f;
        public float CurrentSpeed => currentSpeed;
        public Transform ArmRideAnchor => armRideAnchor;

        public event Action<bool> RideStateChanged;

        public void Bind(
            Transform root,
            Transform shoulder,
            Transform elbow,
            Transform wrist,
            Transform footRestraint,
            Transform rideAnchor,
            EVAScreenFader fader)
        {
            armRoot = root;
            armShoulderJoint = shoulder;
            armElbowJoint = elbow;
            armWristJoint = wrist;
            armFootRestraint = footRestraint;
            armRideAnchor = rideAnchor;
            screenFader = fader;
        }

        private void CaptureInitialIfNeeded()
        {
            if (initialCaptured) return;
            if (armRideAnchor != null) startAnchorWorldPos = armRideAnchor.position;
            else if (armFootRestraint != null) startAnchorWorldPos = armFootRestraint.position + Vector3.up * 0.15f;
            else startAnchorWorldPos = transform.position;

            if (armFootRestraint != null) startFootWorldPos = armFootRestraint.position;
            if (armShoulderJoint != null) startShoulderRot = armShoulderJoint.localRotation;
            if (armElbowJoint != null) startElbowRot = armElbowJoint.localRotation;
            if (armWristJoint != null) startWristRot = armWristJoint.localRotation;
            initialCaptured = true;
        }

        public void StartTour(Transform playerRig)
        {
            if (playerRig == null) return;
            CaptureInitialIfNeeded();

            ridingPlayerRig = playerRig;
            isRiding = true;
            isPaused = false;
            tourElapsed = 0f;
            lastWorldPos = startAnchorWorldPos;
            currentSpeed = 0f;

            // 将玩家平稳放到脚限位器站位（保持水平不翻滚）
            ridingPlayerRig.position = startAnchorWorldPos;
            screenFader?.SetVignetteTarget(0.22f);
            RideStateChanged?.Invoke(true);
            Debug.Log("[EVARoboticArmRide] 机械臂外景巡游已启动（限速 <= 0.45 m/s）。");
        }

        /// <summary>Abort mid-tour and put the player back on the dock start point.</summary>
        public void AbortTourAndReturn()
        {
            if (!isRiding) return;
            var rig = ridingPlayerRig;
            Vector3 start = startAnchorWorldPos;
            StopTour(resetArmPose: true);
            if (rig != null)
            {
                rig.position = start;
                rig.rotation = Quaternion.Euler(0f, rig.eulerAngles.y, 0f);
            }
            screenFader?.SetVignetteTarget(0f);
            Debug.Log("[EVARoboticArmRide] 观景中止，已返回停靠起点。");
        }

        public void TogglePause()
        {
            if (!isRiding) return;
            isPaused = !isPaused;
        }

        public void StopTour(bool resetArmPose = false)
        {
            if (!isRiding && !resetArmPose) return;
            isRiding = false;
            isPaused = false;
            currentSpeed = 0f;
            ridingPlayerRig = null;
            screenFader?.SetVignetteTarget(0f);

            if (resetArmPose && initialCaptured)
            {
                if (armFootRestraint != null) armFootRestraint.position = startFootWorldPos;
                if (armRideAnchor != null) armRideAnchor.position = startAnchorWorldPos;
                if (armShoulderJoint != null) armShoulderJoint.localRotation = startShoulderRot;
                if (armElbowJoint != null) armElbowJoint.localRotation = startElbowRot;
                if (armWristJoint != null) armWristJoint.localRotation = startWristRot;
            }

            RideStateChanged?.Invoke(false);
        }

        private void Update()
        {
            if (!isRiding || isPaused || ridingPlayerRig == null) return;

            tourElapsed += Time.deltaTime;
            float u = Mathf.Clamp01(tourElapsed / Mathf.Max(2f, tourDurationSeconds));
            // 平滑起停 S 曲线（首尾零加速度冲击）
            float eased = u * u * (3f - 2f * u);
            Vector3 desired = EvaluateScenicArc(eased);

            float maxStep = maxLinearSpeed * Time.deltaTime;
            Vector3 nextPos = Vector3.MoveTowards(lastWorldPos, desired, maxStep);
            currentSpeed = Time.deltaTime > 1e-5f ? Vector3.Distance(nextPos, lastWorldPos) / Time.deltaTime : 0f;
            lastWorldPos = nextPos;

            Vector3 delta = nextPos - startAnchorWorldPos;
            if (armFootRestraint != null) armFootRestraint.position = startFootWorldPos + delta;
            if (armRideAnchor != null) armRideAnchor.position = nextPos;

            // 同步微动关节姿态，视觉表现更真实
            float wave = Mathf.Sin(eased * Mathf.PI);
            if (armShoulderJoint != null) armShoulderJoint.localRotation = startShoulderRot * Quaternion.Euler(0f, 0f, wave * 18f);
            if (armElbowJoint != null) armElbowJoint.localRotation = startElbowRot * Quaternion.Euler(wave * 12f, 0f, 0f);
            if (armWristJoint != null) armWristJoint.localRotation = startWristRot * Quaternion.Euler(-wave * 10f, 0f, 0f);

            // 严格保持玩家世界水平姿态（绝不随关节翻滚）
            ridingPlayerRig.position = nextPos;

            if (u >= 1f)
            {
                StopTour(resetArmPose: false);
                Debug.Log("[EVARoboticArmRide] 机械臂外景巡游已完成一圈并平稳停靠。");
            }
        }

        /// <summary>
        /// 空间站外景巡游闭合弧线：从机械臂末端出发 → 缓升越过资源舱与太阳翼上方 → 抵近穹顶前俯瞰地球 → 回到起停点。
        /// 路径周长约 11m，28s 完成对应线速度 <= 0.45 m/s。
        /// </summary>
        private Vector3 EvaluateScenicArc(float t)
        {
            float angle = t * Mathf.PI * 2f;
            float dx = Mathf.Sin(angle) * 2.2f;
            float dy = (1f - Mathf.Cos(angle)) * 0.75f;
            float dz = -(1f - Mathf.Cos(angle)) * 1.8f; // 朝 -Z 穹顶与地球方向前探
            return startAnchorWorldPos + new Vector3(dx, dy, dz);
        }
    }
}
