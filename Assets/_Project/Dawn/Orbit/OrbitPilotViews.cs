#if UNITY_STANDALONE_WIN
using System.Collections;
using SpaceStationVR.EVA;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceStationVR.Dawn
{
    public sealed partial class OrbitPilot
    {
        // The additional cameras exist for a single readback in explicit desktop verification.
        // Never move Camera.main, the tracked rig, an actuator, or the simulation clock.
        void Engineer(string name,Vector3 position,Vector3 focus,float fov=58)
        {
            if(!Application.isBatchMode || !Has("-dual")) return;
            var shot=new GameObject("Orbit_InspectionCamera").AddComponent<Camera>();
            try
            {
                shot.enabled=false;
                shot.CopyFrom(cam);
                shot.enabled=false;
                shot.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
                shot.transform.SetPositionAndRotation(position,Quaternion.LookRotation(focus-position,Vector3.up));
                shot.fieldOfView=fov;
                shot.nearClipPlane=.025f;
                shot.stereoTargetEye=StereoTargetEyeMask.None;
                RenderStill(shot,"ext-"+name);
            }
            finally { Destroy(shot.gameObject); }
        }

        void CrewView(string name)
        {
            if(!Has("-dual")) return;
            var p=Eye.position;
            if(name=="raised")
            {
                Engineer(name,new Vector3(.04f,.61f,6.36f),p+Eye.forward*.36f-Vector3.up*.22f,70);
                Engineer("berth",new Vector3(-.03f,.72f,4.75f),p+Eye.forward*.36f-Vector3.up*.22f,68);
                return;
            }
            var focus=p+Eye.forward*.36f-Vector3.up*.24f;
            Engineer(name,p+Eye.right*1.20f+Vector3.up*.36f-Eye.forward*.19f,focus,62);
        }

        // Approximate the padded sleeve by its centreline and outer radii.
        // A negative margin means the aim ray enters that envelope.
        float SleeveMargin(Transform upper,Transform fore)
        {
            float margin=1;
            for(int k=0;k<=20;k++)
            {
                Vector3 p=(k<=10?Vector3.Lerp(upper.position,fore.position,k*.1f):
                    fore.TransformPoint(0,-.0245f*(k-10),0))-Eye.position;
                float distance=(p-Eye.forward*Mathf.Max(0,Vector3.Dot(p,Eye.forward))).magnitude;
                margin=Mathf.Min(margin,distance-(k<=10?.095f:.084f));
            }
            return margin;
        }

        IEnumerator InspectRailTurns(OrbitCrew actor,int rail)
        {
            int sign=actor.Lead, index=sign<0?0:1;
            var start=Eye.forward;
            var upper=actor.UpperArm(index);
            var fore=actor.Forearm(index);
            float worstGap=0, worstBend=0, minClear=1, maxFlex=0;
            float movingGap=0, movingBend=0;
            samplePose=()=>
            {
                float delta=Vector3.Distance(upper.TransformPoint(0,-.31f,0),fore.position);
                movingGap=Mathf.Max(movingGap,Mathf.Max(delta,actor.SleeveError(index)));
                movingBend=Mathf.Max(movingBend,actor.CuffBend(index));
            };
            foreach(int pitch in new[]{25,48,70})
            foreach(int yaw in new[]{0,30,50,70,90,115,140,165,180,-140,-90,-50,0})
            {
                var look=Quaternion.Euler(pitch,180+sign*yaw,0)*Vector3.forward;
                yield return Point(Eye.position+look);
                yield return new WaitForSecondsRealtime(.15f);
                float gap=Vector3.Distance(upper.TransformPoint(0,-.31f,0),fore.position);
                float bend=actor.CuffBend(index);
                float flex=Vector3.Angle(upper.up,fore.up);
                float clear=SleeveMargin(upper,fore);
                minClear=Mathf.Min(minClear,clear);
                worstGap=Mathf.Max(worstGap,Mathf.Max(gap,actor.SleeveError(index)));
                worstBend=Mathf.Max(worstBend,bend);
                maxFlex=Mathf.Max(maxFlex,flex);
                string id=$"turn{rail}_{pitch}_{yaw}";
                Log($"{id} clear={clear:F3} upperGap={gap:F3} cuff={actor.SleeveError(index):F3} flex={flex:F1} bend={bend:F1} S={upper.position-Eye.position:F3} E={fore.position-Eye.position:F3}");
                if((pitch==25 || pitch==48) && (yaw==50 || yaw==70 || Mathf.Abs(yaw)==90 || yaw==140) || pitch==70 && yaw==30)
                {
                    Snap(id);
                    if(pitch==25 && yaw==90) Engineer(id,Eye.position+new Vector3(-sign*.92f,.57f,-.60f),fore.position,60);
                }
            }
            samplePose=null;
            Log($"rail turns {rail} minClear={minClear:F3} gap={worstGap:F3} flex={maxFlex:F1} wrist={worstBend:F1} movingGap={movingGap:F4} movingBend={movingBend:F1}");
            Check(actor.Lead==sign && OrbitTraverse.Current.Latched && minClear>0 && worstGap<.001f &&
                movingGap<.001f && movingBend<22 && maxFlex<140,$"rail {rail} side views clear with connected sleeve and retained grip");
            yield return Point(Eye.position+start);
        }

        void InspectCuffs(string location)
        {
            if(!Has("-motionProbe")) return;
            var actor=FindObjectOfType<OrbitCrew>();
            for(int i=0;i<2;i++)
            {
                float gap=actor.SleeveError(i);
                float bend=actor.CuffBend(i);
                Check(gap<.001f && bend<12.1f,$"{location} wrist {i} sleeve gap {gap*1000:F2} mm bend {bend:F1} deg");
                var hand=actor.Wrist(i);
                var centre=hand.position-hand.up*.075f;
                Vector3 offset=location=="cargo" ? new Vector3(-.26f,.277f,i==0?-.19f:-.34f) :
                    Eye.right*(i==0?-.51f:.51f)-Eye.forward*.18f;
                Log($"{location} wrist {i} centre {centre:F3} axis {hand.up:F3}");
                Engineer(location+"-wrist"+i,centre+offset,centre,location=="cargo"?61:46);
            }
        }

        void InspectBreaker(string name)
        {
            if(!Has("-dual")) return;
            Engineer("contacts-"+name,new Vector3(.47f,-.04f,.62f),new Vector3(1.39f,.028f,.682f),42);
            if(name=="half" || name=="closed")
                Engineer("hand-"+name,new Vector3(.96f,.75f,.81f),new Vector3(.97f,-.39f,.36f),54);
        }

        void Corridor(string name)
        {
            Engineer("power-"+name,new Vector3(.04f,.16f,1.89f),new Vector3(.04f,.86f,-4.38f),74);
            if(name=="dark" || name=="lit" || name=="aft")
                Engineer("hab-"+name,new Vector3(-.08f,.09f,3.29f),new Vector3(0,.50f,8.6f),69);
        }

        IEnumerator ObserveSky(OrbitFinder finder)
        {
            var sky=FindObjectOfType<OrbitSky>();
            Check(sky && sky.Ready && sky.PolarTrack==(mission.Shift.Variant==1),"lunar data and ground track");
            if(failed) yield break;
            var prior=sky.Escort;
            var p=Eye.position;
            Engineer("moon",p,p+OrbitSky.Moon,.95f);
            Engineer("escort",p,p+prior,1.65f);
            Engineer("limb",p,p+new Vector3(-.23f,.18f,-1),22);
            var polar=new Vector3(-7,5,-12);
            Engineer("terminator",polar,polar+new Vector3(-1,-.085f,-.48f),40);
            Engineer("polar",polar,polar+new Vector3(-1,.09f,-.91f),45);
            if(Has("-dual"))
            {
                yield return Point(p+OrbitSky.Moon);
                yield return Await(()=>finder.ScopeOpen,1.3f,"lunar optics acquired by gaze");
                yield return null;
                Snap("lunar");
                yield return Point(new Vector3(0,.47f,-8.16f));
                yield return null;
                Check(!finder.ScopeOpen && (prior-sky.Escort).sqrMagnitude>1e-8f,"optic releases and companion moves");
            }
        }

        // Observe the real projected face, excluding its mounting post. A board cropped
        // by the viewport cannot pass by virtue of the missing area.
        void FrameMeter(Transform board,float width,float height)
        {
            var prev=Vector3.zero;
            bool visible=true;
            float area=0;
            for(int i=0;i<=4;i++)
            {
                var q=cam.WorldToViewportPoint(board.TransformPoint(
                    (i==1 || i==2?.5f:-.5f)*width,(i==2 || i==3?.5f:-.5f)*height,.018f));
                visible &= q.z>0 && q.x>0 && q.x<1 && q.y>0 && q.y<1;
                if(i!=0) area+=prev.x*q.y-prev.y*q.x;
                prev=q;
            }
            float percent=Mathf.Abs(area)*50;
            Check(visible && percent>=10 && percent<=18,
                $"view {board.name} projected {percent:F1}% entire {visible} eye {Eye.position:F3} face {board.position:F3}");
        }

        IEnumerator FreightTrial(EVAStage4Controller station)
        {
            var freight=station.Freight;
            var ride=FindObjectOfType<EVARoboticArmRide>();
            var arm=FindObjectOfType<OrbitTruss>();
            Check(freight && freight.enabled && !freight.Delivered && !freight.Busy && arm && arm.AtHome,"cargo training available");
            if(failed) yield break;
            var p=Eye.position;
            var home=ride.ArmRideAnchor.position;
            var plate=station.ArmTarget.position;
            var load=freight.Case;
            Vector3 rest=load.position, berth=freight.Receiver.position;
            Log($"cargo wrist {arm.WristHome:F3} elbow {arm.ElbowHome:F3} tip {arm.End.position:F3} case {rest:F3} berth {berth:F3} restraint {plate:F3} anchor {home:F3}");
            var bearing=Vector3.ProjectOnPlane(freight.Console.position-p,Vector3.up).normalized;
            yield return Point(p+Quaternion.AngleAxis(19.5f,Vector3.up)*bearing+Vector3.up*.088f);
            yield return new WaitForSecondsRealtime(.32f);
            CheckPanel(freight.Console,"RmsBoard");
            FrameMeter(freight.Console,.475f,.29f);
            Snap("cargo");
            if(Has("-profile2A")) yield return Sample("RMS");
            CrewView("cargo");
            InspectCuffs("cargo");
            Vector3 flank=new Vector3(1.12f,5.34f,-2.01f);
            Engineer("cradle",flank,rest,36);
            Engineer("freight-park",new Vector3(-1.2f,6.26f,-6.8f),new Vector3(2,4,-3.29f),55);
            bool linked=true,interlock=true;
            int samples=0;
            float reach=0,drift=0,travel=0,slip=0,peak=0,speed=0;
            var last=rest;
            var crew=FindObjectOfType<OrbitCrew>();
            var fingers=arm.End.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var surface=freight.Console.Find("Orbit_RmsBoard").GetComponent<MeshFilter>().sharedMesh.bounds;
            var mesh=new Mesh();
            int probes=0;
            float next=0,minHand=2,minFace=2,minSkin=2,minHelmet=2;
            var far=Vector3.zero;
            var near=Vector3.zero;
            bool probeHands=Has("-motionProbe");
            void SampleFingers()
            {
                if(!probeHands || Time.time<next || arm.Wrist.position.x>1.58f) return;
                next=Time.time+.032f;
                probes++;
                var left=crew.Wrist(0);
                var right=crew.Wrist(1);
                foreach(var f in fingers)
                {
                    if(!f.name.StartsWith("Arm_Jaw_")) continue;
                    f.BakeMesh(mesh);
                    var transformToWorld=f.transform.localToWorldMatrix;
                    foreach(var v in mesh.vertices)
                    {
                        Vector3 w=transformToWorld.MultiplyPoint3x4(v);
                        for(int i=0;i<2;i++)
                        {
                            var hand=i==0?left:right;
                            var dp=w-hand.position;
                            float clearance=(dp-hand.up*Mathf.Clamp(Vector3.Dot(dp,hand.up),0,.177f)).magnitude-.071f;
                            if(clearance<minHand) {minHand=clearance;near=w;far=hand.position;}
                        }
                        minHelmet=Mathf.Min(minHelmet,(w-p).magnitude-.161f);
                        minSkin=Mathf.Min(minSkin,new Vector2(w.x,w.y-.28f).magnitude-2.86f);
                        minFace=Mathf.Min(minFace,Mathf.Sqrt(surface.SqrDistance(freight.Console.InverseTransformPoint(w))));
                    }
                }
            }
            samplePose=()=>
            {
                samples++;
                SampleFingers();
                linked &= arm.Connected;
                interlock &= !ride.IsRiding;
                peak=Mathf.Max(arm.Stroke,peak);
                reach=Mathf.Max(reach,Vector3.Distance(arm.WristHome,arm.Wrist.position));
                drift=Mathf.Max(drift,Vector3.Distance(p,Eye.position));
                slip=Mathf.Max(slip,Vector3.Distance(home,ride.ArmRideAnchor.position));
                slip=Mathf.Max(slip,Vector3.Distance(plate,station.ArmTarget.position));
                travel=Mathf.Max(travel,Vector3.Distance(rest,load.position));
                if(Time.deltaTime>0) speed=Mathf.Max(speed,Vector3.Distance(load.position,last)/Time.deltaTime);
                last=load.position;
            };
            try
            {
                yield return Click(freight.Key(4));
                yield return Await(()=>freight.Busy && arm.InCargoMode,1,"cargo drive takes control");
                if(failed) yield break;
                yield return Tap(Key.R);
                Check(!ride.IsRiding && freight.Busy,"no boarding while slewing");
                yield return new WaitForSecondsRealtime(.83f);
                Snap("cargoReach");
                Engineer("freight-reach",new Vector3(-.12f,5.72f,-6.08f),new Vector3(1.47f,3.74f,-3.87f),47);
                yield return Await(()=>freight.Held,4,"three jaw contact and attachment");
                if(failed) yield break;
                Engineer("grapple",rest+new Vector3(-.9f,.24f,.43f),rest+Vector3.forward*.408f,40);
                yield return Await(()=>freight.Steering && freight.Laser,2,"case lifted and aiming laser on");
                Check(freight.Claw(0)>99 && freight.Claw(1)>99 && freight.Claw(2)>99 &&
                    Vector3.Distance(rest,load.position)>.155f,"three fingers close and lift clear of tray");
                if(Has("-motionProbe"))
                {
                    foreach(var f in fingers)
                    {
                        if(!f.name.StartsWith("Arm_Jaw_")) continue;
                        // Blendshape-only FBX jaws can bake positions without an index buffer.
                        // These flat teeth are symmetric about the pin. Project the actual
                        // deformed contact band onto the jaw normal, ignoring the flared head.
                        f.BakeMesh(mesh);
                        var verts=mesh.vertices;
                        Vector3 normal=Vector3.zero;
                        for(int i=0;i<verts.Length;i++)
                        {
                            verts[i]=load.InverseTransformPoint(f.transform.TransformPoint(verts[i]));
                            normal+=new Vector3(verts[i].x,verts[i].y,0);
                        }
                        normal.Normalize();
                        float contact=float.PositiveInfinity;
                        int surfacePoints=0;
                        foreach(var v in verts)
                        {
                            if(v.z>-.298f || v.z<-.439f) continue;
                            surfacePoints++;
                            contact=Mathf.Min(contact,Vector3.Dot(v,normal));
                        }
                        float gap=contact-.02842f;
                        Check(surfacePoints>0 && Mathf.Abs(gap)<.001f,
                            $"{f.name} {surfacePoints} contact vertices, pin radial gap {gap*1000:F3} mm");
                    }
                }
                Snap("cargoHeld");
                Engineer("load-operator",new Vector3(1.25f,4.64f,-5.35f),p+Eye.forward*.29f-Vector3.up*.18f,52);
                Engineer("jack",new Vector3(.93f,3.35f,-4.38f),plate-Vector3.up*.15f,53);
                if(Has("-interrupt"))
                {
                    yield return Click(freight.Key(1));
                    yield return Tap(Key.Escape);
                    var frozen=load.position;
                    yield return new WaitForSecondsRealtime(.45f);
                    Check(OrbitMenu.Current.Paused && freight.Held && (frozen-load.position).sqrMagnitude<1e-8f,"cargo pauses under load");
                    yield return Tap(Key.Escape);
                    yield return Click(freight.Key(4));
                    yield return Await(()=>!freight.Busy && arm.AtHome,7,"cancel reverses transfer");
                    Check(!freight.Delivered && Vector3.Distance(rest,load.position)<.001f && freight.Claw(0)<.5f,"case released on cradle");
                    yield return Click(freight.Key(4));
                    yield return Await(()=>freight.Steering && freight.Held,6,"resume cargo from home");
                }
                if(failed) yield break;
                var lifted=load.position;
                int shift=mission.Shift.Variant;
                Check(freight.GoalA==(shift==0?10:shift==1?20:15) && freight.GoalB==(shift==0?10:shift==1?15:20),"shift-specific berth");
                for(int a=5;a<=freight.GoalA && !failed;a+=5)
                {
                    yield return Click(freight.Key(1));
                    Check(freight.JointA==a && freight.Held && freight.Laser,"shoulder command "+a);
                }
                yield return Await(()=>freight.Settled,2,"shoulder reaches demand");
                if(failed) yield break;
                Check(freight.Steering && !freight.OnAxis && Vector3.Distance(load.position,lifted)>1 && !freight.Delivered,"shoulder moves real payload, no premature capture");
                Snap("cargoSwing");
                Engineer("freight-swing",new Vector3(-1.26f,7.02f,-7.68f),new Vector3(3.46f,4.39f,-2.69f),61);
                for(int b=5;b<=freight.GoalB && !failed;b+=5)
                {
                    yield return Click(freight.Key(3));
                    Check(freight.JointB==b && freight.Held,"elbow command "+b);
                }
                yield return Await(()=>freight.Inserting,3,"axes settled and axial feed enabled");
                if(failed) yield break;
                Check(Mathf.Abs(freight.Error-1.95f)<.015f && freight.Misalignment<5 && freight.OnAxis,"coaxial approach from 1.95 m");
                yield return new WaitForSecondsRealtime(.73f);
                Snap("cargoFeed");
                Engineer("freight-feed",berth+new Vector3(-2,.75f,1.1f),berth+Vector3.forward*.66f,48);
                yield return Await(()=>freight.Delivered,3,"cargo delivered with shoulder and elbow");
                if(failed) yield break;
                Check(freight.Locked && freight.Caught && !freight.Laser && freight.HoldSeconds>=.30f &&
                    freight.Error<=.025f && freight.Misalignment<=5,$"latch capture {freight.Error*1000:F2} mm {freight.Misalignment:F2} deg held {freight.HoldSeconds:F3}s");
                Snap("delivered");
                Engineer("freight-locked",berth+new Vector3(-1.39f,.51f,.25f),berth,44);
                yield return Await(()=>!freight.Busy && arm.AtHome,9,"manipulator returns without the case");
                if(failed) yield break;
                Check(freight.Locked && freight.Claw(0)<.1f && freight.Claw(1)<.1f && freight.Claw(2)<.1f &&
                    Vector3.Distance(load.position,berth)<.025f,"load remains secured after three jaws open");
                Snap("cargoPark");
                Engineer("freight-return",new Vector3(-1.2f,6.26f,-6.8f),new Vector3(2,4,-3.29f),55);
                Check(linked && reach>3 && peak<6.46f && travel>1 && samples>80 && speed<4,
                    $"cargo linkage {samples} samples max link {peak:F3} m reach {reach:F3} m payload {travel:F3} m peak {speed:F2} m/s");
                if(Has("-motionProbe"))
                    Check(probes>15 && minHelmet>.01f && minHand>.005f && minSkin>.001f && minFace>.001f && minSkin<1,
                        $"swept jaws n={probes} helmet {minHelmet:F4} hands {minHand:F4} skin {minSkin:F4} console {minFace:F4} nearest {near:F3} wrist {far:F3}");
                Check(interlock && slip<.001f && drift<.01f,$"freight interlocks, foot / anchor drift {slip*1000:F2} mm player {drift*1000:F2} mm");
            }
            finally {samplePose=null;Destroy(mesh);}
        }

        IEnumerator FollowSun(EVAStage4Controller station)
        {
            var drive=station.ArrayDrive;
            var shift=mission.Shift;
            var sky=FindObjectOfType<OrbitSky>();
            Check(drive && drive.enabled && drive.Settled && !drive.MeetsLoad && sky && sky.ExteriorKeyAligned,
                "unverified PV and solar disc share the exterior light");
            if(failed) yield break;
            var port=drive.Shaft(0);
            var starboard=drive.Shaft(1);
            Check(port && starboard && port.Find("PV laminate").GetComponent<MeshFilter>().sharedMesh.vertexCount==96 &&
                starboard.Find("PV laminate").GetComponent<MeshFilter>().sharedMesh.vertexCount==96,"48 PV panes in two glass meshes");
            if(failed) yield break;
            Vector3 focus=port.position+port.right*5;
            var eye=port.position+OrbitSky.Sun*6.25f+Vector3.up*2.89f-Vector3.right*.7f;
            var axis=Eye.Find("Orbit_FieldNotes/Experiment/AngleAxis");
            bool aligned=axis && axis.gameObject.activeInHierarchy;
            for(int degree=-90;degree<=90 && aligned;degree+=90)
            {
                var tick=axis.Find("Tick"+degree) as RectTransform;
                aligned=tick && Mathf.Abs(tick.anchoredPosition.x-OrbitPlot.AngleX(degree))<.01f;
            }
            Check(aligned,"power plot labels centred at -90, 0, +90 degrees");
            var delta=station.SolarGroupTransform.Find("Stage4_Solar_Status/Net").GetComponent<TMPro.TMP_Text>();
            void CheckMargin()
            {
                int reserve=drive.Reading-shift.Consumption-OrbitShift.ChargeReserve;
                string expected=reserve<0?$"还差 {-reserve} W":reserve>0?$"富余 {reserve} W":"已达标";
                Check(delta && delta.text==expected,$"solar margin after reserve {reserve} W");
            }
            CheckMargin();
            string towardZero=shift.SolarAngle<0?"+15°":"−15°";
            Check(drive.Status && drive.Status.text.Contains(towardZero) && drive.Status.text.Contains("0°"),
                $"solar guidance {towardZero} toward zero from {shift.SolarAngle} deg");
            if(Has("-profile2A")) yield return Sample("PV");
            Engineer("solar-start",eye,focus,54);
            Engineer("solar-array",new Vector3(-.12f,9,15),port.position,75);
            Engineer("solar-joint",new Vector3(3.48f,1.54f,3.39f),port.position+port.right*.42f,62);
            if(Has("-interrupt"))
            {
                yield return Click(station.SolarBControl);
                Check(station.SolarRejected && !station.SolarStable,"backup circuit cannot certify solar");
                yield return Click(station.SolarAControl);
                Check(!station.SolarReading && !station.SolarStable,"insufficient actual output rejected");
            }
            var origin=port.position;
            float mismatch=0,drift=0;
            bool moving=false;
            samplePose=()=>
            {
                mismatch=Mathf.Max(mismatch,Mathf.Abs(OrbitShift.SolarOutput(drive.WingAngle)-drive.Output));
                drift=Mathf.Max(drift,(origin-port.position).magnitude);
                if(!drive.Settled && Mathf.Abs(drive.WingAngle-shift.SolarAngle)>.5f) moving=true;
            };
            try
            {
                for(int i=0;i<6 && shift.SolarAngle!=0 && !failed;i++)
                {
                    float before=drive.Output;
                    int previous=shift.SolarAngle;
                    yield return Click(previous>0?station.SolarMinusControl:station.SolarPlusControl);
                    if(failed) yield break;
                    if(i==0)
                    {
                        Snap("solarSweep");
                        Engineer("solar-motion",eye,focus,54);
                    }
                    yield return Await(()=>drive.Settled && shift.SolarAngle!=previous,1.5f,"drive stops at "+shift.SolarAngle);
                    yield return new WaitForSecondsRealtime(.09f);
                    Check(Mathf.Abs(previous-shift.SolarAngle)==15 && drive.Output>before &&
                        drive.Reading==shift.SolarWatts && Vector3.Dot(starboard.forward,OrbitSky.Sun)>.99999f,
                        $"port {drive.WingAngle:F1} deg {drive.Output:F2} W, starboard sun-normal");
                }
            }
            finally {samplePose=null;}
            Check(moving && drift<.0001f && mismatch<.002f && drive.MeetsLoad && drive.Reading==120 &&
                Vector3.Dot(port.forward,OrbitSky.Sun)>.99999f,$"PV tracks exact sun, axial drift {drift*1000:F2} mm max power deviation {mismatch:F5} W");
            CheckMargin();
            Engineer("solar-normal",eye,focus,54);
            Engineer("solar-cells",port.position+port.right*2.7f+port.forward*1.59f,port.position+port.right*3.18f,54);
        }

        IEnumerator CoolingTrial(EVAStage4Controller station,EVAInspectController points,OrbitFinder finder)
        {
            var field=station.HeatDrive;
            var test=mission.Shift;
            bool hot=test.InitialTemperature>26;
            Check(field && field.enabled && field.Seated && !station.ThermalOpen && !station.ThermalDone &&
                !test.ThermalVerified && test.ApparatusTemperature==test.InitialTemperature && test.LouversOpen!=hot,
                $"drive reset at {test.InitialTemperature} C");
            if(failed) yield break;
            var first=new Vector3[4];
            var mast=GameObject.Find("Ant_Mast");
            var dish=GameObject.Find("Ant_ParabolicDish");
            var bank=field.Wing(1).Find("Orbit_HeatBank");
            var bankBounds=bank.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 dishPos=dish?dish.GetComponent<Renderer>().bounds.center:Vector3.zero;
            Vector3 mastPos=mast?mast.GetComponent<Renderer>().bounds.center:Vector3.zero;
            var rod=station.ThermalGroupTransform.Find("S5_StrutRod");
            var hatch=field.Lid.GetComponent<MeshFilter>().sharedMesh.bounds;
            Check(mast && dish && rod,"antenna and console stanchion present");
            if(failed) yield break;
            Log($"radiator keepouts mast {mastPos:F3} dish {dishPos:F3}");
            // Bound the entire dish with its circumsphere and the mast with a capsule.
            // Test the stanchion against the actual service lid in its moving frame.
            float radioGap=10,standGap=10,again=-1;
            var actor=FindObjectOfType<OrbitCrew>();
            var gloves=new System.Collections.Generic.List<SkinnedMeshRenderer>();
            for(int side=0;side<2;side++)
                gloves.AddRange(actor.Wrist(side).GetComponentsInChildren<SkinnedMeshRenderer>());
            float handGap=float.PositiveInfinity;
            int samples=0;
            void Probe()
            {
                if(Time.time<again) return;
                again=Time.time+.019f;
                samples++;
                // Renderer AABBs, not joint centres. Project the eight corners into the
                // moving hatch frame for a conservative bound even during the sweep.
                var inv=field.Lid.worldToLocalMatrix;
                foreach(var glove in gloves)
                {
                    var box=glove.bounds;
                    var local=new Bounds(inv.MultiplyPoint3x4(box.center),Vector3.zero);
                    for(int k=0;k<8;k++)
                        local.Encapsulate(inv.MultiplyPoint3x4(new Vector3((k&1)==0?box.min.x:box.max.x,
                            (k&2)==0?box.min.y:box.max.y,(k&4)==0?box.min.z:box.max.z)));
                    handGap=Mathf.Min(handGap,Mathf.Sqrt(hatch.SqrDistance(local.ClosestPoint(hatch.center))));
                }
                var radial=Vector3.ProjectOnPlane(mastPos-new Vector3(0,.28f,0),Vector3.forward).normalized;
                radioGap=Mathf.Min(radioGap,Mathf.Sqrt(bankBounds.SqrDistance(bank.InverseTransformPoint(dishPos)))-.79f);
                for(int i=0;i<=24;i++)
                {
                    var v=mastPos+radial*((i-12)*.04f);
                    radioGap=Mathf.Min(radioGap,Mathf.Sqrt(bankBounds.SqrDistance(bank.InverseTransformPoint(v)))-.076f);
                    var w=rod.TransformPoint(0,(i-12)/12f,0);
                    standGap=Mathf.Min(standGap,Mathf.Sqrt(hatch.SqrDistance(field.Lid.InverseTransformPoint(w)))-.054f);
                }
            }
            Probe();
            var basis=new Quaternion[4];
            for(int i=0;i<4;i++)
            {
                first[i]=field.Hinge(i).position;
                basis[i]=field.Hinge(i).rotation;
                Log($"radiator {i} hinge {first[i]:F3} radial {-field.Hinge(i).up:F3} span {field.Hinge(i).right:F3}");
            }
            var group=station.ThermalGroupTransform;
            var focus=first[0]+new Vector3(-.44f,.37f,.30f);
            var eye=new Vector3(-.12f,5.72f,1.07f);
            var gateView=new Vector3(-1.24f,3.09f,1.61f);
            yield return Point(Eye.position+new Vector3(-.74f,-.63f,-.56f));
            yield return new WaitForSecondsRealtime(.34f);
            Snap("thermalStart");
            if(Has("-p1"))
            {
                var board=station.ThermalGroupTransform;
                Engineer("cool-side",board.TransformPoint(.69f,.06f,.13f),board.TransformPoint(0,0,-.105f),55);
                Engineer("cool-under",board.TransformPoint(-.33f,-.51f,-.33f),board.TransformPoint(0,0,-.13f),58);
            }
            Engineer("heat-start",eye,focus,50);
            Engineer("heat-gate",gateView,field.Lid.position-Vector3.forward*.32f,48);
            Engineer("radio-joint",new Vector3(5.94f,3.55f,-1.29f),new Vector3(2.76f,1.55f,-2.54f),55);
            Engineer("banks",new Vector3(0,9.25f,2.2f),new Vector3(0,1,-2.1f),61);
            foreach(var key in new[]{station.ThermalControl,station.OpenLouvers,station.ShutLouvers})
                Check(key && key.GetComponent<SpaceStationVR.Interaction.ReachGate>() && key.GetComponent<Collider>().enabled,
                    "physical reach on "+key.name);
            samplePose=Probe;
            yield return Click(station.ThermalCoverControl);
            yield return Await(()=>station.ThermalOpen,2,"radiator cover");
            if(failed) yield break;
            Snap("thermalOpening");
            Engineer("heat-opening",gateView,field.Lid.position,58);
            yield return Await(()=>field.Opened,1.5f,"motor bay open");
            samplePose=null;
            if(failed) yield break;
            yield return null;
            Check(finder.LessonDevice==3,"radiator lesson");
            CheckPanel(group,"CoolPanel");
            FrameMeter(group,OrbitField.BodySize.x,OrbitField.BodySize.y);
            if(!test.Guided && !test.ThermalHelpUsed && test.ThermalMistakes==0)
            {
                Check(!field.CaptionText.Contains("按「展开」") && !field.CaptionText.Contains("按「收拢」") &&
                    !field.CaptionText.Contains("需增加散热") && !field.CaptionText.Contains("需减少散热"),
                    "B1-03 thermal default shows observation facts without spoiler");
            }
            Check(station.ThermalMarkerTransform.gameObject.activeSelf &&
                Mathf.Abs(Quaternion.Angle(Quaternion.identity,field.Lid.localRotation)-161)<.1f &&
                !field.Radiator.IsChildOf(group),"radiator independent of console, hatch 161 deg");
            Snap("thermal");
            CrewView("thermal");
            InspectCuffs("thermal");
            Engineer("heat-open",eye,focus,50);
            Engineer("heat-service",gateView,field.Lid.position,63);
            yield return Sample("radiator");
            if(failed) yield break;
            if(Has("-interrupt") || Has("-b1Probe"))
            {
                int before=test.CheckFailures;
                float tempBefore=test.ApparatusTemperature;
                yield return Click(hot?station.ShutLouvers:station.OpenLouvers);
                yield return new WaitForSecondsRealtime(.55f);
                bool diverged=hot?(test.ApparatusTemperature>tempBefore+.2f):(test.ApparatusTemperature<tempBefore-.2f);
                Check(test.ThermalWrongTrial && test.CheckFailures==before+1 && diverged && !test.TemperatureSafe,
                    $"B1-03 wrong thermal direction diverges {tempBefore:F1}->{test.ApparatusTemperature:F1} C");
                Snap("thermalDenied");
                yield return Click(station.ThermalControl);
                Check(field.Opened && !station.Latching && !test.ThermalVerified && !points.IsCompleted(2),
                    "unsafe latch inhibited");
                if(Has("-b1Probe"))
                {
                    int helpsBefore=test.HelpCount;
                    yield return Click(station.ThermalHelpControl);
                    yield return new WaitForSecondsRealtime(.18f);
                    Check(test.ThermalHelpUsed && test.HelpCount==helpsBefore+1 && field.CaptionText.Contains("求助指引"),
                        "B1-03 thermal explicit help gives directional guidance");
                    Snap("thermalHelp");
                }
            }
            float drift=0,rotation=0;
            bool traversed=false;
            samplePose=()=>
            {
                Probe();
                for(int i=0;i<4;i++)
                {
                    drift=Mathf.Max(drift,Vector3.Distance(first[i],field.Wing(i).position));
                    rotation=Mathf.Max(rotation,Quaternion.Angle(basis[i],field.Hinge(i).rotation));
                }
                float travel=Quaternion.Angle(Quaternion.identity,field.Blade(0).localRotation);
                traversed|=travel>18 && travel<56;
            };
            try
            {
                yield return Click(hot?station.OpenLouvers:station.ShutLouvers);
                if(failed) yield break;
                if(Has("-interrupt"))
                {
                    yield return Tap(Key.Escape);
                    var angle=field.Wing(0).rotation;
                    float then=test.ApparatusTemperature;
                    yield return new WaitForSecondsRealtime(.45f);
                    Check(OrbitMenu.Current.Paused && test.HeatTrial && then==test.ApparatusTemperature &&
                        Quaternion.Angle(angle,field.Wing(0).rotation)<.1f,"thermal drive and exchange pause together");
                    yield return Tap(Key.Escape);
                }
                else yield return new WaitForSecondsRealtime(.18f);
                Snap("heatTrial");
                Engineer("heat-motion",eye,focus,50);
                if(Has("-handsOn"))
                    Check(test.HeatTrial && test.HeatPrediction(true,.5f)<test.HeatPrediction(false,.5f) &&
                        Mathf.Abs(test.ApparatusTemperature-test.HeatPrediction(test.LouversOpen,test.HeatProgress))<.01f,
                        "live thermal comparison");
                yield return Await(()=>test.TemperatureSafe,4,"safe temperature");
                if(failed) yield break;
                yield return null;
                Check(field.Settled && traversed && Mathf.Abs(test.ApparatusTemperature-(hot?22:19))<.01f &&
                    drift<.0001f && rotation<.1f,$"four fixed pivots drift {drift*1000:F2} mm, {rotation:F2} deg at {test.ApparatusTemperature:F1} C");
                bool set=true;
                for(int i=0;i<6;i++) set &= Quaternion.Angle(field.Blade(i).localRotation,Quaternion.Euler(hot?77:0,0,0))<.1f;
                for(int i=0;i<4;i++) set &= Quaternion.Angle(field.Wing(i).localRotation,Quaternion.Euler(hot?18:-21,0,0))<.1f;
                Check(set,"six journals and four wing angles match heat flow");
                Snap("radiatorResult");
                Engineer("heat-result",eye,focus,50);
                Engineer("heat-blades",field.Radiator.TransformPoint(.36f,.55f,1.04f),field.Radiator.TransformPoint(-.39f,0,.08f),52);
                Engineer("banks-result",new Vector3(0,9.25f,2.2f),new Vector3(0,1,-2.1f),61);
                if(failed) yield break;
                yield return Click(station.ThermalControl);
                Check(station.Latching && !field.Seated && !points.IsCompleted(2) && !test.ThermalVerified,
                    "unseated hatch cannot complete");
                yield return Await(()=>points.IsCompleted(2) && points.CompletedCount==3,3,"three checkpoints");
                Check(field.Seated && test.ThermalVerified && !station.ThermalOpen && station.ThermalDone,"hatch sits flush before signoff");
                Check(samples>30 && standGap>.005f && radioGap>.01f,
                    $"thermal sweep n={samples} lid to post {standGap:F3} m, bank to antenna {radioGap:F3} m");
                Check(handGap>.001f && !float.IsInfinity(handGap),$"thermal sweep glove bounds to lid {handGap:F3} m");
                Snap("thermalClosed");
                Engineer("heat-closed",gateView,field.Lid.position-Vector3.forward*.32f,48);
            }
            finally {samplePose=null;}
        }

        void CheckEmergency()
        {
            var power=CabinPowerCascade.Instance;
            Check(power && power.StripCount==14 && power.CeilingCount==10 && power.LitSections==0 && !power.Done &&
                mission.cabinLights.Count==4 && mission.cabinLights.TrueForAll(l=>l && l.intensity>.25f &&
                l.intensity<=.46f),"emergency lighting active, strips "+(power?power.StripCount:0)+" ceiling "+(power?power.CeilingCount:0));
        }

        IEnumerator ObservePower()
        {
            var power=CabinPowerCascade.Instance;
            while(!mission.IsPowerFixed && !failed) yield return null;
            if(failed) yield break;
            Check(power.Running && mission.CabinPower(8)<.01f && mission.CabinPower(-6)<.01f,"no flash before relay");
            while(power.Elapsed<.40f && power.Running) yield return null;
            Check(mission.CabinPower(0)>0 && mission.CabinPower(8)==0 && mission.CabinPower(-6)==0,"core first");
            Corridor("core");
            while(power.Elapsed<.93f && power.Running) yield return null;
            Check(mission.CabinPower(-6)>0 && mission.CabinPower(8)==0,"cupola second");
            Corridor("dome");
            while(power.Elapsed<1.58f && power.Running) yield return null;
            Check(mission.CabinPower(8)>0 && mission.CabinPower(-6)>.999f,"habitation and node last");
            Corridor("aft");
        }

        // B1-01/B1-02 specialized probe: bias left & right by 1 grid, verify CO2 lamps + blower test + layered help + balance.
        IEnumerator B1LifeSupportProbe(OrbitConsole deck, OrbitShift shift)
        {
            while(shift.AirLeft != shift.Demand - 1 && !failed)
                yield return Click(deck.Key(shift.AirLeft < shift.Demand - 1 ? 0 : 2));
            yield return new WaitForSecondsRealtime(.15f);
            Check(deck.Co2LampColor(0)==OrbitView.Gold && deck.Co2LampColor(1)==OrbitView.Ice,"B1-02 left -1 bias lights left CO2 amber");
            Snap("l2-skew-left");
            int fails0=shift.CheckFailures;
            yield return Click(deck.Key(1));
            yield return new WaitForSecondsRealtime(1.85f);
            Check(shift.CheckFailures==fails0+1 && shift.L2Mistakes>=1 && deck.SubText.Contains("住舱"),
                "B1-02 left -1 blower test identifies under-ventilated quarters");

            while(shift.AirLeft != shift.Demand + 1 && !failed)
                yield return Click(deck.Key(shift.AirLeft < shift.Demand + 1 ? 0 : 2));
            yield return new WaitForSecondsRealtime(.15f);
            Check(deck.Co2LampColor(1)==OrbitView.Gold && deck.Co2LampColor(0)==OrbitView.Ice,"B1-02 right -1 bias lights right CO2 amber");
            Snap("l2-skew-right");
            int fails1=shift.CheckFailures;
            yield return Click(deck.Key(1));
            yield return new WaitForSecondsRealtime(1.85f);
            Check(shift.CheckFailures==fails1+1 && deck.SubText.Contains("实验舱"),
                "B1-02 right -1 blower test identifies under-ventilated lab");

            int helps=shift.HelpCount;
            yield return Click(deck.HelpKey);
            yield return new WaitForSecondsRealtime(.15f);
            Check(shift.L2HelpUsed && shift.HelpCount==helps+1 && deck.SubText.Contains("指引"),
                "B1-01 L-02 explicit help activates layer-3 directional hint");
            Snap("l2-help");

            while(shift.AirLeft != shift.Demand && !failed)
                yield return Click(deck.Key(shift.AirLeft < shift.Demand ? 0 : 2));
            yield return new WaitForSecondsRealtime(.15f);
            Check(deck.Co2LampColor(0)==OrbitView.Mint && deck.Co2LampColor(1)==OrbitView.Mint,"B1-02 balanced CO2 lamps both green");
            Snap("l2-balanced");
        }

        // B3-01..B3-07 specialized probe: O2 rates (idle vs jet-on-idle vs active thrust vs pause), HR/breath, waist hook view, N2 depletion + refill.
        IEnumerator Phase2BTelemetryProbe(EVASpaceLocomotion loco, EVAWristAndHelmetHUD hud, EVASafetyTether line, OrbitCrew crew)
        {
            var audio=FindObjectOfType<EVAAudioAtmosphere>();
            // 1. First-person waist ring & hook inspection + external engineering shot.
            yield return Point(Eye.position+Vector3.down*2.2f+Eye.right*.32f+Eye.forward*.28f);
            yield return new WaitForSecondsRealtime(.35f);
            Snap("tether-waist");
            if(crew && crew.WaistRingTransform)
                Engineer("tether-hook",crew.WaistRingTransform.position+Eye.right*.52f+Eye.forward*.46f+Vector3.up*.18f,crew.WaistRingTransform.position,46);
            yield return Point(new Vector3(.1f,2,-3));

            // 2. Stationary idle (jetpack OFF) for 1.8 s.
            float o2a=hud.OxygenPct, n2a=loco.NitrogenPct;
            yield return new WaitForSecondsRealtime(1.8f);
            float o2IdleDrop=o2a-hud.OxygenPct;
            Check(o2IdleDrop>.03f && Mathf.Abs(loco.NitrogenPct-n2a)<.001f,$"B3-01/B3-07 idle O2 drop {o2IdleDrop:F3}% N2 drop 0%");

            // 3. Jetpack ON without thrusting for 1.8 s: O2 rate stays idle, N2 stays 0 drop.
            yield return Tap(Key.J);
            Check(loco.IsJetpackEnabled,"jetpack enabled for idle check");
            float o2b=hud.OxygenPct, n2b=loco.NitrogenPct;
            yield return new WaitForSecondsRealtime(1.8f);
            float o2JetIdleDrop=o2b-hud.OxygenPct;
            Check(Mathf.Abs(o2JetIdleDrop-o2IdleDrop)<.025f && Mathf.Abs(loco.NitrogenPct-n2b)<.001f,
                $"B3-01/B3-07 jetpack-on-idle O2 drop {o2JetIdleDrop:F3}% matches idle, N2 drop 0%");

            // 4. Active thrust burst for 1.8 s: steeper O2 drop, N2 drops, HR & breath pitch rise.
            float o2c=hud.OxygenPct, n2c=loco.NitrogenPct, hrBefore=hud.HeartRateBpm, pitchBefore=audio?audio.BreathPitch:1f;
            Keys(Key.A);
            yield return new WaitForSecondsRealtime(.9f);
            Keys(Key.D);
            yield return new WaitForSecondsRealtime(.9f);
            Keys();
            yield return Tap(Key.C);
            float o2ThrustDrop=o2c-hud.OxygenPct;
            float n2ThrustDrop=n2c-loco.NitrogenPct;
            Check(o2ThrustDrop>o2IdleDrop*1.6f && n2ThrustDrop>2.5f && hud.HeartRateBpm>hrBefore && (!audio || audio.BreathPitch>=pitchBefore),
                $"B3-01/B3-03/B3-07 thrust O2 drop {o2ThrustDrop:F3}% N2 drop {n2ThrustDrop:F1}% HR {hrBefore}->{hud.HeartRateBpm}");

            // 5. Pause freezes O2 and N2 strictly.
            yield return Tap(Key.Escape);
            float o2Pause=hud.OxygenPct, n2Pause=loco.NitrogenPct;
            yield return new WaitForSecondsRealtime(.75f);
            Check(OrbitMenu.Current.Paused && Mathf.Abs(hud.OxygenPct-o2Pause)<1e-5f && Mathf.Abs(loco.NitrogenPct-n2Pause)<1e-5f,
                "B3-01/B3-07 pause freezes O2 and N2 strictly");
            yield return Tap(Key.Escape);

            // 6. Optional full N2 depletion + low-N2 single-count warning + handrail & safe return.
            if(Has("-depleteN2"))
            {
                if(!loco.IsJetpackEnabled) yield return Tap(Key.J);
                int alertsBefore=mission.Shift.SafetyAlertCount;
                float startX=Eye.position.x;
                float limit=Time.realtimeSinceStartup+75f;
                while(!loco.IsNitrogenDepleted && Time.realtimeSinceStartup<limit)
                {
                    Keys(Eye.position.x>=startX?Key.D:Key.A);
                    yield return new WaitForSecondsRealtime(.35f);
                }
                Keys();
                yield return Tap(Key.C);
                yield return new WaitForSecondsRealtime(.25f);
                Check(loco.IsNitrogenDepleted && !loco.IsJetpackEnabled,"B3-07 N2 depletes to 0% and disengages jetpack");
                Snap("n2-depleted");
                // Sustained low-N2 warning counted exactly once (B3-04).
                int alertsNow=mission.Shift.SafetyAlertCount;
                yield return new WaitForSecondsRealtime(.45f);
                Check(alertsNow==alertsBefore+1 && mission.Shift.SafetyAlertCount==alertsNow,
                    $"B3-04 low-N2 warning counted once ({alertsBefore}->{alertsNow})");
                // Attempt to re-enable jetpack when empty must fail cleanly.
                yield return Tap(Key.J);
                Check(!loco.IsJetpackEnabled,"B3-07 depleted jetpack cannot re-enable");
            }
            else if(loco.IsJetpackEnabled)
            {
                yield return Tap(Key.J);
            }
            // Re-center over zenith hatch via tether reel so Rail 01 is immediately within reach.
            if(line && line.CurrentDistance>1.65f)
            {
                yield return Tap(Key.B);
                yield return Await(()=>!line.IsReeling,10,Has("-depleteN2")?"B3-07 B reel works with 0% N2":"tether re-centers over hatch");
            }
        }
    }
}
#endif
