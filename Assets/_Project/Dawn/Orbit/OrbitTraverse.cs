using System;
using System.Collections;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using UnityEngine;
using UnityEngine.XR;

namespace SpaceStationVR.Dawn
{
    // Assisted translation is for ray selections. Near-field tracked grabs continue
    // to use the displacement of the player's real hand in EVASpaceLocomotion.
    public sealed class OrbitTraverse : MonoBehaviour
    {
        public static OrbitTraverse Current {get;private set;}
        public static bool HasControl=>Current && (Current.Moving || Current.Ascending);
        public bool Moving {get;private set;}
        public bool Ascending {get;private set;}
        public int Seats {get;private set;}
        public int Steps {get;private set;}
        public int ReturnSteps {get;private set;}
        public bool Descending {get;private set;}
        public float Speed {get;private set;}
        public float Peak {get;private set;}
        public int LastHand {get;private set;}
        public bool Latched {get;private set;}
        OrbitCrew crew;
        Transform eye,rig;
        EVAAirlockSequence air;
        EVASpaceLocomotion loco;
        StationMicroGravityPlayer motor;
        EVARoboticArmRide ride;
        EVAStage4Controller stations;
        Transform dockRail;
        public bool NearDockRail => dockRail && air && air.IsOutside && stations && !stations.ArmLocked &&
            (eye.position-dockRailPoint).sqrMagnitude<.81f*.81f;
        public bool AtDockPanel => stations && !stations.ArmLocked && stations.ArmDockControl &&
            (eye.position-stations.ArmDockControl.position).sqrMagnitude<1.15f*1.15f;
        Vector3 dockRailPoint;
        EVAAudioAtmosphere sound;
        EVAScreenFader fade;
        int lead=-1;
        EVADesktopPreviewController desk;
        EVASafetyTether tether;
        Vector3 departure;
        float feedbackEnd;
        public string Advice=>Time.time<feedbackEnd?notice:null;
        string notice;
        public bool Releasing {get;private set;}
        public int Rejections {get;private set;}
        public const float AssistedReach=3.15f;
        static bool IsVR => Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive;
        Coroutine travel;
        StationInteriorHandrail inside;
        Transform anchor;
        float catchTime;
        Vector3 restEye,pivot,axis,outward;
        public void Install(Transform origin,Transform cam)
        {
            Current=this;rig=origin;eye=cam;
            crew=origin.GetComponent<OrbitCrew>();
            motor=FindObjectOfType<StationMicroGravityPlayer>();
            air=FindObjectOfType<EVAAirlockSequence>();
            loco=FindObjectOfType<EVASpaceLocomotion>();
            ride=FindObjectOfType<EVARoboticArmRide>();
            desk=FindObjectOfType<EVADesktopPreviewController>();
            tether=FindObjectOfType<EVASafetyTether>();
            sound=FindObjectOfType<EVAAudioAtmosphere>();
            fade=FindObjectOfType<EVAScreenFader>();
            if(air) air.AirlockStateChanged+=Changed;
            var m=StarPatrol.UI.StationMissionManager.Instance;
            if(m) m.OnMissionResetEvent.AddListener(Cancel);
        }
        void Changed(EVAAirlockState state)
        {
            Cancel();
            if(state==EVAAirlockState.OutsideEVA)
            {
                lead=-1; Seats=Rejections=ReturnSteps=0;
                stations=FindObjectOfType<EVAStage4Controller>();
                var rail=GameObject.Find("EVA_Handrail_08")?.GetComponent<EVAHandrail>();
                dockRail=rail?rail.transform:null;
                if(rail) Contact(rail,out dockRailPoint,out _,out _);
            }
        }
        void OnDisable()
        {
            Cancel();
            if(air) air.AirlockStateChanged-=Changed;
            var m=StarPatrol.UI.StationMissionManager.Instance;
            if(m) m.OnMissionResetEvent.RemoveListener(Cancel);
            if(Current==this) Current=null;
        }
        public void Cancel()
        {
            if(travel!=null) StopCoroutine(travel);
            if((Moving || Ascending) && fade) fade.SetVignetteTarget(0);
            travel=null; inside=null; anchor=null;
            Latched=Moving=Ascending=Descending=Releasing=false;
            feedbackEnd=0;
            if(crew) crew.ResetGrip();
            Speed=0;
        }
        static float Ease(float u)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(u));
        static Vector3 LongSide(Transform t,Bounds bounds)
        {
            var d=Vector3.Scale(bounds.size,t.lossyScale);
            return t.TransformDirection(d.x>d.y && d.x>d.z?Vector3.right:d.y>d.z?Vector3.up:Vector3.forward).normalized;
        }
        public static void Contact(EVAHandrail rail,out Vector3 center,out Vector3 along,out Vector3 normal)
        {
            var t=rail.transform;
            var mf=rail.GetComponent<MeshFilter>();
            // Dawn equipment is clipped to the centre of the actual moving rail.
            Transform grip=null;
            foreach(Transform child in t) if(child.name.StartsWith("EVA_GripBand_",StringComparison.Ordinal)) {grip=child;break;}
            if(grip && grip.TryGetComponent<MeshFilter>(out var cover) && cover.sharedMesh)
            {
                center=grip.TransformPoint(cover.sharedMesh.bounds.center);
                along=LongSide(grip,cover.sharedMesh.bounds);
            }
            else if(mf && mf.sharedMesh)
            {
                center=t.TransformPoint(mf.sharedMesh.bounds.center);
                along=LongSide(t,mf.sharedMesh.bounds);
                center+=(new Vector3(center.x,center.y,0)).normalized*.048f;
            }
            else{center=t.position;along=t.forward;}
            normal=Vector3.ProjectOnPlane(new Vector3(center.x,center.y,0),along).normalized;
            if(normal.sqrMagnitude<.12f) normal=new Vector3(center.x,center.y,0).normalized;
        }

