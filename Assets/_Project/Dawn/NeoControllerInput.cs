#if UNITY_ANDROID || UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using Usage = UnityEngine.XR.CommonUsages;

namespace SpaceStationVR.Dawn
{
    // The scene rig references XRI actions but does not own an InputActionManager.
    // Read after the tracked devices and before XRI computes its ray hits and grab poses.
    [DefaultExecutionOrder(-200)]
    public sealed class NeoControllerInput : MonoBehaviour
    {
        InputActionAsset actions;
        ActionBasedController left,right;
        XROrigin origin;
        SpaceStationVR.EVA.EVASpaceLocomotion evaLocomotion;
        float nextReport;
        XRBaseInteractor[] leftInputs,rightInputs;
        float pitch;
        Vector3 pitchShift;
        bool stickWasPressed;
        bool resetOnRelease;
        public float ElevationInput {get;private set;}
        public enum Mode { View, LeftItem, RightItem, Elevation, Neutral }
        Mode lastMode;
        bool moving;

        void Awake()
        {
            origin=GetComponent<XROrigin>();
            foreach(var provider in GetComponentsInChildren<LocomotionProvider>(true))
                if(provider is SnapTurnProviderBase || provider is ContinuousTurnProviderBase ||
                   provider is TeleportationProvider) provider.enabled=false;
            // Starter Assets disables teleport and its own turn actions in move mode.
            // The station motors already read the sticks directly.
            foreach(var manager in GetComponentsInChildren<ActionBasedControllerManager>(true))
            {
                manager.smoothMotionEnabled=true;
                manager.smoothTurnEnabled=true;
            }
            foreach(var c in GetComponentsInChildren<ActionBasedController>(true))
            {
                if(c.name=="Left Controller") left=c;
                if(c.name=="Right Controller") right=c;
            }
            if(!left || !right) { Debug.LogError("[OrbitXR] missing hand rig"); return; }
            leftInputs=left.GetComponentsInChildren<XRBaseInteractor>(true);
            rightInputs=right.GetComponentsInChildren<XRBaseInteractor>(true);
            // The default ray anchor rotates on X and changes distance on Y,
            // including when XRI locomotion actions have been switched off.
            foreach(var ray in GetComponentsInChildren<XRRayInteractor>(true))
            {
                ray.allowAnchorControl=false;
                if(ray.name=="Ray Interactor") ray.useForceGrab=false;
            }
            actions=left.positionAction.action.actionMap.asset;
            Bind(left,"LeftHand");
            Bind(right,"RightHand");
        }

        static void Bind(ActionBasedController controller,string hand)
        {
            // PXR exposes gripPressed and triggerPressed by name. The shared
            // starter bindings use usages, which are not present on every layout.
            string path="<XRController>{"+hand+"}/";
            void Set(InputAction action,string control)
            {
                for(int i=0;i<action.bindings.Count;i++)
                    if(action.bindings[i].path.StartsWith(path+"{",System.StringComparison.Ordinal))
                        action.ApplyBindingOverride(i,path+control);
            }
            void AddAxisPress(InputAction action,string control)
            {
                string axisPath=path+control;
                for(int i=0;i<action.bindings.Count;i++)
                    if(action.bindings[i].path==axisPath) return;
                bool wasEnabled=action.enabled;
                if(wasEnabled) action.Disable();
                action.AddBinding(axisPath,interactions:"Press(pressPoint=0.5)");
                if(wasEnabled) action.Enable();
            }
            Set(controller.selectAction.action,"gripPressed");
            Set(controller.selectActionValue.action,"grip");
            Set(controller.activateAction.action,"triggerPressed");
            AddAxisPress(controller.activateAction.action,"trigger");
            Set(controller.activateActionValue.action,"trigger");
            Set(controller.uiPressAction.action,"triggerPressed");
            AddAxisPress(controller.uiPressAction.action,"trigger");
            Set(controller.uiPressActionValue.action,"trigger");
        }

        void OnEnable()
        {
            if(!actions) return;
            actions.FindActionMap("XRI Head",true).Enable();
            EnableHand(left);
            EnableHand(right);
            StartCoroutine(PrepareTrackedParts());
            StartCoroutine(CheckTracking());
        }

