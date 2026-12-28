using UnityEngine;
using static SpaceStationVR.Dawn.FlightHardware;

namespace SpaceStationVR.Dawn
{
    // Two telescoping links use opposing rigid halves. Keep the same wrist collider, rail,
    // handhold and end-effector hierarchy used by the EVA ride and checkpoint logic.
    [DefaultExecutionOrder(1070)]
    public sealed class OrbitTruss : MonoBehaviour
    {
        Transform shoulder, elbow, wrist, foot, end, cameraPod, baseHub, middleHub, lastHub, rideAnchor;
        Transform upper, lower, upperSlide, lowerSlide;
        Vector3 footHome, elbowHome, wristHome, endHome, podHome, lastOffset;
        bool posed, transporting;
        Quaternion endRest, footRotation, anchorRotation;
        Vector3 anchorHome;
        public Vector3 Base => shoulder.position;
        public Vector3 ElbowHome => elbowHome;
        public Vector3 WristHome => wristHome;
        public Transform Wrist => wrist;
        public Transform End => end;
        public bool InCargoMode => transporting;
        public bool AtHome => !transporting && (wrist.position-wristHome).sqrMagnitude<.000001f;
        public bool Connected { get; private set; }
        public float Stroke { get; private set; }

        public void Install(Transform restraint)
        {
            foot=restraint;
            if(!foot || !foot.parent || !foot.parent.parent || !Prepare("Truss")) { enabled=false; return; }
            end=foot.parent;
            var arm=end.parent;
            shoulder=arm.Find("Arm_ShoulderJoint");
            elbow=arm.Find("Arm_ElbowJoint");
            wrist=arm.Find("Arm_WristJoint");
            cameraPod=arm.Find("Arm_CameraPod");
            if(!shoulder || !elbow || !wrist)
            {
                Debug.LogWarning("[Orbit] Original arm retained. Joint mount missing.");
                enabled=false;
                return;
            }
            var ride=FindObjectOfType<SpaceStationVR.EVA.EVARoboticArmRide>();
            if(ride && ride.ArmRideAnchor && ride.ArmRideAnchor.IsChildOf(end)) rideAnchor=ride.ArmRideAnchor;
            footHome=foot.position;
            footRotation=foot.rotation;
            endRest=end.rotation;
            if(rideAnchor) {anchorHome=rideAnchor.position; anchorRotation=rideAnchor.rotation;}
            // Keep the manipulator base out of the hand-over-hand lane. The
            // bearing follows the small cylinder, the elbow still drives the same wrist.
            var tilt=Quaternion.AngleAxis(-32f,Vector3.forward);
            var footNormal=tilt*Vector3.up;
            shoulder.position=new Vector3(0,.08f,3.89f)+footNormal*2.30f;
            elbowHome=new Vector3(1.35f,4.50f,.12f);
            wristHome=wrist.position;
            endHome=end.position;
            if(cameraPod) podHome=cameraPod.position;
            var frame=Group("Manipulator",transform,Vector3.zero,Quaternion.identity);
            foreach(var id in new[]{"BaseFixture","ShoulderJoint","ElbowJoint","ElbowMotorCap","WristJoint",
                                       "ForeBoom","UpperBoom","ForeBoom_Band","UpperBoom_Band"})
            {
                var legacy=arm.Find("Arm_"+id);
                if(legacy && legacy.TryGetComponent<Renderer>(out var r)) r.enabled=false;
            }

            var pedestal=Part("RmsFoot",frame,Vector3.zero,false);
            pedestal.SetPositionAndRotation(shoulder.position-footNormal*.30f,Quaternion.LookRotation(footNormal,Vector3.forward));
            baseHub=Part("RmsGimbal",frame,Vector3.zero,false);
            middleHub=Part("RmsGimbal",frame,Vector3.zero,false);
            lastHub=Part("RmsGimbal",frame,Vector3.zero,false);
            lastHub.localScale=Vector3.one*.78f;
            upper=Part("RmsSleeve",frame,Vector3.zero,false);
            lower=Part("RmsSleeve",frame,Vector3.zero,false);
            upperSlide=Part("RmsPiston",frame,Vector3.zero,false);
            lowerSlide=Part("RmsPiston",frame,Vector3.zero,false);
            Fit(Vector3.zero);
            Dorsal(frame);
            // The old aft handle was beyond the rated 14 m line even at full
            // extension. Mount it before the cupola seam, with room for a glove.
            bool handholds=Prepare("Handholds");
            foreach(var rail in arm.root.GetComponentsInChildren<SpaceStationVR.EVA.EVAHandrail>(true))
            {
                if(rail.Role!=SpaceStationVR.EVA.EVAHandrailRole.ExteriorHandrail ||
                    !rail.name.StartsWith("EVA_Handrail_",System.StringComparison.Ordinal) ||
                    !int.TryParse(rail.name.Substring("EVA_Handrail_".Length),out int number) ||
                    number<1 || number>12) continue;
                if(number==8)
                {
                    // 08 used to sit on a 12.1 degree cone. Remove that slope
                    // before seating both feet on the cylindrical armour panel.
                    var radial=Quaternion.AngleAxis(9.6f,Vector3.forward);
                    var seat=new Vector3(0,.28f,-4.716f)+radial*Vector3.up*2.858f;
                    rail.transform.SetPositionAndRotation(seat,
                        radial*Quaternion.AngleAxis(12.1f,Vector3.right)*rail.transform.rotation);
                }
                if(number==4) rail.transform.position+=Vector3.forward*.084f;
                // R3 occupies z=-3.28..-3.02. Move the complete grip, trigger
                // and contact band into the open span between R2 and R3.
                if(number==7) rail.transform.position+=Vector3.forward*.600f;
                if(!handholds) continue;
                OrbitTraverse.Contact(rail,out var point,out var along,out var normal);
                var skin=Part("Hold"+number.ToString("D2"),frame,Vector3.zero,false);
                if(!skin) continue;
                // The two circumferential pairs stand on chords of the small
                // module. Seat the gasket below the skin, leaving room for fingers.
                if(number>=9)
                {
                    rail.transform.position+=normal*(number%2==0?.027f:.031f);
                    OrbitTraverse.Contact(rail,out point,out along,out normal);
                }
                // Canonicalize longitudinal rail axis so clamp numbers read upright consistently from airlock -> arm
                if(number<=8 && along.z<0f) along=-along;
                // The broad foot is on the inboard side of the FBX origin.
                // Preserve the existing XRI trigger and the solver's hidden band.
                var bounds=skin.GetComponent<MeshFilter>().sharedMesh.bounds;
                var forward=bounds.center.z>0 ? -normal : normal;
                skin.SetPositionAndRotation(point,Quaternion.LookRotation(forward,along));
                if(rail.TryGetComponent<MeshRenderer>(out var original)) original.enabled=false;
                foreach(Transform child in rail.transform)
                    if(child.name.StartsWith("EVA_GripBand_",System.StringComparison.Ordinal) &&
                        child.TryGetComponent<Renderer>(out var band)) band.enabled=false;
                skin.SetParent(rail.transform,true);
            }
        }