        public void Notify(string reason)
        {
            notice=reason;
            feedbackEnd=Time.time+2.25f;
        }
        bool Deny(string reason)
        {
            Rejections++;
            Notify(reason);
            return false;
        }
        // Used by both the optional visor route and actual ray selection.
        // A suggested handhold must respect the same radius, hull and tether.
        internal string ReachIssue(Vector3 target)
        {
            Vector3 a=eye.position;
            if((target-a).sqrMagnitude>AssistedReach*AssistedReach)
                return "扶手较远，请先靠近下一段";
            if(a.x*target.x+a.y*target.y<=0)
                return "扶手在舱体背面，请先绕行";
            for(int i=1;i<16;i++)
            {
                Vector3 sample=Vector3.Lerp(a,target,i/16f);
                if(new Vector2(sample.x,sample.y).magnitude<EVASpaceLocomotion.HullEnvelope(sample.z)-.008f)
                    return "舱体挡住了扶手，请从外侧靠近";
            }
            if(tether && !tether.CanReach(target,.45f))
                return "接近系绳极限，请先收绳";
            return null;
        }

        public bool Pull(EVAHandrail rail)
        {
            if(!rail || !air || !air.IsOutside || air.ChoosingReturn || air.ReturningToPort ||
                !loco || !crew || OrbitMenu.Blocked || Ascending) return false;
            if(rail.Role!=EVAHandrailRole.ExteriorHandrail || Moving || Releasing || loco.IsClimbing || tether && tether.IsReeling) return false;
            if(Latched && anchor==rail.transform) return PushOff();
            Contact(rail,out var target,out var tangent,out var radial);
            var issue=ReachIssue(target);
            if(issue!=null) return Deny(issue);
            if(ride && ride.IsRiding) return Deny("脚限位器已锁止，请先结束巡游");
            if(loco.IsJetpackEnabled) loco.SetJetpackEnabled(false);
            loco.SettleAtRail();
            bool castingOff=Latched;
            var prior=pivot; var priorAxis=axis; var priorNormal=outward;
            if(!castingOff) Cancel();
            anchor=rail.transform;
            pivot=target;axis=tangent;outward=radial;
            lead=-lead;
            LastHand=lead;
            travel=StartCoroutine(Traverse(castingOff,prior,priorAxis,priorNormal));
            return true;
        }

