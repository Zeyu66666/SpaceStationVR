#if UNITY_ANDROID || UNITY_EDITOR
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace SpaceStationVR.Dawn
{
    // Compose after XRI's ordinary grab pose. This works for near and ray grabs
    // without moving the tracking node, changing reach, or fighting the rigidbody.
    public sealed class NeoItemRotation : XRBaseGrabTransformer
    {
        protected override RegistrationMode registrationMode=>RegistrationMode.None;
        Quaternion localOffset=Quaternion.identity;
        Quaternion pending=Quaternion.identity;

        public static void Rotate(XRGrabInteractable prop,Transform head,Vector2 degrees)
        {
            if(!prop.TryGetComponent<NeoItemRotation>(out var rotation))
            {
                // Allow XRI to install its default transformer first.
                if(prop.singleGrabTransformersCount==0) return;
                rotation=prop.gameObject.AddComponent<NeoItemRotation>();
                prop.AddSingleGrabTransformer(rotation);
            }
            // Match yaw turn direction with the stick while keeping vertical pitch unchanged.
            rotation.pending=Quaternion.AngleAxis(degrees.x,head.up)*
                             Quaternion.AngleAxis(degrees.y,head.right)*rotation.pending;
        }

        public override void OnGrab(XRGrabInteractable prop)
        {
            localOffset=pending=Quaternion.identity;
        }

        public override void Process(XRGrabInteractable prop,XRInteractionUpdateOrder.UpdatePhase phase,
                                     ref Pose targetPose,ref Vector3 localScale)
        {
            var basis=targetPose.rotation;
            // Dynamic and BeforeRender may both process the same stick sample.
            localOffset=(Quaternion.Inverse(basis)*pending*basis*localOffset).normalized;
            pending=Quaternion.identity;
            targetPose.rotation=basis*localOffset;
            // XRI positioned the original grip with the unmodified rotation.
            // Pivot the extra turn about that same hit, not the object's centre.
            if(prop.useDynamicAttach && prop.interactorsSelecting.Count==1 &&
               !(prop.interactorsSelecting[0] is XRSocketInteractor))
            {
                var grip=prop.GetAttachTransform(prop.interactorsSelecting[0]);
                var lever=Quaternion.Inverse(prop.transform.rotation)*(grip.position-prop.transform.position);
                targetPose.position+=basis*lever-targetPose.rotation*lever;
            }
        }
    }
}
#endif