        // PhaseBinder constructs the station sockets and the visible probe after scene load.
        // Leave desktop interaction and non-repair interactables on their authored settings.
        IEnumerator PrepareTrackedParts()
        {
            while(!PhaseBinder.Instance || !PhaseBinder.Instance.Ready) yield return null;
            var ops=PhaseBinder.Instance.Ops;
            foreach(var station in ops.Stations)
            {
                if(!station.zeroG || !station.prop.TryGetComponent<XRGrabInteractable>(out var part)) continue;
                // XRI uses the exact ray hit or direct hand position for a tracked grip.
                // It still uses the authored static pose when the selector is a socket.
                part.useDynamicAttach=true;
                part.matchAttachPosition=true;
                part.matchAttachRotation=true;
                part.snapToColliderVolume=true;
            }
            ops.EnableTrackedPlantDock();
        }

        static float Axis(float value)
        {
            return Mathf.Sign(value)*Mathf.InverseLerp(.19f,1f,Mathf.Abs(value));
        }

        public static float TurnDegrees(Vector2 stick,float dt)=>Axis(stick.x)*60f*Mathf.Clamp(dt,0,.05f);

        public static Mode Route(Mode previous,bool leftHeld,bool rightHeld,bool lt,bool rt,bool click,bool active)
        {
            if(leftHeld && lt && rightHeld && rt)
                return previous==Mode.LeftItem?Mode.LeftItem:Mode.RightItem;
            if(leftHeld && lt) return Mode.LeftItem;
            if(rightHeld && rt) return Mode.RightItem;
            if(click) return Mode.Elevation;
            // Releasing a modifier mid-spin must not fling the view.
            if(previous!=Mode.View && active) return Mode.Neutral;
            return Mode.View;
        }

        static bool Trigger(XRNode hand)
        {
            var device=InputDevices.GetDeviceAtXRNode(hand);
            return (device.TryGetFeatureValue(Usage.triggerButton,out var down) && down) ||
                   (device.TryGetFeatureValue(Usage.trigger,out var pull) && pull>.5f);
        }

        static XRGrabInteractable Held(XRBaseInteractor[] inputs)
        {
            foreach(var input in inputs)
            {
                if(!input || !input.isActiveAndEnabled || !input.hasSelection) continue;
                foreach(var item in input.interactablesSelected)
                    if(item is XRGrabInteractable prop && prop && prop.trackRotation &&
                       prop.interactorsSelecting.Count==1) return prop;
            }
            return null;
        }

        // Pitch the common tracking space, never the camera or the character capsule.
        // Compensate about the current eye position, including nonzero room-scale offsets.
        public static Vector3 ApplyPitch(Transform head,float degrees,Vector3 oldShift)
        {
            var space=head.parent;
            var axis=Vector3.ProjectOnPlane(head.localRotation*Vector3.right,Vector3.up);
            if(axis.sqrMagnitude<.001f) axis=Vector3.right;
            var tilt=Quaternion.AngleAxis(-degrees,axis.normalized);
            var shift=head.localPosition-tilt*head.localPosition;
            space.localPosition+=shift-oldShift;
            space.localRotation=tilt;
            return shift;
        }

        public void ResetPitch()
        {
            pitch=0;
            if(origin && origin.Camera) pitchShift=ApplyPitch(origin.Camera.transform,0,pitchShift);
            resetOnRelease=stickWasPressed=false;
            ElevationInput=0;
        }

        void Update()
        {
            ElevationInput=0;
            if(!origin || !origin.Camera || !actions || !OrbitMenu.Current || OrbitMenu.Blocked ||
               OrbitTraverse.HasControl || !Application.isFocused)
            {
                resetOnRelease=stickWasPressed=false;
                return;
            }
            var device=InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if(!device.TryGetFeatureValue(Usage.primary2DAxis,out var stick)) return;
            bool click=device.TryGetFeatureValue(Usage.primary2DAxisClick,out var pressed) && pressed;
            Drive(stick,click,Trigger(XRNode.LeftHand),Trigger(XRNode.RightHand),Time.deltaTime);
        }