        IEnumerator Traverse(bool passing, Vector3 prior, Vector3 priorAxis, Vector3 priorNormal)
        {
            Moving=true;Latched=false;Peak=0;feedbackEnd=0;
            bool tracked=XRSettings.isDeviceActive;
            if(fade) fade.SetVignetteTarget(tracked?.30f:.06f);
            if(desk) desk.BeginGloveView();
            Vector3 from=eye.position-pivot;
            Vector3 aft=Vector3.ProjectOnPlane(from,outward);
            if(aft.sqrMagnitude<.01f) aft=-Vector3.ProjectOnPlane(eye.forward,outward);
            if(aft.sqrMagnitude<.01f) aft=axis;
            aft.Normalize();
            Vector3 begin=rig.position;
            var offset=eye.position-rig.position;
            // Shift the shoulder above the rail. Stop with the hand still in front of
            // the pressure shell, leaving a tangent for the next push.
            Vector3 side=Vector3.Cross(outward,-aft).normalized*lead;
            crew.SetStroke(-aft);
            Vector3 before=pivot+outward*.449f+aft*.294f-side*.193f-offset;
            var end=pivot+outward*.448f+aft*.063f-side*.169f-offset;
            // Crest the flared collar using the sloping handrail. Carry the
            // head beyond the high end before attempting the next axial rail.
            bool crest=outward.z>.5f && aft.z>.25f;
            if(crest)
            {
                before=pivot+outward*.405f+aft*.198f-side*.18f-offset;
                end=pivot+outward*.493f-aft*.371f-side*.145f-offset;
            }
            departure=(-aft+outward*.073f).normalized;
            var a=eye.position;
            var b=before+offset;
            float clearance=0;
            for(int j=1;j<20;j++)
            {
                float u=j*.05f;
                var p=Vector3.Lerp(a,b,u);
                float gap=EVASpaceLocomotion.HullEnvelope(p.z)+.276f-new Vector2(p.x,p.y).magnitude;
                clearance=Mathf.Max(clearance,gap/(4*u*(1-u)));
            }
            var lift=new Vector3(a.x+b.x,a.y+b.y,0).normalized*clearance;
            float duration=Mathf.Max(.53f,(Vector3.Distance(begin,before)+lift.magnitude*2)*1.71f);
            float time=0;
            while(time<duration)
            {
                float dt=Mathf.Min(Time.deltaTime,.04f);
                time+=dt;
                float t=Ease(time/duration);
                Travel(Vector3.Lerp(begin,before,t)+lift*(4*t*(1-t)),dt);
                var look=pivot-eye.position;
                if(desk) desk.FrameGlove(look-aft*.086f-side*.159f,dt);
                float reach=Ease((1.01f-look.magnitude)/.35f);
                if(passing)
                {
                    float extend=1-Ease((time-.16f)/.42f);
                    crew.TargetHand(-lead,prior,priorAxis,priorNormal,extend,1-Ease((time-.07f)/.15f));
                }
                crew.Grasp(lead,pivot,axis,outward,reach*Ease(time/.36f),0);
                yield return null;
            }
            time=0;
            sound?.PlayBoneConductionTap(null,.41f,.10f);
            while(time<.215f)
            {
                time+=Time.deltaTime;
                crew.Grasp(lead,pivot,axis,outward,1,Ease(time/.15f));
                yield return null;
            }
            Latched=true;
            Seats++;
            time=0;
            float stroke=crest?1.10f:.856f;
            while(time<stroke)
            {
                float dt=Mathf.Min(Time.deltaTime,.04f);
                time+=dt;
                float v=Ease(time/stroke);
                Travel(Vector3.Lerp(before,end,v)+outward*(.023f*Mathf.Sin(v*Mathf.PI)),dt);
                if(desk) desk.FrameGlove(pivot-eye.position-aft*(crest?.36f:.155f)-side*.147f,dt);
                crew.Grasp(lead,pivot,axis,outward,1,1);
                yield return null;
            }
            if(fade) fade.SetVignetteTarget(0);
            restEye=eye.position;
            Speed=0; Moving=false;travel=null;
        }

