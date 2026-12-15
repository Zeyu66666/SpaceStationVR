using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using SpaceStationVR.Dawn;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 舱外防晕动太空移动系统（仅在 IsOutside 时启用，舱内自动停用以保留成员 B 瞬移与交互）：
    /// 1. 默认模式：双手抓 12 根金色扶手攀爬（Grip 拉动反推 + 松手低速惯性 Drag=2.0 + 骨传导闷响震动）；
    /// 2. 射线选择临近扶手，按到达、抓紧、拉近和松手的顺序移动；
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
        private IXRInteractor supportHand;
        private EVASafetyTether tether;
        private EVAAirlockSequence airlock;
        private bool Reeling=>tether && tether.IsReeling;
        private bool ReturnControls => airlock && (airlock.ChoosingReturn || airlock.ReturningToPort);
        private Vector3 lastHandLocalPos;
        private Vector3 lastPullVelocity;
        bool xrPushDown, resumeGrip;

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
            xrPushDown=false;
            airlock=GetComponent<EVAAirlockSequence>();
            tether=GetComponent<EVASafetyTether>();
            if (!tether) tether=FindObjectOfType<EVASafetyTether>();
            isExteriorActive = active;
            velocity = lastPullVelocity = Vector3.zero;
            activeGrabHand = supportHand = null;
            resumeGrip = false;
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
            if(enabled && (ReturnControls || Reeling || IsClimbing || OrbitMenu.Blocked || OrbitTraverse.HasControl || (roboticArmRide && roboticArmRide.IsRiding))) return;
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
            if (OrbitMenu.Blocked || ReturnControls || Reeling || OrbitTraverse.HasControl) return;
            if (rail.Role == EVAHandrailRole.AirlockLadder && !isExteriorActive)
            {
                AirlockLadderExitRequested?.Invoke();
                return;
            }

            if (!isExteriorActive) return;

            // A ray is a remote selection, never a controller with which to drag
            // the world. Only direct hand contact enters the tracked pull solver.
            if (args.interactorObject is XRRayInteractor || rail.Role!=EVAHandrailRole.ExteriorHandrail) return;
            if (jetpackEnabled) SetJetpackEnabled(false);
            if (roboticArmRide && roboticArmRide.IsRiding) return;
            if (leapRoutine != null)
            {
                StopCoroutine(leapRoutine);
                leapRoutine = null;
            }

            if(SpaceStationVR.Dawn.OrbitTraverse.Current) SpaceStationVR.Dawn.OrbitTraverse.Current.Cancel();
            if(activeGrabHand!=args.interactorObject) supportHand=activeGrabHand;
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
            if(supportHand == args.interactorObject) supportHand=null;
            if(activeGrabHand != args.interactorObject) return;
            activeGrabHand=supportHand;
            supportHand=null;
            if(activeGrabHand!=null && playerRig)
            {
                lastHandLocalPos=playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                velocity=lastPullVelocity=Vector3.zero;
            }
            else velocity=OrbitMenu.Blocked || ReturnControls || Reeling || args.isCanceled ? Vector3.zero : Vector3.ClampMagnitude(lastPullVelocity,.9f);
        }

        private void OnHandrailAnchorActivated(EVAHandrail rail, ActivateEventArgs args)
        {
            if (OrbitMenu.Blocked || ReturnControls || Reeling || OrbitTraverse.HasControl) return;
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
                if (OrbitTraverse.Current)
                {
                    OrbitTraverse.Current.Notify("请先在脚限位器面板对中锁止");
                    return;
                }
                Vector3 targetPos = rail.AnchorTransform.position;
                LeapToPosition(targetPos, () =>
                {
                    // 旧扶手只负责跃迁；阶段四停靠锁止才是唯一计分入口。
                    audioAtmosphere?.PlayBoneConductionTap(args.interactorObject, 0.45f, 0.15f);
                });
                return;
            }

            if(OrbitTraverse.Current)
            {
                if(!IsClimbing) OrbitTraverse.Current.Pull(rail);
                return;
            }
            // 旧测试场景缺少主站移动组件时沿用锚点过渡。
            Vector3 grabPos = rail.AnchorTransform.position - Vector3.up * 0.95f;
            LeapToPosition(grabPos, () => audioAtmosphere?.PlayBoneConductionTap(args.interactorObject, 0.35f, 0.10f));
        }

        public void ReleaseWith(Vector3 impulse)
        {
            if(!isExteriorActive || Reeling || IsClimbing) return;
            velocity=Vector3.ClampMagnitude(impulse,.82f);
        }

        // A swept eye clearance for the two axial barrels and the flared joint.
        // Evaluate over short steps so an oblique crossing also slides along a seam.
        public static float HullEnvelope(float z)
        {
            float barrel=Mathf.Lerp(3.01f,2.067f,Mathf.InverseLerp(1.46f,2.36f,z));
            if(z>7.62f) barrel=Mathf.Lerp(barrel,2.532f,Mathf.InverseLerp(7.62f,7.98f,z));
            if(z< -5.48f) barrel=Mathf.Lerp(barrel,2.72f,Mathf.InverseLerp(-5.48f,-6.85f,z));
            return barrel;
        }

        public void MoveClear(Vector3 movement)
        {
            if (!isExteriorActive || !playerRig || movement.sqrMagnitude<1e-11f) return;
            if (!mainCamera || !OrbitTraverse.Current) { playerRig.position+=movement; return; }
            Vector3 p=mainCamera.position;
            int parts=Mathf.Clamp(Mathf.CeilToInt(movement.magnitude/.055f),1,24);
            for(int i=0;i<parts;i++)
            {
                Vector3 test=p+movement/parts;
                Vector3 radius=new Vector3(test.x,test.y,0);
                float size=radius.magnitude;
                float limit=HullEnvelope(test.z)+.254f;
                if(size<limit && test.z>=-8.15f && test.z<10.3f)
                {
                    Vector3 outwards=size>.005f?radius/size:Vector3.up;
                    test+=outwards*Mathf.Min(limit-size,movement.magnitude/parts*1.42f);
                    float inward=Vector3.Dot(velocity,outwards);
                    if(inward<0) velocity-=outwards*inward;
                }
                p=test;
            }
            playerRig.position+=p-mainCamera.position;
        }

        public void LimitOutwardVelocity(Vector3 normal)
        {
            velocity-=normal*Mathf.Max(0,Vector3.Dot(velocity,normal));
            lastPullVelocity-=normal*Mathf.Max(0,Vector3.Dot(lastPullVelocity,normal));
        }

        public void ReleaseForReel()
        {
            supportHand=activeGrabHand=null;
            SettleAtRail();
        }

        public void SettleAtRail()
        {
            velocity=lastPullVelocity=Vector3.zero;
            if(leapRoutine!=null){StopCoroutine(leapRoutine);leapRoutine=null;}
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

            MoveClear(velocity * dt);
            LockPlayerHorizon();
        }

        private void Update()
        {
            if (!isExteriorActive || playerRig == null) return;
            // Track edges even while an overlay owns input. A button held across a
            // menu or a controller moved during pause must not launch the astronaut.
            var left=InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            bool gripPush=left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton,out var primary) && primary;
            bool newPush=gripPush && !xrPushDown;
            xrPushDown=gripPush;
            if (OrbitMenu.Blocked || ReturnControls || OrbitTraverse.HasControl || Reeling)
            {
                resumeGrip=IsClimbing;
                return;
            }
            if(resumeGrip && IsClimbing)
            {
                lastHandLocalPos=playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                lastPullVelocity=Vector3.zero;
            }
            resumeGrip=false;
            if(roboticArmRide && roboticArmRide.IsRiding) return;
            bool brake=left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton,out var second) && second;
            if (brake || (Keyboard.current!=null && Keyboard.current.cKey.isPressed))
            {
                if(IsClimbing) lastHandLocalPos=playerRig.InverseTransformPoint(activeGrabHand.transform.position);
                SettleAtRail();
                screenFader?.SetVignetteTarget(0);
                return;
            }
            if(newPush && !IsClimbing && OrbitTraverse.Current && OrbitTraverse.Current.PushOff()) return;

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

                // A physical hand on a stationary rail should stay planted.
                Vector3 worldMove = -playerRig.TransformVector(localDelta) * (OrbitTraverse.Current?1f:climbPullMultiplier);
                if(Time.deltaTime<=0 || localDelta.sqrMagnitude>.18f*.18f) { lastPullVelocity=Vector3.zero;return; }
                worldMove=Vector3.ClampMagnitude(worldMove,1.04f*Time.deltaTime);
                Vector3 prior=playerRig.position;
                MoveClear(worldMove);
                if (Time.deltaTime > 1e-5f)
                {
                    lastPullVelocity = Vector3.Lerp(lastPullVelocity, (playerRig.position-prior) / Time.deltaTime, 1f-Mathf.Exp(-24f*Time.deltaTime));
                }
                LockPlayerHorizon();
                return;
            }

            // 2. MMU 冷气喷射背包输入（XR 摇杆 + 键鼠 WASD/QE 兜底）
            if (jetpackEnabled)
            {
                Vector3 input = ReadTranslationInput();
                if (input.sqrMagnitude > 0.01f)
                {
                    ApplyJetpackThrust(input, Time.deltaTime);
                }
                else
                {
                    if(!OrbitMenu.InertialEVA) velocity = Vector3.MoveTowards(velocity, Vector3.zero, jetpackDamping * Time.deltaTime);
                    MoveClear(velocity * Time.deltaTime);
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

            // Accessibility assist for small corrections. Use the same collision,
            // tether and inertial velocity as a push-off. No sprint multiplier.
            Vector3 trim=ReadTranslationInput();
            if(trim.sqrMagnitude>.01f && mainCamera && Time.deltaTime>0)
            {
                var climb=OrbitTraverse.Current;
                if(climb && climb.Latched) climb.Release(false);
                Vector3 forward=Vector3.ProjectOnPlane(mainCamera.forward,Vector3.up);
                if(forward.sqrMagnitude<.001f) forward=Vector3.Cross(mainCamera.right,Vector3.up);
                forward.Normalize();
                Vector3 direction=forward*trim.z+Vector3.Cross(Vector3.up,forward)*trim.x+Vector3.up*trim.y;
                velocity=Vector3.MoveTowards(velocity,direction*.24f,.56f*Time.deltaTime);
                MoveClear(velocity*Time.deltaTime);
                return;
            }

            // 3. 松手低速惯性滑行（Drag = 2.0 防乱飘）
            if (velocity.sqrMagnitude > 1e-5f)
            {
                MoveClear(velocity * Time.deltaTime);
                // This is the comfort assist. Vacuum itself supplies no air drag.
                if(!OrbitMenu.InertialEVA) velocity *= Mathf.Exp(-climbInertiaDrag * Time.deltaTime);
                if(velocity.sqrMagnitude<1e-5f) velocity=Vector3.zero;
                LockPlayerHorizon();
            }
        }

        private Vector3 ReadTranslationInput()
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
