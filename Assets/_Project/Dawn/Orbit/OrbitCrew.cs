using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using UnityEngine;
using UnityEngine.Rendering;
using static SpaceStationVR.Dawn.FlightHardware;

namespace SpaceStationVR.Dawn
{
    // Body pose is derived from the eyes and the two tracked wrists. No IK operation
    // writes to a tracked controller, the camera, the XRI attach transform or a rigidbody.
    [DefaultExecutionOrder(976)]
    public sealed class OrbitCrew : MonoBehaviour
    {
        sealed class Outfit
        {
            public Transform root,jacket;
            public Transform[] upper=new Transform[2],fore=new Transform[2],thigh=new Transform[2],shin=new Transform[2],boot=new Transform[2];
            public Outfit(Transform parent,string prefix)
            {
                root=Group(prefix+" clothing",parent,parent.position,Quaternion.identity);
                jacket=Part(prefix+"Jacket",root,Vector3.zero,false);
                for(int i=0;i<2;i++)
                {
                    upper[i]=Part(prefix+"Shoulder",root,Vector3.zero,false);
                    fore[i]=Part(prefix+"Sleeve",root,Vector3.zero,false);
                    thigh[i]=Part(prefix+"Thigh",root,Vector3.zero,false);
                    shin[i]=Part(prefix+"Shin",root,Vector3.zero,false);
                    boot[i]=Part(prefix+"Boot",root,Vector3.zero,false);
                }
                foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
                    r.shadowCastingMode=ShadowCastingMode.Off;
            }
        }
        Outfit flight,pressure;
        Transform head,chest;
        EVASuitController suit;
        EVAAirlockSequence air;
        EVADesktopPreviewController desk;
        StationMicroGravityPlayer motor;
        DawnSequence wake;
        EVARoboticArmRide ride;
        readonly Transform[] wrists=new Transform[2];
        readonly RaycastHit[] buffer=new RaycastHit[16];
        Vector3 forward,down,oldPosition,trail,strokeForward;
        // Lock the body's tangent to the direction of travel during the stroke.
        // The camera can look back at the hand without rolling the hips over it.
        public void SetStroke(Vector3 along) => strokeForward=along.normalized;
        float yaw,tuck,lean;
        bool ready;
        public bool Ready=>ready;
        public bool Visible=>ready && (flight.root.gameObject.activeSelf || pressure.root.gameObject.activeSelf);
        public float GripWeight {get;private set;}
        public float ContactError {get;private set;}
        public int Lead {get;private set;}
        public Vector3 GripPoint {get;private set;}
        public bool Boarding {get;private set;}
        struct Grip
        {
            public Vector3 point, tangent, normal;
            public float weight, fist;
        }
        readonly Grip[] hands=new Grip[2];
        readonly float[] railLock=new float[2];
        public float Closure {get;private set;}
        public float ElbowReach {get;private set;}
        public Vector3 Palm {get;private set;}
        public float WristBend {get;private set;}
        public float WristError {get;private set;}
        public Transform Foot(int side)=>(suit.IsSuitWorn?pressure:flight).boot[side];
        public Transform Wrist(int side)=>wrists[side];
        public float RailLock(int sign)=>railLock[sign<0?0:1];