        // A short assisted hand-over from the last axial rail. Alignment and
        // locking still require the actual instrument and its normal dwell time.
        public void ApproachDock()
        {
            if(!air || !air.IsOutside || air.ChoosingReturn || air.ReturningToPort || Moving ||
                Releasing || Ascending || OrbitMenu.Blocked || !loco || loco.IsClimbing ||
                tether && tether.IsReeling || ride && ride.IsRiding) return;
            if(stations && stations.ArmLocked){Notify(IsVR?"脚限位器已锁止，点面板或抬腕可巡游":"脚限位器已锁止，按 R 可巡游");return;}
            if(AtDockPanel && !NearDockRail){Notify(IsVR?"扣扳机点「停靠锁止」，保持对齐 1 秒":"左键点「停靠锁止」，保持对齐 1 秒");return;}
            if(!NearDockRail || !stations.ArmDockControl){Notify(IsVR?"先靠近 08 号金杆，再瞄准机械臂面板停靠":"先靠近 08 号金杆，再左键点机械臂面板停靠（或按 F）");return;}
            // Stand off below the sloped face, inside the existing alignment gate.
            Vector3 goal=stations.ArmDockControl.position+new Vector3(-.044f,-.788f,-.120f);
            if(Vector3.Distance(goal,eye.position)>1.9f) {Notify("请先抓稳 08 号杆");return;}
            if(tether && !tether.CanReach(goal,.06f)){Notify(IsVR?"系绳余量不足，抬腕点收绳":"系绳余量不足，按 B 收绳");return;}
            if(loco.IsJetpackEnabled) loco.SetJetpackEnabled(false);
            loco.SettleAtRail();
            travel=StartCoroutine(HandOver(goal));
        }

