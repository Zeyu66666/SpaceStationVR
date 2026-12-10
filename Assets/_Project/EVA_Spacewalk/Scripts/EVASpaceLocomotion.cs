using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 舱外防晕动太空移动系统（仅在 IsOutside 时启用，舱内自动停用以保留成员 B 瞬移与交互）：
    /// 1. 默认模式：双手抓 12 根金色扶手攀爬（Grip 拉动反推 + 松手低速惯性 Drag=2.0 + 骨传导闷响震动）；
    /// 2. 默认模式：射线点击任意金色扶手/平台安全定向跃迁（0.55s 平滑缓动 + 边缘晕影）；
    /// 3. 可选进阶：MMU 氮气冷气喷射背包（限速 <= 1.2 m/s、锁死 Roll/Pitch 翻滚、叠加 Tunneling Vignette）。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVASpaceLocomotion : MonoBehaviour
    {
        [Header("玩家底座引用")]
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform mainCamera;
        [SerializeField] private TeleportationProvider teleportationProvider;
        [SerializeField] private ActionBasedControllerManager[] controllerManagers;

        [Header("协作模块")]
        [SerializeField] private EVAAudioAtmosphere audioAtmosphere;
        [SerializeField] private EVAScreenFader screenFader;
        [SerializeField] private EVARoboticArmRide roboticArmRide;
        [SerializeField] private EVAInspectController inspectController;
        [SerializeField] private ParticleSystem jetpackThrusterVfx;

        [Header("防晕动物理参数")]
        [SerializeField] private float climbPullMultiplier = 1.15f;
        [SerializeField] private float climbInertiaDrag = 2.0f;
        [SerializeField] private float maxJetpackSpeed = 1.2f;
        [SerializeField] private float jetpackAcceleration = 1.6f;
        [SerializeField] private float jetpackDamping = 1.8f;
        [SerializeField] private float anchorLeapDuration = 0.55f;

        private readonly List<EVAHandrail> registeredHandrails = new List<EVAHandrail>();
        private bool isExteriorActive;
        private bool jetpackEnabled;
        private Vector3 velocity;
        private Coroutine leapRoutine;

        private IXRInteractor activeGrabHand;
        private Vector3 lastHandLocalPos;
        private Vector3 lastPullVelocity;

        public bool IsExteriorActive => isExteriorActive;
        public bool IsJetpackEnabled => jetpackEnabled;
        public Vector3 CurrentVelocity => velocity;
        public float MaxJetpackSpeed => maxJetpackSpeed;
        public bool IsClimbing => activeGrabHand != null;

        public event Action<bool> JetpackModeChanged;
        public event Action AirlockReturnRequested;
        public event Action AirlockLadderExitRequested;

        public void Bind(
            Transform rig,
            Transform cam,
            TeleportationProvider tp,
            ActionBasedControllerManager[] managers,
            EVAAudioAtmosphere audio,
            EVAScreenFader fader,
            EVARoboticArmRide armRide,
            EVAInspectController inspect,
            ParticleSystem thrusterVfx)
        {
            playerRig = rig;
            mainCamera = cam;
            teleportationProvider = tp;
            controllerManagers = managers;
            audioAtmosphere = audio;
            screenFader = fader;
            roboticArmRide = armRide;
            inspectController = inspect;
            jetpackThrusterVfx = thrusterVfx;
        }

        public void RegisterHandrails(IEnumerable<EVAHandrail> handrails)
        {
            UnregisterAllHandrails();
            if (handrails == null) return;
            foreach (var h in handrails)
            {
                if (h == null || registeredHandrails.Contains(h)) continue;
                registeredHandrails.Add(h);
                h.GrabStarted += OnHandrailGrabStarted;
                h.GrabEnded += OnHandrailGrabEnded;
                h.AnchorActivated += OnHandrailAnchorActivated;
            }
        }

        private void OnDestroy()
        {
            UnregisterAllHandrails();
        }

        private void UnregisterAllHandrails()
        {
            for (int i = 0; i < registeredHandrails.Count; i++)
            {
                var h = registeredHandrails[i];
                if (h == null) continue;
                h.GrabStarted -= OnHandrailGrabStarted;
                h.GrabEnded -= OnHandrailGrabEnded;
                h.AnchorActivated -= OnHandrailAnchorActivated;
            }
            registeredHandrails.Clear();
        }

        /// <summary>切换舱内/舱外移动接管状态。</summary>
        public void SetExteriorActive(bool active)
        {
            isExteriorActive = active;
            velocity = Vector3.zero;
            activeGrabHand = null;
            if (leapRoutine != null)
            {
                StopCoroutine(leapRoutine);
                leapRoutine = null;
            }

            // 舱外关闭地面瞬移，舱内恢复
            if (teleportationProvider != null) teleportationProvider.enabled = !active;
            if (controllerManagers != null)
            {
                for (int i = 0; i < controllerManagers.Length; i++)
                {
                    if (controllerManagers[i] != null)
                    {
                        controllerManagers[i].smoothMotionEnabled = false;
                        controllerManagers[i].smoothTurnEnabled = false;
                    }
                }
            }

            if (!active)
            {
                SetJetpackEnabled(false);
                screenFader?.SetVignetteTarget(0f);
            }
        }

        public void ToggleJetpack() => SetJetpackEnabled(!jetpackEnabled);

        public void SetJetpackEnabled(bool enabled)
        {
            jetpackEnabled = enabled && isExteriorActive;
            if (!jetpackEnabled && jetpackThrusterVfx != null && jetpackThrusterVfx.isPlaying)
            {
                jetpackThrusterVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (!jetpackEnabled && screenFader != null && (roboticArmRide == null || !roboticArmRide.IsRiding))
            {
                screenFader.SetVignetteTarget(0f);
            }
            JetpackModeChanged?.Invoke(jetpackEnabled);
            Debug.Log("[EVASpaceLocomotion] MMU 冷气喷射背包：" + (jetpackEnabled ? "已开启（限速 1.2 m/s）" : "已关闭"));
        }

        private void OnHandrailGrabStarted(EVAHandrail rail, SelectEnterEventArgs args)
        {
            if (rail.Role == EVAHandrailRole.AirlockLadder && !isExteriorActive)
            {
                AirlockLadderExitRequested?.Invoke();
                return;
            }

            if (!isExteriorActive) return;

            // 抓扶手时自动脱离机械臂巡游，保障玩家随时可控
            if (roboticArmRide != null && roboticArmRide.IsRiding)
            {
                roboticArmRide.StopTour(resetArmPose: false);
            }
            if (leapRoutine != null)
            {
                StopCoroutine(leapRoutine);
                leapRoutine = null;
            }

            activeGrabHand = args.interactorObject;
            if (activeGrabHand != null && playerRig != null)
            {
                lastHandLocalPos = playerRig.InverseTransformPoint(activeGrabHand.transform.position);
            }
            velocity = Vector3.zero;
            lastPullVelocity = Vector3.zero;
            audioAtmosphere?.PlayBoneConductionTap(activeGrabHand, 0.48f, 0.14f);
        }

        private void OnHandrailGrabEnded(EVAHandrail rail, SelectExitEventArgs args)
        {
            if (activeGrabHand == args.interactorObject)
            {
                activeGrabHand = null;
                velocity = Vector3.ClampMagnitude(lastPullVelocity, 0.9f);
            }
        }

        private void OnHandrailAnchorActivated(EVAHandrail rail, ActivateEventArgs args)
        {
            if (rail.Role == EVAHandrailRole.AirlockLadder && !isExteriorActive)
            {
                AirlockLadderExitRequested?.Invoke();
                return;
            }

            if (!isExteriorActive) return;

            if (rail.Role == EVAHandrailRole.AirlockReturn)
            {
                AirlockReturnRequested?.Invoke();
                return;
            }

            if (rail.Role == EVAHandrailRole.RoboticArmMount)
            {
                Vector3 targetPos = rail.AnchorTransform.position;
                LeapToPosition(targetPos, () =>
                {
                    inspectController?.CompleteCheckpoint(0);
                    audioAtmosphere?.PlayBoneConductionTap(args.interactorObject, 0.45f, 0.15f);
                });
                return;
            }

            // 舱外普通金色扶手：安全平滑跃迁到扶手旁
            Vector3 grabPos = rail.AnchorTransform.position - Vector3.up * 0.95f;
            LeapToPosition(grabPos, () => audioAtmosphere?.PlayBoneConductionTap(args.interactorObject, 0.35f, 0.10f));
        }

        public void LeapToPosition(Vector3 targetRigPos, Action onArrived = null)
        {
            if (!isExteriorActive || playerRig == null) return;
            if (roboticArmRide != null && roboticArmRide.IsRiding) roboticArmRide.StopTour(resetArmPose: false);
            if (leapRoutine != null) StopCoroutine(leapRoutine);
            leapRoutine = StartCoroutine(LeapRoutine(targetRigPos, onArrived));
        }

        private IEnumerator LeapRoutine(Vector3 targetPos, Action onArrived)
        {
            velocity = Vector3.zero;
            Vector3 startPos = playerRig.position;
            screenFader?.SetVignetteTarget(0.35f);

            float elapsed = 0f;
            while (elapsed < anchorLeapDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / anchorLeapDuration);
                float eased = t * t * (3f - 2f * t);
                playerRig.position = Vector3.Lerp(startPos, targetPos, eased);
                yield return null;
            }

            playerRig.position = targetPos;
            screenFader?.SetVignetteTarget(0f);
            leapRoutine = null;
            onArrived?.Invoke();
        }

        /// <summary>程序化攀爬推拉（同时供 PlayMode 自动化冒烟测试验证位移）。</summary>
        public void SimulateHandrailPull(Vector3 worldPullDelta)
        {
            if (!isExteriorActive || playerRig == null) return;
            playerRig.position += worldPullDelta * climbPullMultiplier;
            velocity = Vector3.ClampMagnitude(worldPullDelta * 2f, 0.9f);
            audioAtmosphere?.PlayBoneConductionTap(null, 0.35f, 0.10f);
        }

        /// <summary>施加冷气喷射推力（严格限速 <= 1.2 m/s、锁死水平翻滚）。</summary>
        public void ApplyJetpackThrust(Vector3 localInputDir, float dt)
        {
            if (!isExteriorActive || !jetpackEnabled || playerRig == null) return;

            Transform basis = mainCamera != null ? mainCamera : playerRig;
            Vector3 fwd = basis.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 worldDir = right * localInputDir.x + Vector3.up * localInputDir.y + fwd * localInputDir.z;
            if (worldDir.sqrMagnitude > 1e-4f)
            {
                velocity += worldDir.normalized * (jetpackAcceleration * dt);
                velocity = Vector3.ClampMagnitude(velocity, maxJetpackSpeed);
                audioAtmosphere?.PlayJetpackPulse();
                if (jetpackThrusterVfx != null && !jetpackThrusterVfx.isPlaying) jetpackThrusterVfx.Play(true);
            }

            playerRig.position += velocity * dt;
            LockPlayerHorizon();
        }

        private void Update()
        {
            if (!isExteriorActive || playerRig == null) return;

            // 桌面调试快捷键 J 切换冷气背包
            if (Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame)
            {
                ToggleJetpack();
            }

            if (leapRoutine != null || (roboticArmRide != null && roboticArmRide.IsRiding)) return;

            // 1. 双手抓扶手攀爬
            if (activeGrabHand != null)
            {
                Vector3 currentLocal = playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                Vector3 localDelta = currentLocal - lastHandLocalPos;
                lastHandLocalPos = currentLocal;

                Vector3 worldMove = -playerRig.TransformVector(localDelta) * climbPullMultiplier;
                playerRig.position += worldMove;
                if (Time.deltaTime > 1e-5f)
                {
                    lastPullVelocity = Vector3.Lerp(lastPullVelocity, worldMove / Time.deltaTime, 0.45f);
                }
                LockPlayerHorizon();
                return;
            }

            // 2. MMU 冷气喷射背包输入（XR 摇杆 + 键鼠 WASD/QE 兜底）
            if (jetpackEnabled)
            {
                Vector3 input = ReadJetpackInput();
                if (input.sqrMagnitude > 0.01f)
                {
                    ApplyJetpackThrust(input, Time.deltaTime);
                }
                else
                {
                    velocity = Vector3.MoveTowards(velocity, Vector3.zero, jetpackDamping * Time.deltaTime);
                    playerRig.position += velocity * Time.deltaTime;
                    if (jetpackThrusterVfx != null && jetpackThrusterVfx.isPlaying)
                    {
                        jetpackThrusterVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }

                float speedRatio = Mathf.Clamp01(velocity.magnitude / Mathf.Max(0.1f, maxJetpackSpeed));
                screenFader?.SetVignetteTarget(speedRatio > 0.12f ? Mathf.Lerp(0.15f, 0.48f, speedRatio) : 0f);
                LockPlayerHorizon();
                return;
            }

            // 3. 松手低速惯性滑行（Drag = 2.0 防乱飘）
            if (velocity.sqrMagnitude > 1e-5f)
            {
                playerRig.position += velocity * Time.deltaTime;
                velocity = Vector3.Lerp(velocity, Vector3.zero, Mathf.Clamp01(climbInertiaDrag * Time.deltaTime));
                LockPlayerHorizon();
            }
        }

        private Vector3 ReadJetpackInput()
        {
            Vector3 v = Vector3.zero;

            // XR 手柄输入：左手摇杆前后左右，右手摇杆上下
            var leftDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftDev.isValid && leftDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 leftStick))
            {
                if (leftStick.magnitude > 0.15f)
                {
                    v.x += leftStick.x;
                    v.z += leftStick.y;
                }
            }
            var rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightDev.isValid && rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 rightStick))
            {
                if (Mathf.Abs(rightStick.y) > 0.2f)
                {
                    v.y += rightStick.y;
                }
            }

            // 键鼠调试兜底
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) v.z += 1f;
                if (kb.sKey.isPressed) v.z -= 1f;
                if (kb.dKey.isPressed) v.x += 1f;
                if (kb.aKey.isPressed) v.x -= 1f;
                if (kb.eKey.isPressed) v.y += 1f;
                if (kb.qKey.isPressed) v.y -= 1f;
            }
            return Vector3.ClampMagnitude(v, 1f);
        }

        private void LockPlayerHorizon()
        {
            if (playerRig == null) return;
            Vector3 euler = playerRig.eulerAngles;
            if (Mathf.Abs(Mathf.DeltaAngle(0f, euler.x)) > 0.01f || Mathf.Abs(Mathf.DeltaAngle(0f, euler.z)) > 0.01f)
            {
                playerRig.rotation = Quaternion.Euler(0f, euler.y, 0f);
            }
        }
    }
}