        void Drive(Vector2 stick,bool click,bool lt,bool rt,float deltaTime)
        {
            var axes=new Vector2(Axis(stick.x),Axis(stick.y));
            bool active=axes.sqrMagnitude>0;
            var l=Held(leftInputs);
            var r=Held(rightInputs);
            var mode=Route(lastMode,l,r,lt,rt,click,active);
            float dt=Mathf.Clamp(deltaTime,0,.05f);
            var head=origin.Camera.transform;
            if(click && !stickWasPressed) resetOnRelease=true;
            if(active || mode==Mode.LeftItem || mode==Mode.RightItem) resetOnRelease=false;
            if(!click && stickWasPressed && resetOnRelease) ResetPitch();
            stickWasPressed=click;
            if(!evaLocomotion) evaLocomotion=FindObjectOfType<SpaceStationVR.EVA.EVASpaceLocomotion>();
            bool jetpackElevation=evaLocomotion && evaLocomotion.IsExteriorActive && evaLocomotion.IsJetpackEnabled;
            if(mode==Mode.View)
            {
                if(axes.x!=0) origin.RotateAroundCameraUsingOriginUp(TurnDegrees(stick,dt));
                if(!jetpackElevation) pitch=Mathf.Clamp(pitch+axes.y*38f*dt,-55f,55f);
            }
            if(pitch!=0 || pitchShift!=Vector3.zero || head.parent.localRotation!=Quaternion.identity)
                pitchShift=ApplyPitch(head,pitch,pitchShift);
            ElevationInput=mode==Mode.Elevation || (mode==Mode.View && jetpackElevation)?axes.y:0;
            if(active && (mode==Mode.LeftItem || mode==Mode.RightItem))
            {
                var prop=mode==Mode.LeftItem?l:r;
                NeoItemRotation.Rotate(prop,head,axes*105f*dt);
            }
            if(lastMode!=mode || moving!=active)
                Debug.Log($"[OrbitXR] mode={mode} stick={stick:F2} pitch={pitch:F1} rigYaw={transform.eulerAngles.y:F1} left={l?.name} right={r?.name}");
            lastMode=mode;
            moving=active;
        }

        void LateUpdate()
        {
            if(!origin || !origin.Camera || Time.unscaledTime<nextReport) return;
            nextReport=Time.unscaledTime+3;
            var hmd=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if(!hmd.TryGetFeatureValue(Usage.centerEyeRotation,out var raw) &&
               !hmd.TryGetFeatureValue(Usage.deviceRotation,out raw)) return;
            var cam=origin.Camera.transform;
            float PositionError(XRNode node,Transform tracked,InputFeatureUsage<Vector3> feature)
            {
                if(!tracked || !tracked.gameObject.activeInHierarchy ||
                   !InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(feature,out var pos)) return -1;
                return 1000*Vector3.Distance(cam.parent.TransformPoint(pos),tracked.position);
            }
            float headMm=PositionError(XRNode.Head,cam,Usage.centerEyePosition);
            float leftMm=PositionError(XRNode.LeftHand,left?left.transform:null,Usage.devicePosition);
            float rightMm=PositionError(XRNode.RightHand,right?right.transform:null,Usage.devicePosition);
            Debug.Log($"[OrbitXR] headYaw={raw.eulerAngles.y:F1} cameraLocalYaw={cam.localEulerAngles.y:F1} poseError={Quaternion.Angle(raw,cam.localRotation):F2} rigYaw={transform.eulerAngles.y:F1} page={OrbitMenu.Current?.ActivePage} trackingErrorMm(H/L/R)={headMm:F1}/{leftMm:F1}/{rightMm:F1}");
        }

        static void EnableHand(ActionBasedController c)
        {
            c.positionAction.action.actionMap.Enable();
            c.selectAction.action.actionMap.Enable();
        }

        IEnumerator CheckTracking()
        {
            for(int i=0;i<3;i++)
            {
                yield return new WaitForSecondsRealtime(i==0?2:6);
                Report(left);
                Report(right);
            }
        }

        static void Report(ActionBasedController c)
        {
            string State(InputAction a)=>a.enabled?a.controls.Count.ToString():"off";
            Debug.Log($"[OrbitXR] {c.name} position={State(c.positionAction.action)} rotation={State(c.rotationAction.action)} grip={State(c.selectAction.action)} trigger={State(c.activateAction.action)} ui={State(c.uiPressAction.action)} tracked={c.isTrackedAction.action.IsPressed()} pose={c.transform.localPosition:F2}");
        }

        void OnDisable()
        {
            ResetPitch();
            StopAllCoroutines();
            if(!actions) return;
            foreach(var map in actions.actionMaps)
                if(map.name=="XRI Head" || map.name=="XRI LeftHand" || map.name=="XRI RightHand" ||
                    map.name=="XRI LeftHand Interaction" || map.name=="XRI RightHand Interaction") map.Disable();
        }
    }
}
#endif