        static void Dorsal(Transform root)
        {
            // All rails terminate before the transition cone. These are visual service
            // conduits off the central EVA handhold path, never physics obstacles.
            for(int s=-1;s<=1;s+=2)
            {
                var small=Quaternion.AngleAxis(s*24,Vector3.forward)*Vector3.up;
                var large=Quaternion.AngleAxis(s*25,Vector3.forward)*Vector3.up;
                void Add(string part,Vector3 n,float z,float h)
                {
                    var p=Part(part,root,Vector3.zero,false);
                    p.SetPositionAndRotation(new Vector3(0,h,z)+n*(h>.2f?2.879f:2.012f),Quaternion.LookRotation(n,Vector3.back));
                }
                for(int j=0;j<5;j++)
                    if(j!=1 && j!=2) Add("DorsalRun",small,3.1f+j,.08f);
                for(int j=0;j<6;j++) Add("DorsalRun",large,.6f-j,.28f);
                var side=Quaternion.AngleAxis(s*42,Vector3.forward)*Vector3.up;
                Add(s>0?"RelayPod3":"RelayPod4",side,s>0?-.17f:-4.18f,.28f);
                Add(s>0?"RelayPod2":"RelayPod1",Quaternion.AngleAxis(s*11,Vector3.forward)*Vector3.up,s>0?5.43f:6.98f,.08f);
                if(Lite) continue;
                var seam=Quaternion.AngleAxis(s*17,Vector3.forward)*Vector3.up;
                foreach(float z in new[]{.58f,-.97f,-2.72f,-4.78f}) Add("Cleat",seam,z,.28f);
            }
        }

