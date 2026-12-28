using System.Collections.Generic;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using SpaceStationVR.Stage5;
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
                    if(Application.platform==RuntimePlatform.Android)
                    {
                        upper[i].gameObject.SetActive(false);
                        fore[i].gameObject.SetActive(false);
                    }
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
        Transform waistRing, tetherHook, tetherHookTip;
        Material hookAccentMat;
        EVASuitController suit;
        EVAAirlockSequence air;
        EVADesktopPreviewController desk;
        StationMicroGravityPlayer motor;
        DawnSequence wake;
        EVARoboticArmRide ride;
        EVAStage4Controller stations;
        struct ExteriorBox { public Transform t; public Vector3 center, size; }
        List<ExteriorBox> exteriorBoxes;
        Stage5Strut[] exteriorStruts;
        bool exteriorScanned;
        readonly float[] retraction=new float[2];
        readonly Transform[] wrists=new Transform[2];
        readonly RaycastHit[] buffer=new RaycastHit[16];
        Vector3 forward,down,oldPosition,trail,strokeForward;
        Vector3 shoulderHeading;
        int headingFrame=-1;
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
        readonly float[] railLock=new float[2], standOff=new float[2];
        readonly Vector3[] heldAxis=new Vector3[2], heldRadial=new Vector3[2];
        readonly Vector3[] heldPoint=new Vector3[2];
        public float Closure {get;private set;}
        public float ElbowReach {get;private set;}
        public Vector3 Palm {get;private set;}
        public float WristBend {get;private set;}
        public float WristError {get;private set;}
        public Transform Foot(int side)=>(suit.IsSuitWorn?pressure:flight).boot[side];
        public Transform Wrist(int side)=>wrists[side];
        internal Transform UpperArm(int side)=>(suit.IsSuitWorn?pressure:flight).upper[side];
        internal Transform Forearm(int side)=>(suit.IsSuitWorn?pressure:flight).fore[side];
        public Transform WaistRingTransform => waistRing;
        public Transform TetherHookTransform => tetherHook;
        public Transform TetherHookTip => tetherHookTip;
        public float SleeveError(int side)
        {
            var segment=(suit.IsSuitWorn?pressure:flight).fore[side];
            var socket=wrists[side].position-wrists[side].up*(suit.IsSuitWorn?.057f:.041f);
            return Vector3.Distance(segment.TransformPoint(0,-.245f,0),socket);
        }
        public float CuffBend(int side)=>Vector3.Angle(-(suit.IsSuitWorn?pressure:flight).fore[side].up,wrists[side].up);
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
            BuildWaistHarness();
            yaw=head.eulerAngles.y;
            oldPosition=head.position;
            ready=true;
            ResetGrip();
        }

        void OnDestroy()
        {
            if (hookAccentMat) Destroy(hookAccentMat);
        }

        // B3-05: physical waist D-ring & swiveling metallic carabiner hook bolted to EVA_Jacket.
        void BuildWaistHarness()
        {
            if (pressure == null || !pressure.jacket || waistRing) return;
            waistRing = new GameObject("Orbit_WaistRing").transform;
            waistRing.SetParent(pressure.jacket, false);
            waistRing.localPosition = new Vector3(.138f, -.362f, .162f);
            waistRing.localRotation = Quaternion.Euler(6f, 20f, 0f);

            var brushed = Stage5Surface.Brushed;
            var dark = Stage5Surface.DarkMetal;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader)
            {
                hookAccentMat = new Material(shader) { name = "Orbit_CarabinerGold" };
                hookAccentMat.SetColor("_BaseColor", new Color(.94f, .74f, .28f, 1f));
                hookAccentMat.SetFloat("_Metallic", .76f);
                hookAccentMat.SetFloat("_Smoothness", .62f);
            }

            // Harness belt anchor plate + welded D-ring frame
            MakeHardwareBar("BeltStrap", waistRing, new Vector3(-.04f, 0f, -.008f), new Vector3(.135f, .042f, .014f), dark);
            MakeHardwareBar("AnchorPlate", waistRing, new Vector3(0f, 0f, .002f), new Vector3(.058f, .046f, .016f), brushed);
            MakeHardwareBar("DRingTop", waistRing, new Vector3(0f, .016f, .017f), new Vector3(.036f, .008f, .018f), brushed);
            MakeHardwareBar("DRingBottom", waistRing, new Vector3(0f, -.016f, .017f), new Vector3(.036f, .008f, .018f), brushed);
            MakeHardwareBar("DRingOuter", waistRing, new Vector3(0f, 0f, .026f), new Vector3(.036f, .040f, .008f), brushed);

            // Swiveling carabiner hook attached to the D-ring outer bar
            tetherHook = new GameObject("Orbit_TetherHook").transform;
            tetherHook.SetParent(waistRing, false);
            tetherHook.localPosition = new Vector3(0f, 0f, .028f);
            tetherHook.localRotation = Quaternion.identity;

            MakeHardwareBar("CarabinerSpine", tetherHook, new Vector3(-.011f, 0f, .028f), new Vector3(.009f, .010f, .054f), brushed);
            MakeHardwareBar("CarabinerNose", tetherHook, new Vector3(0f, 0f, .054f), new Vector3(.028f, .010f, .010f), brushed);
            MakeHardwareBar("CarabinerBase", tetherHook, new Vector3(0f, 0f, .004f), new Vector3(.026f, .010f, .010f), brushed);
            MakeHardwareBar("CarabinerGate", tetherHook, new Vector3(.011f, 0f, .029f), new Vector3(.010f, .012f, .040f), hookAccentMat ? hookAccentMat : brushed);
            MakeHardwareBar("CableFerrule", tetherHook, new Vector3(0f, 0f, .064f), new Vector3(.014f, .014f, .016f), brushed);

            tetherHookTip = new GameObject("Orbit_TetherHookTip").transform;
            tetherHookTip.SetParent(tetherHook, false);
            tetherHookTip.localPosition = new Vector3(0f, 0f, .072f);
            tetherHookTip.localRotation = Quaternion.identity;
        }

        static void MakeHardwareBar(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr)
            {
                if (mat) mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public void AimTetherHook(Vector3 outgoingWorldPoint)
        {
            if (!tetherHook || !waistRing) return;
            Vector3 localDir = waistRing.InverseTransformDirection(outgoingWorldPoint - tetherHook.position);
            if (localDir.sqrMagnitude < 1e-6f) return;
            localDir.Normalize();
            // Keep carabiner outside the pressure suit torso while swiveling smoothly toward the line.
            localDir.z = Mathf.Max(0.22f, localDir.z);
            localDir.Normalize();
            tetherHook.localRotation = Quaternion.LookRotation(localDir, Vector3.up);
            if (suit && suit.TetherPlayerAttach && tetherHookTip)
                suit.TetherPlayerAttach.SetPositionAndRotation(tetherHookTip.position, tetherHookTip.rotation);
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
            hands[0]=hands[1]=default; strokeForward=shoulderHeading=Vector3.zero;
            railLock[0]=railLock[1]=WristBend=0;
            heldAxis[0]=heldAxis[1]=Vector3.zero;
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
            if(strokeForward.sqrMagnitude<.5f) return along;
            float turn=Vector3.SignedAngle(along,gaze,up);
            // Turn the shoulder girdle with a desktop side glance before the
            // planted arm is between the eyes and the rail. Fade the yaw out
            // near nadir, where tiny mouse movements can reverse the heading.
            if(desk && desk.IsDesktopPreviewActive && !Boarding)
            {
                float follow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(8,58,Mathf.Abs(turn)));
                float horizontal=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.62f,gaze.magnitude));
                var target=Quaternion.AngleAxis(turn*follow*horizontal,up)*along;
                // Both gloves and the jacket sample this frame. Integrate once,
                // including when a mouse turn crosses the +/-180 degree seam.
                if(headingFrame!=Time.frameCount || shoulderHeading==Vector3.zero)
                {
                    var previous=Vector3.ProjectOnPlane(shoulderHeading,up);
                    float step=260f*Mathf.Min(.05f,Time.deltaTime);
                    float delta=Vector3.SignedAngle(previous,target,up);
                    shoulderHeading=previous.sqrMagnitude<.01f?target:
                        Quaternion.AngleAxis(Mathf.Clamp(delta,-step,step),up)*previous.normalized;
                    headingFrame=Time.frameCount;
                }
                return shoulderHeading;
            }
            if(gaze.sqrMagnitude<.20f) return along;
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

        // Slide the open web between thumb and index onto the tube. Both stages
        // use the same palm centre, including the elbow solve later this frame.
        static Vector3 RailPalm(Vector3 point,Vector3 radial,Vector3 axis,float gap) =>
            point+radial*(PalmDepth+gap)-Vector3.Cross(radial,axis)*(.40f*gap);

        public float PoseHand(int side,Transform wrist,float grip)
        {
            int index=side<0?0:1;
            railLock[index]=0;
            bool pc=desk && desk.IsDesktopPreviewActive;
            bool scripted=!pc && OrbitTraverse.HasControl;
            if(!ready || !head || (!pc && !scripted) || wake && wake.Opening) return grip;
            bool outside=air && air.IsOutside;
            Vector3 origin=head.position;
            Quaternion facing=Quaternion.Euler(0,head.eulerAngles.y,0);
            bool occupied=pc && (side>0 && desk.HeldProp || side<0 && desk.WristUp);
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
                    var hand=origin+across*(side*.345f)+along*.055f-up*.170f;
                    var aim=Quaternion.LookRotation(along-up*.25f,up)*Quaternion.Euler(0,0,180)*Quaternion.Euler(90,0,0);
                    wrist.SetPositionAndRotation(Vector3.Lerp(wrist.position,hand,lean),Quaternion.Slerp(wrist.rotation,aim,lean));
                }
            }
            if(!occupied) ProtectGlove(wrist,index,outside);
            else retraction[index]=0;
            Grip g=hands[index];
            if(occupied || g.weight<=0) heldAxis[index]=Vector3.zero;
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
                float extent=Vector3.Distance(g.point,origin);
                float blend=g.weight*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.73f,.91f,extent)));
                float fingerBase=climbing?PalmLength:.077f;
                float align=blend;
                Quaternion target;
                Vector3 contact;
                if(climbing)
                {
                    // Keep the signed tangent of each hand through a reversal or
                    // a branch turn, until the departing hand has cleared its rod.
                    if(heldAxis[index]==Vector3.zero || heldPoint[index]!=g.point)
                    {
                        heldPoint[index]=g.point;
                        heldAxis[index]=Vector3.Dot(Vector3.Cross(n,across),tangent)<0?-tangent:tangent;
                        heldRadial[index]=-across;
                    }
                    var axis=heldAxis[index];
                    dorsal=heldRadial[index];
                    align=Mathf.Clamp01(blend/.64f);
                    railLock[index]=Mathf.SmoothStep(0,1,align);
                    standOff[index]=.124f*Mathf.SmoothStep(1,0,Mathf.InverseLerp(.64f,1,blend));
                    target=RailPose(dorsal,axis,side);
                    contact=RailPalm(g.point,dorsal,axis,standOff[index]);
                }
                else
                {
                    contact=g.point+n*(Boarding?.057f:.050f);
                    target=Quaternion.LookRotation(direction,dorsal)*Quaternion.Euler(0,0,180)*Quaternion.Euler(90,0,0);
                }
                Vector3 seat=contact-target*Vector3.up*fingerBase;
                Vector3 approach=climbing?n*.142f:n*.048f;
                wrist.position=Vector3.Lerp(wrist.position,seat,align)+approach*Mathf.Sin(align*Mathf.PI);
                wrist.rotation=Quaternion.Slerp(wrist.rotation,target,align);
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
            return grip;
        }

        void EnsureExteriorObstacles()
        {
            if(exteriorScanned) return;
            exteriorScanned=true;
            exteriorBoxes=new List<ExteriorBox>(20);
            foreach(var mf in FindObjectsOfType<MeshFilter>(false))
            {
                if(!mf || !mf.sharedMesh) continue;
                string n=mf.name;
                if(n.StartsWith("Orbit_",System.StringComparison.Ordinal)) n=n.Substring(6);
                if(n.StartsWith("RelayPod",System.StringComparison.Ordinal))
                {
                    var b=mf.sharedMesh.bounds;
                    exteriorBoxes.Add(new ExteriorBox{t=mf.transform,center=b.center,size=b.size+new Vector3(.05f,.05f,.08f)});
                }
                else if(n.Length==6 && n.StartsWith("Hold",System.StringComparison.Ordinal) &&
                    char.IsDigit(n[4]) && char.IsDigit(n[5]))
                {
                    var b=mf.sharedMesh.bounds;
                    exteriorBoxes.Add(new ExteriorBox{t=mf.transform,center=b.center,size=b.size+new Vector3(.025f,.025f,.025f)});
                }
            }
            exteriorStruts=FindObjectsOfType<Stage5Strut>(false);
        }

        // Move the free desktop glove as a unit. A deliberate grip blends from
        // this safe pose into its own calibrated contact, without moving the ray.
        void ProtectGlove(Transform wrist,int index,bool outside)
        {
            Vector3 half=wrist.up*.078f;
            Vector3 centre=wrist.position+half;
            Vector3 ray=centre-head.position;
            float length=ray.magnitude;
            if(length<.001f) return;
            Vector3 direction=ray/length;
            float limit=length;
            const float radius=.066f;
            bool idle=hands[index].weight<=.001f;
            if(outside)
            {
                if(!stations) stations=FindObjectOfType<EVAStage4Controller>();
                if(stations)
                {
                    var arm=stations.ArmDockControl;
                    if(arm)
                    {
                        PanelLimit(arm.parent,new Vector3(0,.085f,.009f),new Vector3(.65f,.39f,.13f));
                        if(stations.Freight) PanelLimit(stations.Freight.Console,new Vector3(0,0,-.024f),new Vector3(.48f,.30f,.118f));
                    }
                    PanelLimit(stations.SolarGroupTransform,new Vector3(0,0,-.024f),OrbitArray.PanelSize);
                    PanelLimit(stations.ThermalGroupTransform,new Vector3(0,0,-.042f),OrbitField.BodySize);
                }
                if(idle) EnsureExteriorObstacles();
            }
            else
            {
                for(int j=-1;j<=1;j++)
                {
                    int n=Physics.SphereCastNonAlloc(head.position+half*j,radius,direction,buffer,length,1<<2,QueryTriggerInteraction.Ignore);
                    for(int k=0;k<n;k++)
                    {
                        var c=buffer[k].collider;
                        if(c && !c.transform.IsChildOf(transform)) limit=Mathf.Min(limit,buffer[k].distance);
                    }
                }
            }
            // Retract immediately but ease back out when clearing an edge.
            float maxPull=outside?Mathf.Max(0,length-.33f):length;
            retraction[index]=Mathf.Clamp(retraction[index]-Time.deltaTime*.85f,
                Mathf.Min(length-limit,maxPull),maxPull);
            wrist.position-=direction*retraction[index];
            if(outside)
            {
                float lift=0;
                for(int j=0;j<=2;j++)
                {
                    var p=wrist.position+half*j;
                    if(p.z>=-8.15f && p.z<10.3f) lift=Mathf.Max(lift,OrbitShell.Skin(p)+radius-OrbitShell.Radius(p));
                }
                wrist.position+=new Vector3(centre.x,centre.y,0).normalized*lift;

                // Clear idle gloves & fingertips from exterior equipment boxes (RelayPod cables),
                // handrail end-caps (Hold01..12 while coasting). Check support posts after seating.
                if(idle && exteriorBoxes!=null)
                {
                    for(int i=0;i<exteriorBoxes.Count;i++)
                    {
                        var o=exteriorBoxes[i];
                        if(!o.t || !o.t.gameObject.activeInHierarchy || (o.t.position-wrist.position).sqrMagnitude>2.5f) continue;
                        var sc=o.t.lossyScale;
                        Vector3 ext=o.size*.5f+new Vector3(radius/Mathf.Max(.001f,Mathf.Abs(sc.x)),
                            radius/Mathf.Max(.001f,Mathf.Abs(sc.y)),radius/Mathf.Max(.001f,Mathf.Abs(sc.z)));
                        Vector3 bestPush=Vector3.zero;
                        for(int j=0;j<=2;j++)
                        {
                            Vector3 lp=o.t.InverseTransformPoint(wrist.position+half*j)-o.center;
                            float px=ext.x-Mathf.Abs(lp.x), py=ext.y-Mathf.Abs(lp.y), pz=ext.z-Mathf.Abs(lp.z);
                            if(px>0 && py>0 && pz>0)
                            {
                                Vector3 localPush=px<=py && px<=pz ? new Vector3(lp.x>=0?px:-px,0,0)
                                    : py<=pz ? new Vector3(0,lp.y>=0?py:-py,0)
                                    : new Vector3(0,0,lp.z>=0?pz:-pz);
                                Vector3 wp=o.t.TransformVector(localPush);
                                if(wp.sqrMagnitude>bestPush.sqrMagnitude) bestPush=wp;
                            }
                        }
                        if(bestPush.sqrMagnitude>0) wrist.position+=bestPush;
                    }
                }

            }

            void PanelLimit(Transform panel,Vector3 offset,Vector3 size)
            {
                if(!panel || !panel.gameObject.activeInHierarchy) return;
                var from=panel.InverseTransformPoint(head.position);
                var delta=panel.InverseTransformVector(direction);
                var span=panel.InverseTransformVector(half);
                var scale=panel.lossyScale;
                for(int k=0;k<3;k++)
                    size[k]+=2*(Mathf.Abs(span[k])+radius/Mathf.Max(.001f,Mathf.Abs(scale[k])));
                var box=new Bounds(offset,size);
                if(box.IntersectRay(new Ray(from,delta),out float t) && t>=0)
                    limit=Mathf.Min(limit,t/delta.magnitude);
            }
        }

        // Only used by the synthetic free-hand solve. A correction before seating the
        // cuff can be lost when the sleeve is shortened to anatomical reach. Test the
        // seated wrist, cuff and fingers, pushing away from the nearest post surface.
        Vector3 ClearPost(Transform wrist,int index)
        {
            if(exteriorStruts==null) return Vector3.zero;
            Vector3 position=wrist.position, axis=wrist.up, delta=Vector3.zero;
            foreach(var post in exteriorStruts)
            {
                if(!post || !post.from || !post.to || !post.gameObject.activeInHierarchy) continue;
                Vector3 a=post.from.position, ab=post.to.position-a;
                float d=ab.sqrMagnitude;
                if(d<.0001f) continue;
                float clearance=post.radius+.082f;
                Vector3 rel=position-a;
                if((rel-ab*Mathf.Clamp01(Vector3.Dot(rel,ab)/d)).sqrMagnitude>.12f) continue;
                for(int j=-1;j<=3;j++)
                {
                    var p=rel+axis*(j*.059f);
                    var lateral=p-ab*Mathf.Clamp01(Vector3.Dot(p,ab)/d);
                    float distance=lateral.magnitude;
                    if(distance>=clearance) continue;
                    var normal=distance>.0001f?lateral/distance:head.right*(index==0?-1:1);
                    var push=normal*(clearance-distance);
                    if(push.sqrMagnitude>delta.sqrMagnitude) delta=push;
                }
            }
            return delta;
        }

        // Synthetic first-person arms only. The shoulder/forearm can still hit
        // something after the palm's early ray test; measure the final pose.
        void ClearExteriorArm(int side,Transform wrist,bool planted,float cuff,float upper,float lower,
                             ref Vector3 shoulder,ref Vector3 elbow,ref Vector3 end)
        {
            if(!stations) stations=FindObjectOfType<EVAStage4Controller>();
            var cargo=stations?stations.Freight:null;
            MeshFilter panel=null;
            Bounds face=default;
            Matrix4x4 worldToPanel=default;
            Vector3 scale=Vector3.one;
            if(cargo && cargo.PanelFace && (head.position-cargo.Console.position).sqrMagnitude<1.4f)
            {
                cargo.FaceOperator();
                panel=cargo.PanelFace;
                face=panel.sharedMesh.bounds;
                worldToPanel=panel.transform.worldToLocalMatrix;
                var s=panel.transform.lossyScale;
                scale=new Vector3(Mathf.Abs(s.x),Mathf.Abs(s.y),Mathf.Abs(s.z));
            }
            var originalShoulder=shoulder;
            var originalElbow=elbow;
            var originalWrist=wrist.position;
            var originalRotation=wrist.rotation;
            const float safe=.006f;
            float separation=Clearance(shoulder,elbow,end,wrist.position,wrist.rotation,!planted);
            if(separation>=safe) return;
            var bestShoulder=shoulder;
            var bestElbow=elbow;
            var bestEnd=end;
            var bestWrist=wrist.position;
            var bestRotation=wrist.rotation;
            float best=separation;

            if(planted)
            {
                // With a real grip, keep the palm and cuff where the rail put
                // them. Pivot the bend around the two endpoints to clear the
                // visor. Changing that bend keeps both sleeve lengths.
                var chord=(end-shoulder).normalized;
                for(int n=1;n<=8;n++)
                {
                    float turn=((n+1)/2)*12.5f*(n%2==0?1:-1);
                    var candidate=shoulder+Quaternion.AngleAxis(turn,chord)*(originalElbow-shoulder);
                    float bend=Vector3.Angle(end-candidate,wrist.up);
                    if(bend>Mathf.Max(17.85f,Vector3.Angle(end-originalElbow,wrist.up)+.05f)) continue;
                    float score=Clearance(shoulder,candidate,end,wrist.position,wrist.rotation,false);
                    if(score>best)
                    {
                        best=score;
                        bestElbow=candidate;
                    }
                    if(score>=safe) break;
                }
                // If the turn brings the shoulder itself into the visor, a
                // roll alone cannot help. Adjust the shoulder within the
                // jacket's reach and choose a new bend within the cuff cone.
                // The planted glove and both sleeve lengths still stay fixed.
                if(best<safe)
                {
                    float upperLength=Vector3.Distance(originalShoulder,originalElbow);
                    float lowerLength=Vector3.Distance(originalElbow,end);
                    float expectedBend=Mathf.Max(17.8f,Vector3.Angle(end-originalElbow,wrist.up));
                    float preferred=Mathf.Sign(Vector3.Dot(originalShoulder-head.position,head.right));
                    var grip=hands[side<0?0:1];
                    // The safety rail is cylindrical. Turning the glove around
                    // its shaft keeps the same calibrated handle contact, but
                    // gives the cuff room to lead the elbow clear of the eye.
                    for(int rollIndex=0;rollIndex<=6;rollIndex++)
                    {
                        float roll=((rollIndex+1)/2)*13f*(rollIndex%2==0?1:-1);
                        var swing=Quaternion.AngleAxis(roll,grip.tangent);
                        var candidateWrist=grip.point+swing*(originalWrist-grip.point);
                        var candidateRot=swing*originalRotation;
                        var normal=candidateRot*Vector3.up;
                        var axis0=candidateRot*Vector3.right;
                        var candidateEnd=candidateWrist-normal*cuff;
                        for(int shift=0;shift<6;shift++)
                        {
                            float x=shift==0?0:(shift==3||shift==5?-preferred:preferred)*.145f;
                            float y=shift==0?0:shift<=3?-.135f:.095f;
                            float z=shift==0?0:shift==1?-.08f:-.13f;
                            var seat=originalShoulder+head.TransformVector(new Vector3(x,y,z));
                            for(int ring=0;ring<=2;ring++)
                            for(int sample=0;sample<(ring==0?1:8);sample++)
                            {
                                var axis=Quaternion.AngleAxis(sample*45f,normal)*axis0;
                                var fore=Quaternion.AngleAxis(ring*expectedBend*.5f,axis)*normal;
                                var pivot=candidateEnd-fore*lowerLength;
                                var delta=seat-pivot;
                                if(delta.sqrMagnitude<.0001f) continue;
                                var root=pivot+delta.normalized*upperLength;
                                float offset=Vector3.Distance(root,originalShoulder);
                                if(offset>.181f) continue;
                                float score=Clearance(root,pivot,candidateEnd,candidateWrist,candidateRot,false)
                                    -offset*.10f-Mathf.Abs(roll)*.00022f;
                                if(score<=best) continue;
                                best=score;
                                bestShoulder=root;
                                bestElbow=pivot;
                                bestEnd=candidateEnd;
                                bestWrist=candidateWrist;
                                bestRotation=candidateRot;
                            }
                            if(best>=safe) break;
                        }
                        if(best>=safe) break;
                    }
                }
            }
            else
            {
                // A close console may leave no room directly in front of the
                // visor. Fold free arms down/out beside it, not back into the
                // camera. Choose the smallest safe adjustment, preserving two
                // links and a seated wrist through every candidate.
                for(int route=0;route<3 && best<safe;route++)
                {
                    Vector3 rest=head.TransformPoint(new Vector3(side*(.33f+.065f*route),-.36f-.025f*route,.12f-.13f*route));
                    for(int n=1;n<=7;n++)
                    {
                        float t=n/7f;
                        var wish=Vector3.Lerp(originalWrist,rest,t);
                        var s=originalShoulder+head.TransformVector(new Vector3(side*.04f,-.05f,-.075f))*t;
                        var wristEnd=wish-originalRotation*Vector3.up*cuff;
                        var axis=wristEnd-s;
                        float d=axis.magnitude;
                        if(d<.03f) continue;
                        axis/=d;
                        float ext=Mathf.Clamp(d/(upper+lower-.016f),.94f,1.13f);
                        d=Mathf.Clamp(d,.115f,(upper+lower-.006f)*ext);
                        float a=upper*ext,b=lower*ext;
                        float advance=(a*a-b*b+d*d)/(2*d);
                        var pole=Vector3.ProjectOnPlane(head.right*side-head.up*.73f-head.forward*.21f,axis);
                        if(pole.sqrMagnitude<.0001f) pole=Vector3.ProjectOnPlane(-head.forward,axis);
                        if(pole.sqrMagnitude<.0001f) continue;
                        wristEnd=s+axis*d;
                        var pivot=s+axis*advance+pole.normalized*Mathf.Sqrt(Mathf.Max(.00001f,a*a-advance*advance));
                        var aligned=Vector3.RotateTowards((wristEnd-pivot).normalized,originalRotation*Vector3.up,12f*Mathf.Deg2Rad,0);
                        var rotation=Quaternion.FromToRotation(originalRotation*Vector3.up,aligned)*originalRotation;
                        var hand=wristEnd+aligned*cuff;
                        float score=Clearance(s,pivot,wristEnd,hand,rotation,true);
                        if(score>best)
                        {
                            best=score;
                            bestShoulder=s; bestElbow=pivot; bestEnd=wristEnd;
                            bestWrist=hand; bestRotation=rotation;
                        }
                        if(score>=safe) break;
                    }
                }
            }
            shoulder=bestShoulder;
            elbow=bestElbow;
            end=bestEnd;
            wrist.SetPositionAndRotation(bestWrist,bestRotation);

            float Clearance(Vector3 s,Vector3 e,Vector3 f,Vector3 w,Quaternion r,bool hand)
            {
                float least=1f;
                for(int i=0;i<=4;i++)
                {
                    float u=i*.25f;
                    least=Mathf.Min(least,Point(Vector3.LerpUnclamped(s,e,u),.104f));
                    least=Mathf.Min(least,Point(Vector3.LerpUnclamped(e,f,u),.086f));
                }
                if(hand)
                {
                    var up=r*Vector3.up;
                    least=Mathf.Min(least,Point(w,.070f));
                    least=Mathf.Min(least,Point(w+up*.073f,.079f));
                    least=Mathf.Min(least,Point(w+up*.143f,.072f));
                }
                return least;
            }

            float Point(Vector3 p,float radius)
            {
                float depth=Vector3.Dot(p-head.position,head.forward);
                var beam=head.position+head.forward*Mathf.Clamp(depth,-.04f,.42f);
                float guard=Mathf.Lerp(.119f,.030f,Mathf.InverseLerp(.055f,.37f,depth));
                float nearest=Vector3.Distance(p,beam)-radius-guard;
                if(panel)
                {
                    var q=Vector3.Scale(worldToPanel.MultiplyPoint3x4(p)-face.center,scale);
                    q=new Vector3(Mathf.Abs(q.x),Mathf.Abs(q.y),Mathf.Abs(q.z))-Vector3.Scale(face.extents,scale);
                    float outside=Vector3.Max(q,Vector3.zero).magnitude;
                    float inside=Mathf.Min(Mathf.Max(q.x,Mathf.Max(q.y,q.z)),0);
                    nearest=Mathf.Min(nearest,outside+inside-radius-.009f);
                }
                return nearest;
            }
        }

        const float MinSleeveScale=.82f, MaxSleeveScale=1.14f;

        // A wrist-constrained solve can put the elbow outside the upper sleeve's
        // compression range. Slide it along the forearm first, without tilting the
        // cuff or displacing the palm. Only the residual goes into the shoulder.
        static void SeatRailElbow(ref Vector3 shoulder,ref Vector3 elbow,ref Vector3 end,Transform wrist,bool planted,float a,float b)
        {
            // The palm pose changes again during approach/release. Solve from
            // the final socket, including the frames before the hand locks.
            var lower=end-elbow;
            var axis=Vector3.RotateTowards(wrist.up,lower.normalized,17.8f*Mathf.Deg2Rad,0);
            float length=Mathf.Clamp(lower.magnitude,b*MinSleeveScale,b*MaxSleeveScale);
            elbow=end-axis*length;
            float upper=Vector3.Distance(shoulder,elbow);
            float target=Mathf.Clamp(upper,a*MinSleeveScale,a*MaxSleeveScale);
            if(Mathf.Approximately(upper,target)) return;

            // Intersect the forearm line with the sphere of allowed upper-arm length.
            var span=end-shoulder;
            float along=Vector3.Dot(span,axis);
            float radialSq=(span-axis*along).sqrMagnitude;
            float offset=Mathf.Sqrt(Mathf.Max(0,target*target-radialSq));
            length=along+(length>=along?offset:-offset);
            elbow=end-axis*Mathf.Clamp(length,b*MinSleeveScale,b*MaxSleeveScale);
            var arm=elbow-shoulder;
            float fitted=Mathf.Clamp(arm.magnitude,a*MinSleeveScale,a*MaxSleeveScale);
            var residual=arm-arm.normalized*fitted;
            // A free hand can briefly lead the body by several centimetres on
            // a transfer. Limit that reach as a unit, without shearing the cuff.
            var excursion=planted?residual:Vector3.ClampMagnitude(residual,.065f);
            shoulder+=excursion;
            var correction=excursion-residual;
            elbow+=correction;
            end+=correction;
            wrist.position+=correction;
        }

        static void Link(Transform segment,Vector3 start,Vector3 end,Vector3 front,float length,bool clampScale=false)
        {
            Vector3 delta=end-start;
            float d=delta.magnitude;
            if(d<.001f) return;
            var up=-delta/d;
            var ahead=Vector3.ProjectOnPlane(front,up);
            if(ahead.sqrMagnitude<.0001f) ahead=Vector3.ProjectOnPlane(Vector3.up,up);
            if(ahead.sqrMagnitude<.0001f) ahead=Vector3.ProjectOnPlane(Vector3.right,up);
            segment.SetPositionAndRotation(start,Quaternion.LookRotation(ahead,up));
            float ratio=d/length;
            if(clampScale) ratio=Mathf.Clamp(ratio,MinSleeveScale,MaxSleeveScale);
            segment.localScale=new Vector3(1,ratio,1);
        }

        void Arm(Outfit set,int index,Vector3 shoulder,Vector3 side)
        {
            var wrist=wrists[index];
            float cuff=suit.IsSuitWorn?.057f:.041f;
            var end=wrist.position-wrist.up*cuff;
            Vector3 dir=end-shoulder;
            float d=Mathf.Max(.01f,dir.magnitude);
            if(Lead==(index==0?-1:1)) ElbowReach=d;
            dir/=d;
            // Two-bone solution with natural scapula excursion at full extension.
            if(d>.54f)
            {
                shoulder+=dir*Mathf.Min(.068f,d-.54f);
                d=Mathf.Max(.01f,Vector3.Distance(shoulder,end));
                dir=(end-shoulder)/d;
            }
            float a=.31f, b=.245f;
            float along=Mathf.Clamp((a*a-b*b+d*d)*.5f/d,Mathf.Max(.04f,d*.26f),Mathf.Min(a-.01f,d*.70f));
            Vector3 pole=Vector3.ProjectOnPlane(down*.88f+side*.68f-forward*.40f,dir);
            if(pole.sqrMagnitude<.001f) pole=Vector3.ProjectOnPlane(side,dir);
            float height=Mathf.Sqrt(Mathf.Max(.0004f,a*a-along*along));
            Vector3 elbow=shoulder+dir*along+pole.normalized*height;

            // Solve the rail grip with an anatomically natural lateral elbow and true rigid two-bone humerus/forearm lengths.
            int sign=index==0?-1:1;
            var grip=hands[index];
            float lockIn=railLock[index];
            if(lockIn>0)
            {
                Vector3 palm=wrist.position+wrist.up*PalmLength;
                Vector3 span=palm-shoulder;
                float reach=Mathf.Max(.01f,span.magnitude);
                Vector3 ray=span/reach;
                float lower=b+cuff+PalmLength;
                float advance=Mathf.Clamp((a*a-lower*lower+reach*reach)/(2*reach),.04f,a-.01f);
                float radius=Mathf.Sqrt(Mathf.Max(.0004f,a*a-advance*advance));
                // Close-in factor is 0 during mid-air approach (extend) and ramps smoothly 0->1 as the palm lands on the rail.
                float closeIn=Mathf.Clamp01(1f-standOff[index]/.124f);
                // The planted palm is fixed in rail space. Bend the elbow back
                // in the current shoulder frame, even when looking across the rail.
                var back=Vector3.ProjectOnPlane(down,grip.normal).normalized;
                var naturalPole=side+back*.80f-grip.normal*.10f;
                var bend=Vector3.ProjectOnPlane(naturalPole,ray);
                if(bend.sqrMagnitude<.0004f) bend=pole;
                Vector3 bent=shoulder+ray*advance+bend.normalized*radius;
                elbow=Vector3.Lerp(elbow,bent,lockIn);
                Vector3 fore=(palm-elbow).normalized;

                // Roll about the rail instead of tilting the shaft through the fingers, allowing natural lateral wrist
                // roll while preventing flipping completely underneath the rail into the hull.
                Vector3 axis=heldAxis[index];
                Vector3 radial=heldRadial[index];
                Vector3 desired=Vector3.Cross(axis,fore);
                if(desired.sqrMagnitude>.04f)
                {
                    Vector3 dNorm=desired.normalized;
                    // Keep the knuckles on the exposed arc of the tube. Crossing
                    // the top of the shaft inverts the hand on the next turn.
                    Vector3 outer=Vector3.Cross(grip.normal,axis).normalized;
                    float tilt=Mathf.Atan2(Vector3.Dot(dNorm,grip.normal),Vector3.Dot(dNorm,outer))*Mathf.Rad2Deg;
                    // When the planted hand trails the turning torso, keep its
                    // elbow on that side instead of sweeping it under the chin.
                    float trailing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.54f,.94f,Vector3.Dot(back,outer)));
                    tilt=Mathf.Lerp(Mathf.Clamp(tilt,-49,69),-30,closeIn*trailing);
                    // A side glance can start mid-pull, before the shoulders have
                    // caught up. Roll the loaded hand over the tube as the gaze
                    // crosses it, so the elbow folds underneath the sight line.
                    float crossing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.40f,.72f,Vector3.Dot(head.forward,outer)));
                    tilt=Mathf.Lerp(tilt,60,closeIn*crossing);
                    dNorm=Quaternion.AngleAxis(tilt,axis)*outer;
                    float roll=Vector3.SignedAngle(radial,dNorm,axis);
                    float limit=lockIn*Mathf.Lerp(105,600+180*crossing,closeIn)*Mathf.Min(.05f,Time.deltaTime);
                    radial=Quaternion.AngleAxis(Mathf.Clamp(roll,-limit,limit),axis)*radial;
                    heldRadial[index]=radial.normalized;
                }
                // During mid-air reach (closeIn = 0), keep the glove coaxially aligned with the forearm
                // so the pressurized wrist cylinder never bends 80° out of the disconnect ring; converge
                // smoothly into the exact RailPose while still ~50mm clear of the tube (closeIn = 0 -> 0.58)
                // so the calibrated open thumb-index web clears the rail during final seating.
                Quaternion railRot=RailPose(radial,axis,sign);
                Quaternion reachRot=Quaternion.FromToRotation(railRot*Vector3.up,fore)*railRot;
                float poseBlend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.55f,closeIn));
                wrist.rotation=Quaternion.Slerp(wrist.rotation,Quaternion.Slerp(reachRot,railRot,poseBlend),lockIn);
                palm=Vector3.Lerp(palm,RailPalm(grip.point,radial,axis,standOff[index]),lockIn);
                if(lockIn<1)
                {
                    var offset=Vector3.ProjectOnPlane(palm-grip.point,axis);
                    float heightAbove=Vector3.Dot(offset,grip.normal);
                    float across=(offset-grip.normal*heightAbove).magnitude;
                    const float clearance=.162f;
                    if(across<clearance)
                    {
                        float arc=Mathf.Sqrt(clearance*clearance-across*across);
                        palm+=grip.normal*Mathf.Max(0,arc-heightAbove);
                    }
                }
                wrist.position=palm-wrist.up*PalmLength;
                end=wrist.position-wrist.up*cuff;

                // Re-solve exact two-bone triangle directly on (shoulder, elbow, end) so upper arm length stays rigid.
                // Only blend toward the wrist axis once closing onto the rail (closeIn > 0) so mid-air reach never hikes the elbow up.
                Vector3 endSpan=end-shoulder;
                float endDist=Mathf.Max(.05f,endSpan.magnitude);
                Vector3 endDir=endSpan/endDist;
                if(endDist>a+b-.015f)
                {
                    shoulder+=endDir*Mathf.Min(.070f,endDist-(a+b-.015f));
                    endSpan=end-shoulder;
                    endDist=Mathf.Max(.05f,endSpan.magnitude);
                    endDir=endSpan/endDist;
                }
                float endAlong=Mathf.Clamp((a*a-b*b+endDist*endDist)/(2f*endDist),.04f,a-.01f);
                float endRad=Mathf.Sqrt(Mathf.Max(.0004f,a*a-endAlong*endAlong));
                Vector3 polePlane=Vector3.ProjectOnPlane(naturalPole,endDir);
                Vector3 wristPlane=Vector3.ProjectOnPlane(-wrist.up,endDir);
                Vector3 elbowDir=polePlane.sqrMagnitude>.0004f?polePlane.normalized:bend.normalized;
                if(closeIn>.001f && wristPlane.sqrMagnitude>.0004f)
                {
                    Vector3 combined=elbowDir*Mathf.Lerp(1f,.58f,closeIn)+wristPlane.normalized*(.62f*closeIn);
                    if(combined.sqrMagnitude>.001f && Vector3.Dot(combined,side)>-.10f)
                        elbowDir=combined.normalized;
                }
                Vector3 rigidElbow=shoulder+endDir*endAlong+elbowDir*endRad;
                elbow=Vector3.Lerp(elbow,rigidElbow,lockIn);

                // Safety floor for latched wrist bend (< 18°), gated by closeIn so reach never forces a skyward hairpin bend.
                float bendAngle=Vector3.Angle(end-elbow,wrist.up);
                if(closeIn>.001f && bendAngle>17.8f)
                {
                    Vector3 clampedArm=Vector3.RotateTowards(wrist.up,(end-elbow).normalized,17.8f*Mathf.Deg2Rad,0);
                    Vector3 safeElbow=end-clampedArm*b;
                    Vector3 finalElbow=Vector3.Lerp(elbow,safeElbow,lockIn*closeIn);
                    Vector3 humerus=finalElbow-shoulder;
                    float hLen=humerus.magnitude;
                    if(hLen>.01f && Mathf.Abs(hLen-a)>.015f)
                    {
                        Vector3 idealShoulder=finalElbow-(humerus/hLen)*a;
                        shoulder+=Vector3.ClampMagnitude(idealShoulder-shoulder,.065f);
                    }
                    elbow=finalElbow;
                }

                if(Lead==sign)
                {
                    WristBend=Vector3.Angle(end-elbow,wrist.up);
                    ElbowReach=Vector3.Distance(shoulder,end);
                    Palm=wrist.position+wrist.up*PalmLength;
                    var tube=Vector3.ProjectOnPlane(Palm-grip.point,grip.tangent);
                    ContactError=Mathf.Abs(tube.magnitude-PalmDepth);
                }
            }

            // Universal wrist-socket seating guard for synthetic desktop hands:
            // keeps the glove collar coaxially seated inside the forearm disconnect ring during reach,
            // release, cast-off, ladder climb and free float (never touches tracked VR controllers or final rail seating).
            bool pc=desk && desk.IsDesktopPreviewActive;
            bool synthetic=(pc || OrbitTraverse.HasControl) && !(pc && index==1 && desk.HeldProp) && !(pc && index==0 && desk.WristUp);
            bool seatingRail=lockIn>.95f && standOff[index]<.065f;
            if(synthetic && !seatingRail)
            {
                Vector3 fAxis=(end-elbow).normalized;
                float maxWrist=suit.IsSuitWorn?12f:18f;
                if(Vector3.Angle(fAxis,wrist.up)>maxWrist)
                {
                    Vector3 palmHold=wrist.position+wrist.up*PalmLength;
                    Vector3 clampedUp=Vector3.RotateTowards(fAxis,wrist.up,maxWrist*Mathf.Deg2Rad,0);
                    wrist.rotation=Quaternion.FromToRotation(wrist.up,clampedUp)*wrist.rotation;
                    wrist.position=palmHold-wrist.up*PalmLength;
                    end=wrist.position-wrist.up*cuff;
                    Vector3 newSpan=end-shoulder;
                    float newDist=Mathf.Max(.05f,newSpan.magnitude);
                    Vector3 newDir=newSpan/newDist;
                    float newAlong=Mathf.Clamp((a*a-b*b+newDist*newDist)/(2f*newDist),.04f,a-.01f);
                    float newRad=Mathf.Sqrt(Mathf.Max(.0004f,a*a-newAlong*newAlong));
                    Vector3 hint=Vector3.ProjectOnPlane(elbow-shoulder,newDir);
                    if(hint.sqrMagnitude<.0004f) hint=pole;
                    if(hint.sqrMagnitude>.0004f) elbow=shoulder+newDir*newAlong+hint.normalized*newRad;
                    if(Lead==sign && lockIn>0)
                    {
                        WristBend=Vector3.Angle(end-elbow,wrist.up);
                        ElbowReach=Vector3.Distance(shoulder,end);
                    }
                }
            }

            // Looking almost vertically up at a docking control can place a resting desktop
            // wrist beyond the combined sleeve length. Distribute extension across BOTH links
            // before Link clamps the meshes. Never move a tracked hand or the rail contact.
            if(synthetic && suit.IsSuitWorn && lockIn<=0 && grip.weight<=0)
            {
                for(int attempt=0;attempt<=3;attempt++)
                {
                    Vector3 span=end-shoulder;
                    float reach=span.magnitude;
                    if(reach<=.001f) break;
                    var ray=span/reach;
                    float extension=Mathf.Clamp(reach/(a+b-.014f),1f,1.135f);
                    reach=Mathf.Clamp(reach,a-b+.005f,(a+b-.006f)*extension);
                    end=shoulder+ray*reach;
                    float advance=(extension*extension*(a*a-b*b)+reach*reach)/(2*reach);
                    var plane=Vector3.ProjectOnPlane(elbow-shoulder,ray);
                    if(plane.sqrMagnitude<.00001f) plane=Vector3.ProjectOnPlane(down*.88f+side*.68f,ray);
                    elbow=shoulder+ray*advance+plane.normalized*Mathf.Sqrt(Mathf.Max(0,a*a*extension*extension-advance*advance));
                    var axis=(end-elbow).normalized;
                    var seated=Vector3.RotateTowards(axis,wrist.up,12f*Mathf.Deg2Rad,0);
                    wrist.rotation=Quaternion.FromToRotation(wrist.up,seated)*wrist.rotation;
                    wrist.position=end+wrist.up*cuff;
                    if(attempt==3 || !air || !air.IsOutside) break;
                    var push=ClearPost(wrist,index);
                    if(push.sqrMagnitude<1e-8f) break;
                    end+=push;
                }
            }

            bool onLadder=air && !air.IsOutside && grip.weight>0;
            if(synthetic && suit.IsSuitWorn && (onLadder || strokeForward.sqrMagnitude>.5f && (lockIn>0 || grip.weight>0)))
            {
                SeatRailElbow(ref shoulder,ref elbow,ref end,wrist,seatingRail || onLadder,a,b);
                if(Lead==sign && !onLadder)
                {
                    WristBend=Vector3.Angle(end-elbow,wrist.up);
                    ElbowReach=Vector3.Distance(shoulder,end);
                    Palm=wrist.position+wrist.up*PalmLength;
                    ContactError=Mathf.Abs(Vector3.ProjectOnPlane(Palm-grip.point,grip.tangent).magnitude-PalmDepth);
                }
            }

            if(synthetic && suit.IsSuitWorn && air && air.IsOutside && !Boarding)
            {
                ClearExteriorArm(sign,wrist,seatingRail,cuff,a,b,ref shoulder,ref elbow,ref end);
                if(Lead==sign && seatingRail)
                {
                    WristBend=Vector3.Angle(end-elbow,wrist.up);
                    Palm=wrist.position+wrist.up*PalmLength;
                    ContactError=Mathf.Abs(Vector3.ProjectOnPlane(Palm-grip.point,grip.tangent).magnitude-PalmDepth);
                }
            }

            // Continuous parallel-transported elbow twist frame shared by upper arm & forearm:
            // eliminates the 180° shoulder gimbal flip and the 90° bend-plane projection singularity at the elbow.
            Vector3 uDir=(elbow-shoulder).normalized;
            Vector3 fDir=(end-elbow).normalized;
            Vector3 bendIn=Vector3.ProjectOnPlane(fDir,uDir);
            Vector3 safeRef=(forward*.70f-side*.65f-down*.30f).normalized;
            float bendWeight=Mathf.SmoothStep(.05f,.26f,bendIn.magnitude);
            Vector3 upperFront=Vector3.Slerp(safeRef,bendIn.sqrMagnitude>.0001f?bendIn.normalized:safeRef,bendWeight);
            upperFront=Vector3.ProjectOnPlane(upperFront,uDir);
            if(upperFront.sqrMagnitude<.0001f) upperFront=Vector3.ProjectOnPlane(safeRef,uDir);
            upperFront=upperFront.sqrMagnitude>.0001f?upperFront.normalized:side;
            Vector3 foreFront=(Quaternion.FromToRotation(uDir,fDir)*upperFront).normalized;

            Link(set.upper[index],shoulder,elbow,upperFront,a,true);
            Link(set.fore[index],elbow,end,foreFront,b,true);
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
            bool sleeves=Application.platform!=RuntimePlatform.Android && wake && wake.Opening && wake.HandsVisible;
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
                // Keep anatomical collarbone/shoulder height below chin & behind visor during prone EVA climb
                neck=Vector3.Lerp(neck,pos-radialUp*(.145f+breath)-heading*(.115f+.065f*sight),lean);
            }
            if(Boarding) neck+=baseRotation*Vector3.forward*.080f;
            set.jacket.SetPositionAndRotation(neck,rotation);
            if(suited && suit.UsesSuitHarness && suit.TetherPlayerAttach)
            {
                if(tetherHookTip)
                    suit.TetherPlayerAttach.SetPositionAndRotation(tetherHookTip.position,tetherHookTip.rotation);
                else
                    suit.TetherPlayerAttach.SetPositionAndRotation(neck+down*.435f+right*.153f+forward*.119f,rotation);
            }
            Vector3 hips=neck+down*.526f+forward*(.027f+dip*.067f);
            var bootFrame=Quaternion.LookRotation(Vector3.back,Vector3.up);
            if(restraint>0)
            {
                var centered=ride.ArmRideAnchor.position+new Vector3(0,.777f,.094f);
                hips=Vector3.Lerp(hips,centered,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.97f,restraint)));
            }
            bool showArms=Application.platform!=RuntimePlatform.Android || OrbitTraverse.HasControl;
            for(int i=0;i<2;i++)
            {
                int sign=i==0?-1:1;
                Vector3 side=right*sign;
                if(set.upper[i].gameObject.activeSelf!=showArms) set.upper[i].gameObject.SetActive(showArms);
                if(set.fore[i].gameObject.activeSelf!=showArms) set.fore[i].gameObject.SetActive(showArms);
                if(showArms)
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