        public void Install(Transform camera,Transform left,Transform right,EVASuitController wearing,Transform chestMount)
        {
            if(!camera || !wearing || !left || !right || !Prepare("Crew")) {enabled=false;return;}
            head=camera; wrists[0]=left; wrists[1]=right;
            suit=wearing; chest=suit.ConsoleMount?suit.ConsoleMount:chestMount;
            wake=GetComponent<DawnSequence>();
            air=FindObjectOfType<EVAAirlockSequence>();
            desk=FindObjectOfType<EVADesktopPreviewController>();
            motor=FindObjectOfType<StationMicroGravityPlayer>();
            ride=FindObjectOfType<EVARoboticArmRide>();
            flight=new Outfit(transform,"Cabin");
            pressure=new Outfit(transform,"EVA");
            if(chest)
            {
                // Keep the meter on the pressure suit. Determine the loaded item's pivot
                // from its mesh, including the FBX axis conversion on the child.
                var display=chest.Find("EVA_ChestDCM_FP");
                if(display && display.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                {
                    var localBounds=filter.sharedMesh.bounds;
                    var offset=chest.InverseTransformPoint(display.TransformPoint(localBounds.center));
                    chest.SetParent(pressure.jacket,false);
                    chest.localScale=Vector3.one*.61f;
                    chest.localRotation=Quaternion.Euler(21f,0,0);
                    chest.localPosition=new Vector3(0,-.123f,.213f)-chest.localRotation*(offset*.61f);
                    foreach(var mr in chest.GetComponentsInChildren<MeshRenderer>(true)) mr.shadowCastingMode=ShadowCastingMode.Off;
                    suit.SetHarnessBound(true);
                }
            }
            yaw=head.eulerAngles.y;
            oldPosition=head.position;
            ready=true;
            ResetGrip();
        }

        // The rail is held at a fixed world-space contact. A change of the leading hand
        // starts an approach. Flexion follows contact, release precedes withdrawal.
        public void Grasp(int side,Vector3 point,Vector3 tangent,Vector3 outward,float approach,float squeeze)
        {
            if(!ready) return;
            Lead=side; GripPoint=point;
            TargetHand(side,point,tangent,outward,approach,squeeze);
        }
        public void TargetHand(int side,Vector3 point,Vector3 tangent,Vector3 outward,float approach,float squeeze)
        {
            hands[side<0?0:1]=new Grip {point=point,tangent=tangent.normalized,normal=outward.normalized,
                weight=Mathf.Clamp01(approach),fist=Mathf.Clamp01(squeeze)};
        }
        public void ResetGrip()
        {
            hands[0]=hands[1]=default; strokeForward=Vector3.zero;
            railLock[0]=railLock[1]=WristBend=0;
            GripWeight=Closure=0; Lead=0; ContactError=WristError=0; Boarding=false;
        }
        public void Board(bool enabled){Boarding=enabled; if(!enabled) ResetGrip();}

        // Lead with the eyes, then rotate shoulders and hips around the rail.
        // Looking back over a cylinder without turning the torso would put the
        // old tangent, and therefore the whole jacket, in front of the visor.
        Vector3 BodyTangent(Vector3 up,Vector3 fallback)
        {
            Vector3 along=Vector3.ProjectOnPlane(strokeForward.sqrMagnitude>.5f?strokeForward:fallback,up);
            Vector3 gaze=Vector3.ProjectOnPlane(head.forward,up);
            if(along.sqrMagnitude<.01f) along=gaze;
            if(along.sqrMagnitude<.01f) return Vector3.forward;
            along.Normalize();
            // When looking down at a grip, the sideways component is too small
            // to define a new heading. Retain the tangent in that case.
            if(strokeForward.sqrMagnitude<.5f || gaze.sqrMagnitude<.20f) return along;
            float turn=Vector3.SignedAngle(along,gaze,up);
            float yawFollow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(23,98,Mathf.Abs(turn)));
            float viewWeight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.77f,gaze.magnitude));
            // Slerp onto the shortest arc except close to 180 degrees, where the
            // sign is ill-conditioned. Blend the heading vectors there instead.
            if(Mathf.Abs(turn)>165 && viewWeight>.9f) return gaze.normalized;
            return Quaternion.AngleAxis(turn*yawFollow*viewWeight,up)*along;
        }

        // Calibrated from the two baked Orion pressure gloves against the
        // 32 mm tube. A diagonal through the fist clears thumb and little finger.
        const float PalmLength=.073f, PalmDepth=.042f;
        static Quaternion RailPose(Vector3 radial,Vector3 axis,int sign) =>
            Quaternion.LookRotation(radial,Vector3.Cross(radial,axis)) *
            Quaternion.AngleAxis(-sign*Mathf.Atan(.22f)*Mathf.Rad2Deg,Vector3.forward);

        public float PoseHand(int side,Transform wrist,float grip)
        {
            int index=side<0?0:1;
            railLock[index]=0;
            if(!ready || !head || !desk || !desk.IsDesktopPreviewActive || wake && wake.Opening) return grip;
            bool outside=air && air.IsOutside;
            Vector3 origin=head.position;
            Quaternion facing=Quaternion.Euler(0,head.eulerAngles.y,0);
            bool occupied=side>0 && desk.HeldProp || side<0 && desk.WristUp;
            // Relax the hands below the shoulders when looking down, so they no longer
            // rotate under the body as rigid extensions of the camera.
            if(!occupied)
            {
                float tilt=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,.95f,-head.forward.y));
                Vector3 resting=origin+facing*new Vector3(side*(suit.IsSuitWorn?.345f:.349f),-.454f,.154f);
                wrist.position=Vector3.Lerp(wrist.position,resting,tilt);
                wrist.rotation=Quaternion.Slerp(wrist.rotation,
                    facing*Quaternion.Euler(22f,-side*15f,180f-side*24f)*Quaternion.Euler(90f,0,0),tilt);
                wrist.position+=facing*new Vector3(.003f*Mathf.Sin(Time.time*1.4f+side),.003f*Mathf.Sin(Time.time*1.77f),0);
            }
            if(outside && !occupied && strokeForward.sqrMagnitude>.5f && lean>0)
            {
                // A free glove stays on its own side of the rotating body. The
                // previous head-space pose could put the other elbow over the visor.
                Vector3 up=new Vector3(origin.x,origin.y,0).normalized;
                Vector3 along=BodyTangent(up,strokeForward);
                Vector3 across=Vector3.Cross(up,along).normalized;
                if(across.sqrMagnitude>.5f)
                {
                    var hand=origin+across*(side*.382f)+along*.108f-up*.285f;
                    var aim=Quaternion.LookRotation(along-up*.25f,up)*Quaternion.Euler(0,0,180)*Quaternion.Euler(90,0,0);
                    wrist.SetPositionAndRotation(Vector3.Lerp(wrist.position,hand,lean),Quaternion.Slerp(wrist.rotation,aim,lean));
                }
            }
            Grip g=hands[index];
            if(!occupied && g.weight>0)
            {
                // On axial rails the hands alternate on opposite sides like a
                // rope climb. The thumb edge leads, the fingertips curl inward.
                // Ladders and cabin handles retain their overhand grip.
                Vector3 n=g.normal;
                Vector3 tangent=g.tangent;
                Vector3 across=Vector3.Cross(tangent,n).normalized;
                Vector3 inward=strokeForward.sqrMagnitude>.5f?-Vector3.Cross(n,strokeForward).normalized*side:facing*Vector3.left*side;
                var preferred=Boarding?Vector3.up:strokeForward.sqrMagnitude>.5f?
                    inward+strokeForward*.58f:inward+Vector3.up*.34f+facing*Vector3.forward*.25f;
                if(Vector3.Dot(across,preferred)<0) across=-across;
                if(across.sqrMagnitude<.02f) across=facing*Vector3.forward;
                Vector3 direction=(across-n*.25f).normalized;
                Vector3 dorsal=(n+across*.25f).normalized;
                bool climbing=!Boarding && strokeForward.sqrMagnitude>.5f;
                if(climbing)
                {
                    direction=-n;
                    dorsal=-across;
                }
                Vector3 contact=g.point+(climbing ? dorsal*PalmDepth : n*(Boarding?.057f:.050f));
                float extent=Vector3.Distance(g.point,origin);
                float blend=g.weight*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.73f,.91f,extent)));
                if(climbing)
                    railLock[index]=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.98f,blend));
                var target=climbing?RailPose(dorsal,Vector3.Cross(direction,dorsal),side)
                    :Quaternion.LookRotation(direction,dorsal)*Quaternion.Euler(0,0,180)*Quaternion.Euler(90,0,0);
                float fingerBase=climbing?PalmLength:.077f;
                Vector3 seat=contact-target*Vector3.up*fingerBase;
                Vector3 approach=climbing?n*.034f+dorsal*.064f:n*.048f;
                wrist.position=Vector3.Lerp(wrist.position,seat,blend)+approach*Mathf.Sin(blend*Mathf.PI);
                wrist.rotation=Quaternion.Slerp(wrist.rotation,target,blend);
                grip=climbing?Mathf.Lerp(.18f,Mathf.Lerp(.38f,.53f,g.fist),Mathf.Clamp01(blend*1.6f))
                    :Mathf.Lerp(.09f,.96f,g.fist*blend);
                if(Lead==side)
                {
                    GripWeight=blend;
                    Closure=g.fist*blend;
                    WristError=Vector3.Distance(seat,wrist.position);
                    Palm=wrist.position+wrist.up*fingerBase;
                    ContactError=Vector3.Distance(Palm,contact);
                }
            }
            else if(!outside && !occupied)
            {
                // Keep the fingertips on the near side of the station's swept collision
                // surfaces. A held part continues to use the actual controller position.
                Vector3 tip=wrist.position+wrist.up*.155f;
                Vector3 ray=tip-origin;
                float distance=ray.magnitude;
                if(distance>.02f)
                {
                    int n=Physics.SphereCastNonAlloc(origin,.059f,ray/distance,buffer,distance,1<<2,QueryTriggerInteraction.Ignore);
                    float limit=distance;
                    for(int i=0;i<n;i++)
                    {
                        var c=buffer[i].collider;
                        if(!c || c.transform.IsChildOf(transform)) continue;
                        limit=Mathf.Min(limit,buffer[i].distance);
                    }
                    if(limit<distance) wrist.position-=ray.normalized*(distance-limit);
                }
            }
            return grip;
        }

        static void Link(Transform segment,Vector3 start,Vector3 end,Vector3 front,float length)
        {
            Vector3 delta=end-start;
            float d=delta.magnitude;
            if(d<.001f) return;
            var up=-delta/d;
            var ahead=Vector3.ProjectOnPlane(front,up);
            if(ahead.sqrMagnitude<.0001f) ahead=Vector3.ProjectOnPlane(Vector3.up,up);
            if(ahead.sqrMagnitude<.0001f) ahead=Vector3.ProjectOnPlane(Vector3.right,up);
            segment.SetPositionAndRotation(start,Quaternion.LookRotation(ahead,up));
            segment.localScale=new Vector3(1,d/length,1);
        }

        void Arm(Outfit set,int index,Vector3 shoulder,Vector3 side)
        {
            var wrist=wrists[index];
            var end=wrist.position-wrist.up*(suit.IsSuitWorn?.057f:.041f);
            Vector3 dir=end-shoulder;
            float d=Mathf.Max(.01f,dir.magnitude);
            if(Lead==(index==0?-1:1)) ElbowReach=d;
            dir/=d;
            // Two-bone solution. Allow a small scapula excursion at full extension.
            if(d>.55f)
            {
                shoulder+=dir*Mathf.Min(.072f,d-.55f);
                d=Vector3.Distance(shoulder,end);
            }
            float a=.31f, b=.245f;
            float along=Mathf.Clamp((a*a-b*b+d*d)*.5f/d,d*.26f,d*.68f);
            Vector3 pole=Vector3.ProjectOnPlane(down*.94f+side*.54f-forward*.46f,dir);
            if(pole.sqrMagnitude<.001f) pole=Vector3.ProjectOnPlane(side,dir);
            float height=Mathf.Sqrt(Mathf.Max(.00024f,a*a-along*along));
            Vector3 elbow=shoulder+dir*along+pole.normalized*height;
            // Solve the grip from the fixed palm back to the elbow. The hand can
            // roll around the tube, but its fingers must still close across it.
            int sign=index==0?-1:1;
            var grip=hands[index];
            float lockIn=railLock[index];
            if(lockIn>0)
            {
                Vector3 palm=wrist.position+wrist.up*PalmLength;
                Vector3 span=palm-shoulder;
                float reach=Mathf.Max(.01f,span.magnitude);
                Vector3 ray=span/reach;
                float cuff=suit.IsSuitWorn?.057f:.041f;
                float lower=b+cuff+PalmLength;
                float advance=Mathf.Clamp((a*a-lower*lower+reach*reach)/(2*reach),0,a);
                float radius=Mathf.Sqrt(Mathf.Max(0,a*a-advance*advance));
                // Place the elbow on the outside of the arm, away from the rail.
                var bend=Vector3.ProjectOnPlane(grip.normal+side*.64f-strokeForward*.29f,ray);
                if(bend.sqrMagnitude<.0001f) bend=pole;
                Vector3 bent=shoulder+ray*advance+bend.normalized*radius;
                elbow=Vector3.Lerp(elbow,bent,lockIn);
                Vector3 fore=(palm-elbow).normalized;
                // Roll about the rail instead of tilting the shaft through the
                // fingers. Let the elbow absorb the remaining wrist deviation.
                Vector3 axis=Vector3.Dot(wrist.right,grip.tangent)<0?-grip.tangent:grip.tangent;
                Vector3 radial=Vector3.Cross(axis,fore).normalized;
                if(radial.sqrMagnitude<.01f) radial=Vector3.ProjectOnPlane(wrist.forward,axis).normalized;
                wrist.rotation=Quaternion.Slerp(wrist.rotation,RailPose(radial,axis,sign),lockIn);
                palm=Vector3.Lerp(palm,grip.point+radial*PalmDepth,lockIn);
                wrist.position=palm-wrist.up*PalmLength;
                end=wrist.position-wrist.up*cuff;
                Vector3 arm=Vector3.RotateTowards(wrist.up,(end-elbow).normalized,18*Mathf.Deg2Rad,0);
                elbow=Vector3.Lerp(elbow,end-arm*b,lockIn);
                if(Lead==sign)
                {
                    WristBend=Vector3.Angle(end-elbow,wrist.up);
                    ElbowReach=Vector3.Distance(shoulder,end);
                    Palm=wrist.position+wrist.up*PalmLength;
                    var tube=Vector3.ProjectOnPlane(Palm-grip.point,grip.tangent);
                    ContactError=Mathf.Abs(tube.magnitude-PalmDepth);
                }
            }
            Link(set.upper[index],shoulder,elbow,forward,a);
            Link(set.fore[index],elbow,end,side,b);
        }

        static void LiftFoot(ref Vector3 point,float clearance)
        {
            var up=new Vector3(point.x,point.y,0);
            float deficit=EVASpaceLocomotion.HullEnvelope(point.z)+clearance-up.magnitude;
            if(deficit>0 && up.sqrMagnitude>.01f) point+=up.normalized*deficit;
        }

        bool berthArms;
        void ShowBerthArms(bool show)
        {
            if(berthArms!=show)
            {
                berthArms=show;
                // The seated torso would intersect the sleeping bag. Use just the
                // two flight sleeves, ending inside the existing wrist seals.
                foreach(Transform part in flight.root)
                    if(part!=flight.fore[0] && part!=flight.fore[1]) part.gameObject.SetActive(!show);
            }
            if(!show) return;
            for(int i=0;i<2;i++)
            {
                var wrist=wrists[i];
                var end=wrist.position-wrist.up*.041f;
                var elbow=head.TransformPoint(new Vector3(i==0?-.32f:.32f,-.405f,.085f));
                Link(flight.fore[i],elbow,end,head.up,.245f);
            }
        }

        void LateUpdate()
        {
            if(!ready || !head || !suit) return;
            bool suited=suit.IsSuitWorn;
            bool sleeves=wake && wake.Opening && wake.HandsVisible;
            ShowBerthArms(sleeves);
            bool hidden=!sleeves && (OrbitMenu.Blocked || wake && !wake.HandsVisible);
            var set=suited?pressure:flight;
            if(flight.root.gameObject.activeSelf!=( !suited && !hidden)) flight.root.gameObject.SetActive(!suited && !hidden);
            if(pressure.root.gameObject.activeSelf!=(suited && !hidden)) pressure.root.gameObject.SetActive(suited && !hidden);
            if(hidden || sleeves){oldPosition=head.position;return;}
            var pos=head.position;
            float dt=Mathf.Min(Time.deltaTime,.05f);
            Vector3 motion=pos-oldPosition;
            oldPosition=pos;
            if(motion.sqrMagnitude>.1f) {trail=Vector3.zero;yaw=head.eulerAngles.y;}
            else if(dt>.0001f) trail=Vector3.Lerp(trail,Vector3.ClampMagnitude(-motion/dt,1),1-Mathf.Exp(-4*dt));
            var flat=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(flat.sqrMagnitude>.012f)
            {
                float target=Mathf.Atan2(flat.x,flat.z)*Mathf.Rad2Deg;
                float lag=desk && desk.IsDesktopPreviewActive?0:Mathf.Clamp(Mathf.DeltaAngle(target,yaw),-33,33);
                yaw=target+lag*Mathf.Exp(-4.5f*dt);
            }
            Quaternion baseRotation=Quaternion.Euler(0,yaw,0);
            bool exterior=air && air.IsOutside;
            float clearance=pos.y+1.507f;
            if(exterior)
            {
                float radial=new Vector2(pos.x,pos.y).magnitude;
                float hull=EVASpaceLocomotion.HullEnvelope(pos.z);
                clearance=Mathf.Clamp(radial-hull,.30f,2f);
                if(ride && ride.IsRiding) clearance=1.55f;
            }
            float restraint=exterior && ride && ride.IsRiding ? ride.Seating : 0f;
            float targetTuck=Mathf.Clamp01((1.59f-clearance)/1.10f);
            tuck=Mathf.Lerp(tuck,targetTuck,1-Mathf.Exp(-13*dt));
            float dip=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.98f,-head.forward.y));
            float lookIntoHull=exterior?Mathf.Clamp01(-Vector3.Dot(head.forward,new Vector3(pos.x,pos.y,0).normalized)):0;
            float chestPitch=exterior?Mathf.Lerp(10,Mathf.Lerp(46,79,lookIntoHull),tuck):Mathf.Lerp(0,59,Mathf.InverseLerp(.52f,1,tuck));
            if(!exterior && pos.z>7.32f && pos.z<8.68f && pos.y>.54f) chestPitch=Mathf.Min(chestPitch,10);
            // In free fall the torso trails behind the wrists. At a rail bring the
            // shoulders over the tube before closing the fingers. No camera animation.
            float targetLean=0;
            if(exterior && Lead!=0)
                targetLean=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.18f,.72f,Vector3.Distance(pos,GripPoint)));
            if(ride && ride.IsRiding) targetLean=0;
            lean=Mathf.MoveTowards(lean,targetLean,dt*4.0f);
            var rotation=baseRotation*Quaternion.Euler(chestPitch,0,0);
            var radialUp=new Vector3(pos.x,pos.y,0).normalized;
            Vector3 heading=exterior?BodyTangent(radialUp,baseRotation*Vector3.forward):baseRotation*Vector3.forward;
            if(exterior && lean>.001f && Vector3.Cross(heading,radialUp).sqrMagnitude>.01f)
                rotation=Quaternion.Slerp(rotation,Quaternion.LookRotation(heading,radialUp)*Quaternion.Euler(81,0,0),lean);
            Vector3 right=rotation*Vector3.right;
            forward=rotation*Vector3.forward;
            down=rotation*Vector3.down;
            float breath=.0024f*Mathf.Sin(Time.time*1.65f);
            // A person bends at the cervical spine to look at the belt. Model the
            // corresponding eye-to-shoulder displacement without translating the eyes.
            Vector3 neck=pos+down*(.18f+breath)-forward*(.093f+dip*(suited?.103f:.118f));
            if(exterior && !Boarding)
            {
                // Keep the shoulder line behind the visor when sighting past the
                // horizon. Rounded elbows can otherwise intersect the near plane.
                var view=head.forward;
                float intrusion=Vector3.Dot(neck-pos,view)+.131f;
                if(intrusion>0) neck-=view*(intrusion*(1-dip));
            }
            if(exterior)
            {
                float sight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.24f,.90f,Vector3.Dot(head.forward,heading)));
                neck=Vector3.Lerp(neck,pos-radialUp*(.065f+breath)-heading*(.073f+.074f*sight),lean);
            }
            if(Boarding) neck+=baseRotation*Vector3.forward*.080f;
            set.jacket.SetPositionAndRotation(neck,rotation);
            if(suited && suit.UsesSuitHarness && suit.TetherPlayerAttach)
                suit.TetherPlayerAttach.SetPositionAndRotation(neck+down*.435f+right*.153f+forward*.119f,rotation);
            Vector3 hips=neck+down*.526f+forward*(.027f+dip*.067f);
            var bootFrame=Quaternion.LookRotation(Vector3.back,Vector3.up);
            if(restraint>0)
            {
                var centered=ride.ArmRideAnchor.position+new Vector3(0,.777f,.094f);
                hips=Vector3.Lerp(hips,centered,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.97f,restraint)));
            }
            for(int i=0;i<2;i++)
            {
                int sign=i==0?-1:1;
                Vector3 side=right*sign;
                Arm(set,i,neck+side*.182f+down*.059f,side);
                Vector3 hip=hips+Vector3.Slerp(side,Vector3.left*sign,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.93f,restraint)))*.094f;
                float idle=Mathf.Sin(.99f*Time.time+sign*1.3f);
                float drift=idle*.041f+sign*.032f;
                float flex=Mathf.Lerp(.76f,1.20f,tuck)+drift+dip*.22f;
                float bend=Mathf.Lerp(.03f,.96f,tuck)-drift;
                if(exterior){flex=Mathf.Lerp(.37f,-.19f,tuck)+drift; bend=Mathf.Lerp(.38f,.63f,tuck)-drift;}
                Vector3 knee=hip+(down*Mathf.Cos(flex)+forward*Mathf.Sin(flex)+side*.123f+trail*.105f).normalized*.399f;
                Vector3 ankle=knee+(down*Mathf.Cos(bend)-forward*Mathf.Sin(bend)+side*.092f+trail*.14f).normalized*.382f;
                if(exterior)
                {
                    LiftFoot(ref knee,.165f);
                    LiftFoot(ref ankle,.255f);
                }
                else
                {
                    knee.y=Mathf.Max(knee.y,-1.388f);
                    ankle.y=Mathf.Max(ankle.y,-1.359f);
                }
                Quaternion footRotation=rotation*Quaternion.Euler(12f-bend*17f,sign*9,sign*4);
                if(restraint>0)
                {
                    // Left and right boot enter their own heel cups in sequence.
                    float u=Mathf.InverseLerp(.36f+.14f*i,.84f+.14f*i,restraint);
                    float lockIn=Mathf.SmoothStep(0,1,u);
                    ankle=Vector3.Lerp(ankle,ride.Ankle(sign),lockIn)+Vector3.up*(.105f*Mathf.Sin(Mathf.PI*u));
                    var delta=ankle-hip;
                    float span=Mathf.Max(.01f,delta.magnitude);
                    float dist=(.399f*.399f-.382f*.382f+span*span)/(2*span);
                    float bendHeight=Mathf.Sqrt(Mathf.Max(0,.399f*.399f-dist*dist));
                    var pole=Vector3.ProjectOnPlane(Vector3.back+Vector3.left*(.16f*sign),delta).normalized;
                    knee=Vector3.Lerp(knee,hip+delta.normalized*dist+pole*bendHeight,lockIn);
                    footRotation=Quaternion.Slerp(footRotation,bootFrame,lockIn);
                }
                Link(set.thigh[i],hip,knee,forward,.399f);
                Link(set.shin[i],knee,ankle,forward,.382f);
                set.boot[i].SetPositionAndRotation(ankle,footRotation);
            }
        }
    }
}