        static float Span(Transform sleeve,Transform piston,Vector3 a,Vector3 b)
        {
            Vector3 axis=b-a;
            sleeve.SetPositionAndRotation(a,Quaternion.LookRotation(axis,Vector3.up));
            piston.SetPositionAndRotation(b,Quaternion.LookRotation(-axis,Vector3.up));
            return axis.magnitude;
        }

        void Fit(Vector3 offset)
        {
            posed=true;
            lastOffset=offset;
            Vector3 root=shoulder.position;
            Vector3 mid=elbowHome+Vector3.Scale(offset,new Vector3(.50f,.82f,.94f));
            Vector3 tip=wristHome+offset;
            // The restraint is a child of the end effector. Restore the commanded
            // world point after translating its parent so the ride moves exactly once.
            if((end.position-(endHome+offset)).sqrMagnitude>1e-12f)
            {
                Vector3 anchor=rideAnchor?rideAnchor.position:Vector3.zero;
                end.position=endHome+offset;
                foot.position=footHome+offset;
                if(rideAnchor) rideAnchor.position=anchor;
            }
            Articulate(root,mid,tip);
        }

        // The boot platform stays bolted to its stanchion during payload transfer.
        // The same end assembly and camera are available for the crew ride once parked.
        public void DriveCargo(Vector3 mid,Vector3 tip,Quaternion roll)
        {
            transporting=true;
            end.SetPositionAndRotation(tip+roll*(endHome-wristHome),roll*endRest);
            foot.SetPositionAndRotation(footHome,footRotation);
            if(rideAnchor) rideAnchor.SetPositionAndRotation(anchorHome,anchorRotation);
            if(cameraPod) cameraPod.position=tip+roll*(podHome-wristHome);
            Articulate(shoulder.position,mid,tip);
        }

        public void ParkCargo()
        {
            if(!transporting) return;
            DriveCargo(elbowHome,wristHome,Quaternion.identity);
            transporting=false;
            Fit(Vector3.zero);
        }

        void Articulate(Vector3 root,Vector3 mid,Vector3 tip)
        {
            elbow.position=mid;
            wrist.position=tip;
            if(cameraPod && !transporting) cameraPod.position=podHome+tip-wristHome;
            float first=Span(upper,upperSlide,root,mid);
            float second=Span(lower,lowerSlide,mid,tip);
            Stroke=Mathf.Max(first,second);
            Connected=Mathf.Min(first,second)>3.56f && Stroke<6.46f;
            baseHub.SetPositionAndRotation(root,Quaternion.LookRotation(Vector3.Cross(mid-root,Vector3.up),mid-root));
            middleHub.SetPositionAndRotation(mid,Quaternion.LookRotation(Vector3.Cross(tip-root,Vector3.up),tip-mid));
            lastHub.SetPositionAndRotation(tip,Quaternion.LookRotation(Vector3.Cross(tip-mid,Vector3.up),tip-mid));
        }

        void LateUpdate()
        {
            if(!posed || !foot || transporting) return;
            Vector3 offset=foot.position-footHome;
            if((offset-lastOffset).sqrMagnitude>1e-12f) Fit(offset);
        }
    }
}
