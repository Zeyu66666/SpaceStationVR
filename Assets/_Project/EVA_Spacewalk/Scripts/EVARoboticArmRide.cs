using System;
using UnityEngine;
using SpaceStationVR.Dawn;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 7 自由度天和机械臂舱外巡游控制器：
    /// 玩家站上 EVA_ArmFootRestraint（EVA_ArmRide_Anchor）并启动巡游后，
    /// 以 <= 0.45 m/s 极平滑缓动轨迹越过资源舱、太阳翼端头与穹顶上方俯瞰地球全景，
    /// 保持头显跟踪，平台不附加翻滚或俯仰。允许暂停或提前减速回到停靠点。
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
        private Vector3 mountFrom, bodyOffset;
        private float mounting, mountDuration;
        private Vector3 dockingVelocity;
        public bool Docking { get; private set; }
        public float Seating => !isRiding?0:mountDuration<=0?1:Mathf.Clamp01(mounting/mountDuration);
        public bool Boarding => isRiding && mounting<mountDuration;
        public Vector3 Ankle(int side) => (armRideAnchor?armRideAnchor.position:lastWorldPos)+
            new Vector3(-.15f*side,.133f,.053f);

        public OrbitPayload Freight { get; internal set; }
        public bool IsRiding => isRiding;
        public bool IsPaused => isPaused;
        public float Progress01 => tourDurationSeconds > 0.01f ? Mathf.Clamp01((mounting+tourElapsed) / (mountDuration+tourDurationSeconds)) : 0f;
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
            if (!playerRig || isRiding || OrbitMenu.Blocked) return;
            if(Freight && Freight.Busy)
            {
                if(OrbitTraverse.Current) OrbitTraverse.Current.Notify("机械臂正在运货，复位后可登乘");
                return;
            }
            CaptureInitialIfNeeded();
            var line=GetComponent<EVASafetyTether>();
            var drive=GetComponent<EVASpaceLocomotion>();
            var air=GetComponent<EVAAirlockSequence>();
            if(line && line.IsReeling || OrbitTraverse.HasControl || drive && drive.IsClimbing ||
                air && air.ReturningToPort) return;
            bool seat=OrbitTraverse.Current && Camera.main && air && air.IsOutside && !air.IsStaffDemo;
            mounting=mountDuration=0;
            bodyOffset=Vector3.zero;
            if(seat)
            {
                var eyes=Camera.main.transform;
                // The deck is a physical station, not a teleport destination.
                if(Vector3.Distance(eyes.position,startAnchorWorldPos)>2.35f)
                {
                    OrbitTraverse.Current.Notify("靠近机械臂脚限位器后再登乘");
                    return;
                }
                OrbitTraverse.Current.Cancel();
                if(drive)
                {
                    if(drive.IsJetpackEnabled) drive.SetJetpackEnabled(false);
                    drive.SettleAtRail();
                }
                mountFrom=playerRig.position;
                bodyOffset=Vector3.up*1.497f-(eyes.position-playerRig.position);
                float length=Vector3.Distance(mountFrom,startAnchorWorldPos+bodyOffset);
                mountDuration=Mathf.Max(.69f,length*(UnityEngine.XR.XRSettings.isDeviceActive?2.45f:1.97f));
            }

            ridingPlayerRig = playerRig;
            isRiding = true;
            Docking = false;
            dockingVelocity = Vector3.zero;
            isPaused = false;
            tourElapsed = 0f;
            lastWorldPos = startAnchorWorldPos;
            currentSpeed = 0f;

            // 将玩家平稳放到脚限位器站位（保持水平不翻滚）
            if(mountDuration<=0) ridingPlayerRig.position = startAnchorWorldPos+bodyOffset;
            screenFader?.SetVignetteTarget(0.22f);
            RideStateChanged?.Invoke(true);
            Debug.Log("[EVARoboticArmRide] 机械臂外景巡游已启动（限速 <= 0.45 m/s）。");
        }

        // Cancelling a transfer releases the boots where the player is. Once
        // locked, keep the platform and the occupant together all the way back.
        public void AbortTourAndReturn()
        {
            if (!isRiding || Docking) return;
            if (Boarding || (lastWorldPos - startAnchorWorldPos).sqrMagnitude < .000001f)
            {
                StopTour(true);
                return;
            }
            isPaused = false;
            Docking = true;
        }

        public void TogglePause()
        {
            if (!isRiding || Docking) return;
            isPaused = !isPaused;
        }

        public void StopTour(bool resetArmPose = false)
        {
            if (!isRiding && !resetArmPose) return;
            isRiding = false;
            Docking = false;
            dockingVelocity = Vector3.zero;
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
            if (!isRiding || isPaused || ridingPlayerRig == null || OrbitMenu.Blocked || Time.deltaTime<=0f) return;
            if(Boarding)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                mounting=Mathf.Min(mountDuration,mounting+dt);
                var end=startAnchorWorldPos+bodyOffset;
                var t=Seating;
                // Lift shoulders clear of the rail before swinging the boots
                // over the edge. Keep tracking relative to the moving XR rig.
                var pos=Vector3.Lerp(mountFrom,end,Mathf.SmoothStep(0,1,t));
                float clearance=Mathf.Sin(Mathf.PI*t);
                pos.y+=.11f*clearance*clearance;
                ridingPlayerRig.position=pos;
                if(!Boarding) GetComponent<EVAAudioAtmosphere>()?.PlayBoneConductionTap(null,.34f,.085f);
                return;
            }

            float step = Mathf.Min(Time.deltaTime,.05f);
            if (!Docking) tourElapsed += step;
            float u = Mathf.Clamp01(tourElapsed / Mathf.Max(2f, tourDurationSeconds));
            float eased = u * u * (3f - 2f * u);
            Vector3 nextPos;
            if (Docking)
            {
                // Brake into the shortest return, retaining continuous velocity
                // through the turn. Reduce closing speed close to the foot plate.
                Vector3 home = startAnchorWorldPos - lastWorldPos;
                float speed = Mathf.Min(maxLinearSpeed, Mathf.Sqrt(1.25f * home.magnitude));
                dockingVelocity = Vector3.MoveTowards(dockingVelocity, home.normalized * speed, .82f * step);
                nextPos = lastWorldPos + dockingVelocity * step;
                if (home.magnitude <= maxLinearSpeed * step && dockingVelocity.magnitude < .08f)
                    nextPos = startAnchorWorldPos;
            }
            else
            {
                nextPos = Vector3.MoveTowards(lastWorldPos, EvaluateScenicArc(eased), maxLinearSpeed * step);
                dockingVelocity = (nextPos - lastWorldPos) / Mathf.Max(.00001f,step);
            }
            currentSpeed = Vector3.Distance(nextPos,lastWorldPos) / Mathf.Max(.00001f,Time.deltaTime);
            lastWorldPos = nextPos;

            Vector3 delta = nextPos - startAnchorWorldPos;
            if (armFootRestraint != null) armFootRestraint.position = startFootWorldPos + delta;
            if (armRideAnchor != null) armRideAnchor.position = nextPos;

            // 同步微动关节姿态，视觉表现更真实
            float wave = Mathf.Sqrt(Mathf.Clamp01(delta.y / 1.8f));
            if (armShoulderJoint != null) armShoulderJoint.localRotation = startShoulderRot * Quaternion.Euler(0f, 0f, wave * 18f);
            if (armElbowJoint != null) armElbowJoint.localRotation = startElbowRot * Quaternion.Euler(wave * 12f, 0f, 0f);
            if (armWristJoint != null) armWristJoint.localRotation = startWristRot * Quaternion.Euler(-wave * 10f, 0f, 0f);

            // 严格保持玩家世界水平姿态（绝不随关节翻滚）
            ridingPlayerRig.position = nextPos+bodyOffset;

            if ((Docking || u >= 1f) && (nextPos-startAnchorWorldPos).sqrMagnitude < .0000000001f)
            {
                StopTour(resetArmPose: true);
                Debug.Log("[EVARoboticArmRide] 机械臂已平稳停靠。");
            }
        }

        /// <summary>
        /// 由停靠点向站体上方抬升并环视地球。远端向气闸方向回收，
        /// 留出安全绳余量。28 秒的平滑轨迹峰值速度约 0.43 m/s。
        /// </summary>
        private Vector3 EvaluateScenicArc(float t)
        {
            float angle = t * Mathf.PI * 2f;
            float dx = Mathf.Sin(angle) * 1.27f;
            float lift = 1f - Mathf.Cos(angle);
            float dy = lift * .90f;
            float dz = lift * .44f;
            return startAnchorWorldPos + new Vector3(dx, dy, dz);
        }
    }
}
