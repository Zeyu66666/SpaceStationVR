#if UNITY_STANDALONE_WIN
using System.IO;
using SpaceStationVR.Stage5;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // Opt-in only. Sample both sleeves after IK, pairing the two camera
    // readbacks in the same LateUpdate without advancing simulation time.
    public sealed partial class OrbitPilot
    {
        string captureStage, captureFolder;
        int pair;
        float nextPair;
        StreamWriter trace;
        Camera observer;
        Texture2D pixels;
        RenderTexture target;
        OrbitCrew actor;
        Stage5Strut[] posts;

        void CaptureStage(string stage)
        {
            if(!Has("-p0") || !Application.isBatchMode) return;
            captureStage=stage;
            if(stage==null) { trace?.Flush(); return; }
            if(trace==null)
            {
                captureFolder=Directory.CreateDirectory(Path.Combine(folder,"motion")).FullName;
                trace=new StreamWriter(Path.Combine(folder,"motion.csv"));
                trace.WriteLine("frame,seconds,stage,pair,side,post,elbow_mm,sleeve_mm,cuff_mm,hand_mm,elbowSeam_mm,cuffSeam_mm,bend_deg");
                actor=FindObjectOfType<OrbitCrew>();
                observer=new GameObject("Orbit_MotionCamera").AddComponent<Camera>();
                observer.enabled=false;
                observer.CopyFrom(cam);
                observer.enabled=false;
                observer.cullingMask&=~(1<<LayerMask.NameToLayer("UI"));
                observer.stereoTargetEye=StereoTargetEyeMask.None;
                observer.nearClipPlane=.025f;
                target=new RenderTexture(640,360,24,RenderTextureFormat.ARGB32);
                pixels=new Texture2D(640,360,TextureFormat.RGB24,false);
            }
            posts=FindObjectsOfType<Stage5Strut>();
            nextPair=0;
        }

        void CloseCapture()
        {
            captureStage=null;
            trace?.Dispose(); trace=null;
            if(observer) Destroy(observer.gameObject);
            if(target) { target.Release(); Destroy(target); }
            if(pixels) Destroy(pixels);
        }

        // Minimum distance between finite centreline segments. Endpoint
        // clamping also covers a point sample and parallel segments.
        static float SegmentGap(Vector3 a,Vector3 b,Vector3 p,Vector3 q)
        {
            Vector3 u=b-a,v=q-p,r=a-p;
            float uu=u.sqrMagnitude,vv=v.sqrMagnitude,uv=Vector3.Dot(u,v);
            float ur=Vector3.Dot(u,r),vr=Vector3.Dot(v,r);
            float det=uu*vv-uv*uv;
            float s=det>1e-10f?Mathf.Clamp01((uv*vr-vv*ur)/det):0;
            float t=vv>1e-10f?Mathf.Clamp01((uv*s+vr)/vv):0;
            if(uu>1e-10f) s=Mathf.Clamp01((uv*t-ur)/uu);
            return (r+u*s-v*t).magnitude;
        }

        void CaptureMotion()
        {
            if(!actor || !actor.Visible || Time.deltaTime<=0) return;
            float now=Time.realtimeSinceStartup;
            int image=0;
            if(now>=nextPair && !Has("-p0TraceOnly"))
            {
                image=++pair;
                nextPair=now+.08f;
                var pos=Eye.position;
                Vector3 focus;
                if(captureStage=="hatch")
                {
                    pos=new Vector3(0,.18f,8.90f);
                    focus=new Vector3(0,1.54f,8.60f);
                    observer.fieldOfView=65;
                }
                else if(captureStage=="power")
                {
                    pos=new Vector3(-.08f,.09f,3.29f);
                    focus=new Vector3(0,.50f,8.6f);
                    observer.fieldOfView=69;
                }
                else
                {
                    focus=(actor.Wrist(0).position+actor.Wrist(1).position)*.5f;
                    if(captureStage=="dock" || captureStage=="cargo" || captureStage=="approach")
                    {
                        focus=actor.Wrist(1).position;
                        pos+=new Vector3(1.02f,.38f,.69f);
                    }
                    else pos+=Eye.right*1.05f+Vector3.up*.36f-Eye.forward*.20f;
                    observer.fieldOfView=66;
                }
                observer.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(focus-pos,Vector3.up));
                RecordView(cam,"eye");
                RecordView(observer,"side");
            }
            for(int i=0;i<2;i++)
            {
                var fore=actor.Forearm(i);
                var joint=fore.position;
                var wrist=actor.Wrist(i);
                float seam=Vector3.Distance(actor.UpperArm(i).TransformPoint(0,-.31f,0),joint);
                // Conservative envelopes include corrugations, the release latch
                // and the fingertips. A negative bound warrants mesh inspection.
                float nearest=float.PositiveInfinity,e=nearest,s=nearest,c=nearest,h=nearest;
                var split=fore.TransformPoint(0,-.177f,0);
                string id="-";
                foreach(var support in posts)
                {
                    if(!support || !support.from || !support.to || !support.isActiveAndEnabled) continue;
                    var a=support.from.position;
                    var b=support.to.position;
                    float elbow=SegmentGap(joint,joint,a,b)-support.radius-.087f;
                    float arm=SegmentGap(joint,split,a,b)-support.radius-.087f;
                    float cuff=SegmentGap(split,wrist.position,a,b)-support.radius-.069f;
                    float glove=SegmentGap(wrist.position,wrist.position+wrist.up*.165f,a,b)-support.radius-.075f;
                    // Include the wider bearing on the raised dock stanchion.
                    if(support.to.name=="Orbit_DockPost")
                    {
                        const float hub=.125f;
                        elbow=Mathf.Min(elbow,Vector3.Distance(joint,b)-hub-.087f);
                        arm=Mathf.Min(arm,SegmentGap(joint,split,b,b)-hub-.087f);
                        cuff=Mathf.Min(cuff,SegmentGap(split,wrist.position,b,b)-hub-.069f);
                        glove=Mathf.Min(glove,SegmentGap(wrist.position,wrist.position+wrist.up*.165f,b,b)-hub-.075f);
                    }
                    float gap=Mathf.Min(Mathf.Min(elbow,arm),Mathf.Min(cuff,glove));
                    e=Mathf.Min(e,elbow); s=Mathf.Min(s,arm);
                    c=Mathf.Min(c,cuff); h=Mathf.Min(h,glove);
                    if(gap<nearest) { nearest=gap; id=support.to.name; }
                }
                trace.WriteLine(System.FormattableString.Invariant($"{Time.frameCount},{now:F4},{captureStage},{image},{i},{id},{1000*e:F2},{1000*s:F2},{1000*c:F2},{1000*h:F2},{1000*seam:F3},{1000*actor.SleeveError(i):F3},{actor.CuffBend(i):F2}"));
            }
        }

        void InspectCabinet(int index)
        {
            var names=new[]{"PowerFace","AirFace","LabBoard"};
            var rack=GameObject.Find("Orbit_"+names[index]).transform;
            var target=rack.TransformPoint(index==0?.637f:index==1?-.631f:0,index==0?-.372f:index==1?-.207f:-1.026f,index==2?.05f:.006f);
            Engineer("plate-"+index,target+rack.forward*(index==2?.86f:.46f),target,36);
            if(index!=2) return;
            Engineer("lab-side",new Vector3(.74f,.15f,-6.28f),new Vector3(-1.4f,.3f,-6.15f),54);
            Engineer("lab-rear",new Vector3(-1.1f,.34f,-7.43f),new Vector3(-1.2f,.4f,-5.8f),68);
            var frames=FindObjectsOfType<MeshRenderer>();
            foreach(var name in new[]{"Cupola_SideGlass_R","Cupola_SideGlass_L"})
            {
                var glass=GameObject.Find(name).GetComponent<MeshRenderer>();
                bool seated=false;
                foreach(var r in frames)
                {
                    if(r.name!="Orbit_TelemetryFrame" || !r.enabled ||
                        Vector3.Distance(r.transform.position,glass.bounds.center)>.005f) continue;
                    var size=r.bounds.size;
                    Log($"P1 {name} frame {size:F3} glass {glass.bounds.size:F3}");
                    seated=glass.enabled && size.y>glass.bounds.size.y && size.y<.96f &&
                        size.z>glass.bounds.size.z && Vector3.Dot(r.transform.up,Vector3.up)>.98f;
                }
                Check(seated,"P1 upright bezel around "+name);
            }
            for(int s=-1;s<=1;s+=2)
                Engineer("lockers"+s,new Vector3(-s*.65f,.53f,4.4f),new Vector3(s*.97f,1.29f,4.4f),70);
        }

        void InspectExterior()
        {
            Engineer("spine",new Vector3(-4.6f,7.6f,6.8f),new Vector3(0,2,1),66);
            Engineer("relay-pair",new Vector3(0,4.62f,6.46f),new Vector3(0,2.04f,6.26f),58);
            for(int i=1;i<=4;i++)
            {
                var shoe=GameObject.Find("Orbit_Hold"+i.ToString("D2")).transform;
                var focus=shoe.position-Vector3.forward*(i==4?.22f:.301f);
                Engineer("shoe-"+i,focus+new Vector3(0,.33f,.17f),focus,34);
            }
            foreach(var r in FindObjectsOfType<MeshFilter>())
            {
                if(!r.name.StartsWith("Orbit_RelayPod")) continue;
                var t=r.transform;
                int id=r.name[r.name.Length-1]-'1';
                Engineer("relay-"+(char)('a'+id),t.TransformPoint(.55f,-.79f,.66f),t.TransformPoint(0,-.29f,.13f),56);
            }
        }

        void RecordView(Camera camera,string label)
        {
            var save=camera.targetTexture;
            var active=RenderTexture.active;
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                File.WriteAllBytes(Path.Combine(captureFolder,$"{label}-{pair:D5}.jpg"),pixels.EncodeToJPG(89));
            }
            finally { camera.targetTexture=save; RenderTexture.active=active; }
        }
    }
}
#endif