        IEnumerator HandOver(Vector3 goal)
        {
            Moving=true;
            bool held=Latched;
            Latched=false;
            if(desk) desk.BeginGloveView();
            Vector3 start=eye.position;
            float duration=Mathf.Max(1.45f,Vector3.Distance(start,goal)*2.1f);
            float t=0;
            while(t<duration)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                t+=dt;
                if(held && t<.36f)
                    crew.Grasp(lead,pivot,axis,outward,1-Ease(t/.35f),1-Ease(t/.14f));
                else if(anchor){crew.ResetGrip();anchor=null;}
                var next=Vector3.Lerp(start,goal,Ease(t/duration));
                Travel(rig.position+(next-eye.position),dt);
                if(desk) desk.FrameGlove(stations.ArmDockControl.position-eye.position,dt);
                yield return null;
            }
            // Approaching from the other hand can require a larger turn. Allow
            // the existing speed-limited framing to finish, respecting manual look.
            Speed=0;
            for(float settle=0;desk && settle<.55f && Vector3.Angle(eye.forward,stations.ArmDockControl.position-eye.position)>5f;)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                settle+=dt;
                desk.FrameGlove(stations.ArmDockControl.position-eye.position,dt);
                yield return null;
            }
            anchor=null; crew.ResetGrip(); Moving=false; travel=null;
            Notify(IsVR?"扣扳机点「停靠锁止」，保持对齐 1 秒":"左键点「停靠锁止」，保持对齐 1 秒");
        }

        // The brake also works during an assisted reach or dock transfer.
        // If the fingers are already seated, stop without dropping that hold.
        public void Brake()
        {
            if(!Moving || Ascending) return;
            if(!Latched) Cancel();
            else
            {
                if(travel!=null) StopCoroutine(travel);
                travel=null;
                Moving=false;
                Speed=0;
                restEye=eye.position;
                if(fade) fade.SetVignetteTarget(0);
            }
            loco.SettleAtRail();
            Notify(Latched?"已制动，保持抓握":"已制动，可重新选择扶手");
        }

        public bool PushOff()
        {
            if(!Latched || Moving || Releasing || !loco || OrbitMenu.Blocked) return false;
            Release(true);
            return true;
        }
        public void Release(bool impulse)
        {
            if(!Latched || Moving || Releasing) return;
            Releasing=true; Latched=false;
            if(impulse)
            {
                loco.ReleaseWith(departure*.72f);
                FindObjectOfType<OrbitFinder>()?.ExplainPush();
            }
            travel=StartCoroutine(Withdraw());
        }
        IEnumerator Withdraw()
        {
            float t=0;
            while(t<.35f)
            {
                t+=Time.deltaTime;
                crew.Grasp(lead,pivot,axis,outward,1-Ease((t-.08f)/.27f),1-Ease(t/.124f));
                yield return null;
            }
            travel=null; anchor=null; Releasing=false; crew.ResetGrip();
        }
        void Travel(Vector3 next,float dt)
        {
            if(dt<.0001f) return;
            Speed=Vector3.Distance(next,rig.position)/dt;
            Peak=Mathf.Max(Peak,Speed);
            if(Ascending) rig.position=next;
            else loco.MoveClear(next-rig.position);
        }

        public void CabinGrip(StationInteriorHandrail rail)
        {
            if(!rail || !motor || !crew || Ascending) return;
            Cancel();
            inside=rail;
            lead=-lead;
            var col=rail.ContactCollider;
            pivot=col?col.ClosestPoint(eye.position):rail.transform.position;
            var size=col?col.bounds.size:Vector3.zero;
            axis=size.z>size.x && size.z>size.y?Vector3.forward:size.x>size.y?Vector3.right:Vector3.up;
            outward=Vector3.ProjectOnPlane(eye.position-pivot,axis).normalized;
            catchTime=Time.time;
        }

        void Update()
        {
            if(!crew || Moving || Ascending || OrbitMenu.Blocked) return;
            if(inside)
            {
                if(!motor || (!motor.IsGliding && !motor.IsAnchoredToHandrail)){Cancel();return;}
                float extent=Vector3.Distance(pivot,eye.position);
                float r=Ease((Time.time-catchTime)*3)*Ease((.987f-extent)/.37f);
                crew.Grasp(lead,pivot,axis,outward,r,Ease((r-.76f)*4.2f));
            }
            if(!anchor || !Latched) return;
            if(!air || !air.IsOutside || !anchor.gameObject.activeInHierarchy || loco.IsJetpackEnabled ||
                loco.IsClimbing || (ride && ride.IsRiding)) {Cancel();return;}
            float gap=Vector3.Distance(eye.position,restEye);
            float turn=Vector3.Angle(eye.forward,pivot-eye.position);
            float retreat=Mathf.Max(Mathf.InverseLerp(.016f,.23f,gap),Mathf.InverseLerp(80,125,turn));
            if(retreat>=1){Cancel();return;}
            crew.Grasp(lead,pivot,axis,outward,1-Ease(retreat),1-Ease(retreat*2.8f));
        }

        // Rotate the XR rig horizontally around the current eye so scripted climbs
        // face the ladder without tilting pitch/roll or shifting room-scale eye position.
        void TurnToward(Vector3 worldTarget, float maxDegPerSec, float dt)
        {
            if (!rig || !eye || dt <= 0f) return;
            Vector3 to = worldTarget - eye.position;
            to.y = 0f;
            Vector3 fwd = eye.forward;
            fwd.y = 0f;
            if (to.sqrMagnitude < 1e-4f || fwd.sqrMagnitude < 1e-4f) return;
            float delta = Vector3.SignedAngle(fwd.normalized, to.normalized, Vector3.up);
            if (Mathf.Abs(delta) < 0.5f) return;
            float step = Mathf.Clamp(delta, -maxDegPerSec * dt, maxDegPerSec * dt);
            rig.RotateAround(eye.position, Vector3.up, step);
        }

        // Called while the view is black and both hatches are open. Place the
        // eyes at the final outbound rung, retaining the user's actual XR height.
        public void SeatForReturn()
        {
            if(!crew || !eye || !rig) return;
            Cancel();
            Ascending=Descending=true;
            ReturnSteps=0;
            if(motor) motor.Brake();
#if UNITY_ANDROID || UNITY_EDITOR
            if(rig.TryGetComponent<NeoControllerInput>(out var neo)) neo.ResetPitch();
#endif
            rig.position+=new Vector3(.029f,1.38f,8.613f)-eye.position;
            if(IsVR && !(desk && desk.IsDesktopPreviewActive))
                TurnToward(OrbitAirlock.Rung(0),3600f,1f);
            if(desk)
            {
                desk.ResetViewForShift();
                desk.BeginGloveView();
            }
            crew.Board(true);
            crew.Grasp(1,OrbitAirlock.Rung(0,1),Vector3.right,Vector3.forward,1,1);
        }

        public IEnumerator Descend(Vector3 berth)
        {
            if(!Descending) yield break;
            if(fade) fade.SetVignetteTarget(XRSettings.isDeviceActive?.30f:.08f);
            var offset=eye.position-rig.position;
            yield return LadderStroke(true,offset);
            // Continue down and clear of the treads before closing the hatch.
            Vector3 from=rig.position;
            float duration=Mathf.Max(.65f,(berth-from).magnitude*1.50f);
            for(float t=0;t<duration;)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                t+=dt;
                Travel(Vector3.Lerp(from,berth,Ease(t/duration)),dt);
                if(desk) desk.FrameGlove(Vector3.back+Vector3.up*(.36f*(1-Ease(t/duration))),dt);
                yield return null;
            }
            Cancel();
        }

        // Final hand-over-hand move from the airlock to the lip of the open hatch.
        // In VR, smoothly align horizontal yaw toward the ladder so the player watches the climb.
        public IEnumerator Climb()
        {
            if(!crew || !eye || !rig) yield break;
            Cancel();
            if(motor) motor.Brake();
#if UNITY_ANDROID || UNITY_EDITOR
            if(rig.TryGetComponent<NeoControllerInput>(out var neo)) neo.ResetPitch();
#endif
            Ascending=true;Steps=0;Peak=0;
            bool deskActive=desk && desk.IsDesktopPreviewActive;
            if(desk) desk.BeginGloveView();
            crew.Board(true);
            if(fade) fade.SetVignetteTarget(XRSettings.isDeviceActive?.34f:.11f);
            Vector3 startEye=eye.position;
            Vector3 footEye=new Vector3(0,.872f,8.404f);
            float t=0;
            float approach=Mathf.Max(IsVR && !deskActive?.68f:.54f,Vector3.Distance(startEye,footEye)*1.65f);
            while(t<approach)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                t+=dt;
                if(IsVR && !deskActive) TurnToward(OrbitAirlock.Rung(2),280f,dt);
                Vector3 goalEye=Vector3.Lerp(startEye,footEye,Ease(t/approach));
                Travel(rig.position+(goalEye-eye.position),dt);
                if(deskActive) desk.FrameGlove(OrbitAirlock.Rung(2)-eye.position,dt);
                yield return null;
            }
            if(IsVR && !deskActive) TurnToward(OrbitAirlock.Rung(2),280f,0.12f);
            var offset=eye.position-rig.position;
            yield return LadderStroke(false,offset);
            Speed=0;
            crew.ResetGrip();
            if(fade) fade.SetVignetteTarget(0);
            // Hold input until the fade has swapped the active space.
        }

        IEnumerator LadderStroke(bool returning,Vector3 offset)
        {
            for(int i=0;i<3;i++)
            {
                int side=(i%2==0?-1:1)*(returning?-1:1);
                int rung=returning?i:2-i;
                Vector3 contact=OrbitAirlock.Rung(rung,side);
                int level=returning?1-i:i;
                Vector3 next=new Vector3(-side*.029f,1.026f+level*.177f,8.459f+.077f*level)-offset;
                Vector3 start=rig.position;
                float t=0;
                bool tapped=false;
                while(t<.736f)
                {
                    float dt=Mathf.Min(.04f,Time.deltaTime); t+=dt;
                    if(!tapped && t>=.21f)
                    {
                        sound?.PlayBoneConductionTap(null,.34f,.08f);
                        tapped=true; if(returning) ReturnSteps++; else Steps++;
                    }
                    float advance=Ease((t-.208f)/.49f);
                    float withdraw=i<2?0:Ease((t-.575f)/.151f);
                    bool seated=returning && i==0;
                    float reach=(seated?1:Ease(t/.202f))*(1-withdraw);
                    float fist=(seated?1:Ease((t-.145f)/.112f))*(i<2?1:1-Ease((t-.53f)/.086f));
                    if(i>0)
                        crew.TargetHand(-side,OrbitAirlock.Rung(returning?i-1:3-i,-side),Vector3.right,Vector3.forward,
                            1-Ease((t-.231f)/.279f),1-Ease((t-.192f)/.141f));
                    crew.Grasp(side,contact,Vector3.right,Vector3.forward,reach,fist);
                    Travel(Vector3.Lerp(start,next,advance),dt);
                    if(desk) desk.FrameGlove(OrbitAirlock.Rung(rung)-eye.position+Vector3.up*(returning?-.074f:.032f),dt);
                    yield return null;
                }
            }

        }
    }
}
