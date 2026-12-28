using System;
using System.IO;
using System.Linq;
using System.Reflection;
using SpaceStationVR.EVA;
using SpaceStationVR.Stage5;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.Dawn.EditorTools
{
    // Pose-only desktop QA: use MainStation, normal runtime IK and the actual
    // rendered meshes. No movement, keyboard, mouse, or headset input is simulated.
    public static class OrbitEVAContactCheck
    {
        const string Key="Orbit.EVAContactCheck";
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static bool initialized;
        static double deadline;
        static float initializedAt;
        static int verified, failed;
        static Vector3 cachedPanelView;
        static readonly string[] Args=Environment.GetCommandLineArgs();
        static bool Baseline=>Array.IndexOf(Args,"-orbitEVABaseline")>=0;
        static string Folder=>Baseline?"Logs/EVA_R10_before":"Logs/EVA_R10_after";
        static object Call(object x,string name,params object[] parameters)=>x.GetType().GetMethod(name,Private).Invoke(x,parameters);
        static void Put(object x,string name,object value)=>x.GetType().GetField(name,Private).SetValue(x,value);
        static T Get<T>(object x,string name)=>(T)x.GetType().GetField(name,Private).GetValue(x);
        static T Find<T>() where T:UnityEngine.Object=>UnityEngine.Object.FindObjectOfType<T>();
        static void Note(string s)=>Debug.Log("[EVAContact] "+s);
        static void Check(bool ok,string label)
        {
            Note((ok?"PASS ":"MISS ")+label);
            if(ok) verified++;
            else failed++;
        }
        public static void Run()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity batchmode");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            SessionState.SetBool(Key,true);
            Init();
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void Init()
        {
            if(!SessionState.GetBool(Key,false))return;
            initialized=false;
            deadline=EditorApplication.timeSinceStartup+70;
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }
        static void Finish(int exit)
        {
            SessionState.EraseBool(Key);
            EditorApplication.update-=Tick;
            EditorApplication.Exit(exit);
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException(Key);
                if(!EditorApplication.isPlaying || Time.frameCount<20 || !PhaseBinder.Instance ||
                    !PhaseBinder.Instance.Ready || !OrbitMenu.Current) return;
                var crew=Find<OrbitCrew>();
                var stage=Find<EVAStage4Controller>();
                var load=stage?stage.Freight:null;
                var air=Find<EVAAirlockSequence>();
                var suit=Find<EVASuitController>();
                var desk=Find<EVADesktopPreviewController>();
                var orion=Find<OrionEquipment>();
                var cam=Camera.main;
                if(!crew || !crew.Ready || !load || !load.Console || !air || !suit || !desk || !orion || !cam) return;
                if(!initialized)
                {
                    Put(OrbitMenu.Current,"openingEnabled",false);
                    Call(OrbitMenu.Current,"Begin",true);
                    Get<GameObject>(air,"spaceStationInterior").SetActive(false);
                    Get<GameObject>(air,"spaceStationExterior").SetActive(true);
                    Call(air,"SetState",EVAAirlockState.OutsideEVA);
                    Put(suit,"currentState",EVASuitState.HelmetOn);
                    initializedAt=Time.time;
                    initialized=true;
                    cachedPanelView=load.Console.forward;
                    return;
                }
                if(Time.time-initializedAt<.60f || OrbitMenu.Blocked) return;
                Directory.CreateDirectory(Folder);
                Check(air.IsOutside && suit.IsHelmetOn && desk.IsDesktopPreviewActive && !stage.ArmLocked,
                    "actual desktop EVA outfit, stage, and interlock loaded");
                var board=load.Console.Find("Orbit_RmsBoard").GetComponent<MeshFilter>();
                var rail=GameObject.Find("EVA_Handrail_07").GetComponent<EVAHandrail>();
                OrbitTraverse.Contact(rail,out var point,out var tangent,out var radial);
                var boardFacing=cachedPanelView;
                Note("panel="+load.Console.position.ToString("F3")+" rail07="+point.ToString("F3")+" axis="+tangent.ToString("F3")+" normal="+radial.ToString("F3"));
                void Pose(Vector3 pos,Vector3 sight)
                {
                    cam.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(sight.normalized,Vector3.up));
                    Call(desk,"UpdateDesktopControllerPoses");
                    Call(orion,"LateUpdate");
                    Call(crew,"LateUpdate");
                    Call(load,"LateUpdate");
                }
                Vector3 focus=load.Console.position;
                var screen=load.Console.Find("RMS_Pendant");
                Pose(focus+boardFacing*.54f, -boardFacing);
                Pose(focus+boardFacing*.54f, -boardFacing);
                Check(screen.gameObject.activeInHierarchy && screen.GetComponentsInChildren<TMP_Text>()
                    .Any(t=>t.text.Contains("脚限位")), "undocked cargo screen explains restraint");
                Call(load,"Press",4);
                Check(!load.Busy && !stage.ArmLocked && Enumerable.Range(0,5).All(k=>!load.Key(k).gameObject.activeInHierarchy),
                    "locked-out cargo controls cannot bypass restraint");
                Capture(cam,"01-undocked-panel");
                int maxPanel=0, maxHandNear=0, maxSleeveNear=0;
                var buffer=new Mesh();
                try
                {
                    foreach(float d in new[]{.15f,.22f,.30f,.42f,.58f,.8f})
                    foreach(float tilt in new[]{-.15f,0f,.17f})
                    {
                        crew.ResetGrip();
                        Pose(focus+boardFacing*d+Vector3.up*.019f,-boardFacing+Vector3.up*tilt);
                        int panel=0,near=0,nearFinger=0;
                        for(int side=0;side<2;side++)
                        {
                            CheckMesh(crew.Wrist(side),board,cam,ref panel,ref nearFinger,buffer);
                            CheckMesh(Sleeve(crew,"UpperArm",side),board,cam,ref panel,ref near,buffer);
                            CheckMesh(Sleeve(crew,"Forearm",side),board,cam,ref panel,ref near,buffer);
                        }
                        maxPanel=Math.Max(maxPanel,panel);
                        maxSleeveNear=Math.Max(maxSleeveNear,near);
                        maxHandNear=Math.Max(maxHandNear,nearFinger);
                        Note($"panel zoom {d:F2} tilt {tilt:F2}: inside={panel} wrist-near={nearFinger} sleeve-near={near}");
                        if(d==.22f && tilt==0) Capture(cam,"02-panel-close");
                    }
                    Check(maxPanel==0 && maxHandNear==0 && maxSleeveNear==0,
                        "panel approach has no hand/sleeve penetration or near-visor mesh");
                    float worst=0;
                    float maxStretch=0, maxBend=0, maxContact=0;
                    int nearRail=0;
                    bool seated=true;
                    var stroke=-tangent;
                    var railSide=Vector3.Cross(radial,stroke).normalized;
                    foreach(int hand in new[]{1,-1})
                    foreach(float sideTurn in new[]{-95f,-58f,-25f,0f,25f,58f,95f,130f,170f})
                    {
                        var gaze=Quaternion.AngleAxis(sideTurn,radial)*tangent-radial*.48f;
                        var position=point+radial*.448f+tangent*.063f-railSide*(.169f*hand);
                        if(sideTurn==-95) crew.ResetGrip();
                        crew.SetStroke(stroke);
                        crew.Grasp(hand,point,tangent,radial,1,1);
                        Pose(position,gaze);
                        Pose(position,gaze);
                        int p=0,n=0;
                        float clearance=1;
                        for(int i=0;i<2;i++)
                        {
                            CheckMesh(crew.Wrist(i),board,cam,ref p,ref n,buffer);
                            float upperGap=ReticleDistance(Sleeve(crew,"UpperArm",i),cam,out var upperDepth);
                            float foreGap=ReticleDistance(Sleeve(crew,"Forearm",i),cam,out var foreDepth);
                            if(Mathf.Min(upperGap,foreGap)<.032f)
                            {
                                var s=cam.transform.InverseTransformPoint(Sleeve(crew,"UpperArm",i).position);
                                var e=cam.transform.InverseTransformPoint(Sleeve(crew,"Forearm",i).position);
                                var w=cam.transform.InverseTransformPoint(crew.Wrist(i).position);
                                Note($"rail07 {sideTurn:F0} arm{i} upper={upperGap*1000:F1}/{upperDepth*1000:F1}mm fore={foreGap*1000:F1}/{foreDepth*1000:F1}mm (gap/depth); shoulder={s:F3} elbow={e:F3} wrist={w:F3}");
                            }
                            clearance=Mathf.Min(clearance,upperGap,foreGap);
                            maxStretch=Mathf.Max(maxStretch,crew.SleeveError(i));
                        }
                        nearRail=Math.Max(nearRail,n);
                        worst=Mathf.Max(worst,.026f-clearance);
                        maxBend=Mathf.Max(maxBend,crew.CuffBend(hand<0?0:1));
                        maxContact=Mathf.Max(maxContact,crew.ContactError);
                        seated&=crew.RailLock(hand)>.99f;
                        Note($"rail07 hand={hand} gaze={sideTurn:F0}: near-hand={n} reticle-sleeve={clearance*1000:F1}mm cuff-gap={maxStretch*1000:F1}mm bend={maxBend:F1} contact={maxContact*1000:F1}mm");
                        if(hand==1 && sideTurn==58) Capture(cam,"03-rail07-side-glance");
                        if(hand==1 && sideTurn==-58) Capture(cam,"03b-rail07-reverse-glance");
                        if(hand==-1 && sideTurn==58) Capture(cam,"03c-rail07-left-hand");
                    }
                    Check(worst<.001f && maxStretch<.012f && nearRail==0,
                        "rail07 turning clears the visor and keeps sleeves and cuffs connected");
                    Check(seated && maxContact<.003f && maxBend<18.1f,
                        "both planted grips preserve their calibrated rail contact and wrist angle");
                }
                finally{UnityEngine.Object.Destroy(buffer);}
                crew.ResetGrip();
                var dock=Get<Transform>(stage,"armDockAnchor");
                Pose(dock.position+Vector3.up*.48f,Vector3.ProjectOnPlane(stage.ArmDockControl.position-dock.position,Vector3.up));
                Call(stage,"OnDockActivate");
                Check(!stage.ArmLocked && stage.ArmStatus=="对中标线中","real foot-restraint begins alignment instead of skipping it");
                // Elapse the one-second dwell without running any interactive route.
                Put(stage,"armAlignStart",Time.time-1.12f);
                Call(stage,"UpdateArmAlignment");
                Check(stage.ArmLocked && Find<EVAInspectController>().IsCompleted(0),"real foot-restraint lock credits inspection");
                Pose(focus+boardFacing*.74f,-boardFacing);
                Check(screen.gameObject.activeInHierarchy && load.Key(4).gameObject.activeInHierarchy &&
                      screen.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="夹取"),"locked cargo screen restores normal controls");
                Capture(cam,"04-locked-panel");
                Note("verified="+verified+" failed="+failed);
                Finish(!Baseline && failed>0 ? 1 : 0);
            }
            catch(Exception e){Debug.LogException(e);Finish(1);}
        }
        static Transform Sleeve(OrbitCrew crew,string name,int side)=>(Transform)Call(crew,name,side);
        static void CheckMesh(Transform limb,MeshFilter board,Camera view,ref int inside,ref int near,Mesh baked)
        {
            void Vertex(Vector3 p,ref int a,ref int b)
            {
                var v=board.transform.InverseTransformPoint(p);
                if(board.sharedMesh.bounds.Contains(v)) a++;
                var q=view.transform.InverseTransformPoint(p);
                if(q.z>=-.04f && q.z<.12f && Mathf.Abs(q.x)<.17f && Mathf.Abs(q.y)<.14f) b++;
            }
            foreach(var m in limb.GetComponentsInChildren<MeshFilter>())
                if(m.sharedMesh)
                    foreach(var v in m.sharedMesh.vertices) Vertex(m.transform.TransformPoint(v),ref inside,ref near);
            foreach(var skin in limb.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(baked);
                foreach(var v in baked.vertices) Vertex(skin.transform.TransformPoint(v),ref inside,ref near);
            }
        }
        static float ReticleDistance(Transform limb,Camera cam,out float depth)
        {
            var m=limb.GetComponent<MeshFilter>();
            float result=1;
            depth=float.PositiveInfinity;
            foreach(var v in m.sharedMesh.vertices)
            {
                var p=cam.transform.InverseTransformPoint(m.transform.TransformPoint(v));
                if(p.z<.015f || p.z>.50f)continue;
                var gap=new Vector2(p.x,p.y).magnitude;
                if(gap<result){result=gap;depth=p.z;}
            }
            return result;
        }
        static void Capture(Camera c,string name)
        {
            if(Array.IndexOf(Args,"-orbitEVAPictures")<0) return;
            var tex=RenderTexture.GetTemporary(1000,562,24,RenderTextureFormat.ARGB32);
            var previous=c.targetTexture;
            var old=RenderTexture.active;
            var pixels=new Texture2D(tex.width,tex.height,TextureFormat.RGB24,false);
            try
            {
                Canvas.ForceUpdateCanvases();
                c.targetTexture=tex;
                c.Render();
                RenderTexture.active=tex;
                pixels.ReadPixels(new Rect(0,0,tex.width,tex.height),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=old;
                c.targetTexture=previous;
                RenderTexture.ReleaseTemporary(tex);
                UnityEngine.Object.Destroy(pixels);
            }
        }
    }
}
