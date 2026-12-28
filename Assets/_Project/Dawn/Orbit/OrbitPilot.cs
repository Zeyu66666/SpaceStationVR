#if UNITY_STANDALONE_WIN
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace SpaceStationVR.Dawn
{
    // Opt-in player acceptance run. The virtual keyboard and mouse are local to this
    // application. Never move the rig, invoke a UnityEvent or assign a mission flag.
    [DefaultExecutionOrder(1100)]
    public sealed partial class OrbitPilot : MonoBehaviour
    {
        public static bool Enabled { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            Enabled=!Application.isEditor && (Application.isBatchMode || Has("-orbitWindow")) &&
                Array.IndexOf(Environment.GetCommandLineArgs(),"-orbitPilot")>=0;
            if(!Enabled) return;
            Application.runInBackground=true;
            new GameObject("OrbitPilot").AddComponent<OrbitPilot>();
        }

        static readonly string[] Arguments=Environment.GetCommandLineArgs();
        static bool Has(string arg)=>Array.IndexOf(Arguments,arg)>=0;
        Camera cam;
        StationMissionManager mission;
        EVADesktopPreviewController desk;
        Keyboard keyboard;
        Mouse mouse;
        Vector2 pointer;
        Transform Eye=>cam.transform;
        bool failed;
        string folder;

        void Log(string value)
        {
            Debug.Log("[OrbitPilot] "+value);
            File.AppendAllText(Path.Combine(folder,"events.txt"),Time.realtimeSinceStartup.ToString("F2")+" "+value+"\n");
        }

        void Check(bool ok,string title)
        {
            Log((ok?"PASS  ":"FAIL  ")+title);
            if(!ok && !failed)
            {
                failed=true;
                Snap("interrupted");
            }
        }

        IEnumerator Deadline()
        {
            yield return new WaitForSecondsRealtime(355);
            Log("FAIL  timeout");
            Application.Quit(2);
        }

        void KeepTestPointer()
        {
            if(mouse!=null && mouse.added && Mouse.current!=mouse) mouse.MakeCurrent();
            if(keyboard!=null && keyboard.added && Keyboard.current!=keyboard) keyboard.MakeCurrent();
        }
        void OnDestroy()
        {
            CloseCapture();
            InputSystem.onAfterUpdate-=KeepTestPointer;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering-=CountFrame;
            if(windowFrame){windowFrame.Release();Destroy(windowFrame);}
        }
        int renderedFrames;
        RenderTexture windowFrame;
        void CountFrame(UnityEngine.Rendering.ScriptableRenderContext context,Camera camera)
        {
            if(camera==cam) renderedFrames++;
        }
        static int LitSamples(Texture2D frame)
        {
            int visible=0;
            for(int y=1;y<16;y++)
                for(int x=1;x<26;x++)
                    if(frame.GetPixel(frame.width*x/26,frame.height*y/16).maxColorComponent>.13f) visible++;
            return visible;
        }
        IEnumerator CaptureFrame(string name)
        {
            int w=Screen.width,h=Screen.height;
            int startFrame=renderedFrames;
            var savedTarget=cam.targetTexture;
            bool offscreen=Has("-orbitOffscreen");
            if(offscreen)
            {
                if(!windowFrame) {windowFrame=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);windowFrame.Create();}
                cam.targetTexture=windowFrame;
            }
            yield return new WaitForEndOfFrame();
            var frame=new Texture2D(w,h,TextureFormat.RGB24,false);
            var saved=RenderTexture.active;
            try
            {
                string source=offscreen?"camera target":"window";
                RenderTexture.active=offscreen?windowFrame:null;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
                frame.Apply(false);
                int lit=LitSamples(frame);
                Log("sample "+name+" source="+source+" lit="+lit+"/375 camera renders="+(renderedFrames-startFrame));
                if(lit==0)
                {
                    Log("EMPTY FRAME "+name);
                    failed=true;
                }
                File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture=savedTarget;
                RenderTexture.active=saved;
                Destroy(frame);
            }
        }

        void Snap(string name)
        {
            if(!Application.isBatchMode)
            {
                // A player-window sample must come from the presented frame, not a second Render().
                StartCoroutine(CaptureFrame(name));
                return;
            }
            RenderStill(cam,name);
        }

        void RenderStill(Camera cam,string name)
        {
            int w=Screen.width, h=Screen.height;
            var buffer=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var prev=RenderTexture.active;
            var saved=cam.targetTexture;
            var pic=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=buffer;
                cam.Render();
                RenderTexture.active=buffer;
                pic.ReadPixels(new Rect(0,0,w,h),0,0);
                pic.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),pic.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture=saved;
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(buffer);
                Destroy(pic);
            }
        }

        void MouseInput(bool primary=false,bool look=false,Vector2 delta=default)
        {
            var m=new MouseState{position=pointer,delta=delta};
            if(primary) m=m.WithButton(MouseButton.Left);
            if(look) m=m.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(mouse,m);
        }

        void Keys(params Key[] keys) => InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));

        IEnumerator Tap(Key key)
        {
            Keys(key);
            yield return null;
            Keys();
            yield return new WaitForSecondsRealtime(.16f);
        }

        IEnumerator Point(Vector3 target)
        {
            for(int i=0;i<8;i++)
            {
                Vector3 delta=target-Eye.position;
                if(Vector3.Angle(Eye.forward,delta)<.24f) break;
                Vector3 to=Quaternion.LookRotation(delta).eulerAngles;
                Vector3 from=Eye.rotation.eulerAngles;
                Vector2 amount=new Vector2(Mathf.DeltaAngle(from.y,to.y),-Mathf.DeltaAngle(from.x,to.x));
                pointer=new Vector2(Screen.width*.5f,Screen.height*.5f);
                MouseInput(false,true,Vector2.ClampMagnitude(amount,70)/(.18f*OrbitMenu.Sensitivity));
                yield return null;
            }
            MouseInput();
            yield return null;
        }

        IEnumerator Operate(StationOps.StationView station)
        {
            var tool=station.console.Service;
            var knob=tool.Handle;
            yield return Await(()=>tool.isActiveAndEnabled,1,station.id+" manual control visible");
            if(failed) yield break;
            // Frame both linked mechanisms during the actual mouse drag.
            yield return Point(station.index==0?new Vector3(1.327f,-.065f,.396f):station.panel.transform.position);
            yield return new WaitForSecondsRealtime(.18f);
            Snap(station.id+"-ready");
            if(station.index==0) InspectBreaker("ready");
            for(int attempt=0;attempt<2;attempt++)
            {
                var start=knob.position;
                pointer=cam.WorldToScreenPoint(start);
                MouseInput(); yield return null; yield return null;
                MouseInput(true);yield return null;yield return null;
                int stop=attempt==0?5:10;
                for(int n=1;n<=stop;n++)
                {
                    float t=n*.10f;
                    var offset=station.index==0?Vector2.up*(96*t):station.index==2?Vector2.right*(144*t):
                        new Vector2(Mathf.Sin((t-.5f)*Mathf.PI/2)+.707107f,Mathf.Cos((t-.5f)*Mathf.PI/2)-.707107f)*54;
                    var dest=cam.WorldToScreenPoint(start+knob.parent.TransformVector(offset));
                    var move=(Vector2)dest-pointer;
                    pointer=dest;
                    MouseInput(true,false,move);
                    yield return new WaitForSecondsRealtime(.038f);
                    if(n==5)
                    {
                        Check(tool.Travel>.38f && tool.Travel<.62f && Mathf.Abs(station.extra.travel-tool.Travel)<.01f &&
                            !mission.Shift.Locked(station.index),station.id+" half travel "+tool.Travel);
                        if(failed) yield break;
                        Snap(station.id+"-drag");
                        if(station.index==0 && attempt==0)
                        {
                            InspectBreaker("half");
                            var hardware=FindObjectOfType<OrbitHardware>();
                            float master=hardware.RockerAngle(3);
                            Check(!hardware.Contact(3) && Mathf.Abs(master)<6 &&
                                Mathf.Abs(master-Mathf.Lerp(-19,19,station.extra.travel))<.1f,
                                $"master contactor halfway, circuit still open at {master:F2} deg");
                        }
                    }
                }
                if(attempt==0)
                {
                    Keys(Key.Z);
                    yield return null;
                    MouseInput();
                    yield return new WaitForSecondsRealtime(.28f);
                    Check(tool.Travel>.38f && tool.Travel<.62f,station.id+" detent holds on release");
                    Keys();
                }
                MouseInput();
                yield return new WaitForSecondsRealtime(.31f);
                if(attempt==0 && station.index==0)
                {
                    InspectBreaker("released");
                    var angle=FindObjectOfType<OrbitHardware>().RockerAngle(3);
                    Check(angle< -18.9f,$"master contactor springs back to {angle:F2} deg");
                }
                if(attempt==0)
                    Check(!mission.Shift.Locked(station.index) && station.extra.travel<.001f,station.id+" released without submission");
            }
            Check(station.extra.done && mission.Shift.Locked(station.index),station.id+" latched by drag");
        }

        IEnumerator Click(Transform target,bool aim=false)
        {
            if(failed) yield break;
            if(!target) { Check(false,"missing click target"); yield break; }
            if(aim) yield return Point(target.position);
            Vector3 p=cam.WorldToScreenPoint(target.position);
            Check(p.z>0 && p.x>=0 && p.y>=0 && p.x<Screen.width && p.y<Screen.height,"in view "+target.name+" "+p.ToString("F0"));
            if(failed) yield break;
            pointer=new Vector2(p.x,p.y);
            MouseInput();
            yield return null;
            yield return null;
            string ui=EventSystem.current?EventSystem.current.currentInputModule?.GetType().Name:"none";
            string hit=desk.HoveredColliderForTests?desk.HoveredColliderForTests.name:"-";
            var eventData = new PointerEventData(EventSystem.current){position=mouse.position.ReadValue()};
            var uiHits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(eventData,uiHits);
            Log("device="+(Mouse.current==mouse)+" pointer="+eventData.position+" top="+(uiHits.Count==0?"-":uiHits[0].gameObject.name)+" focus="+Application.isFocused);
            Log("click "+target.name+" ray="+hit+" ui="+ui+" eye="+Eye.position.ToString("F2")+" dist="+Vector3.Distance(Eye.position,target.position).ToString("F2"));
            MouseInput(true);
            yield return null;
            MouseInput();
            yield return new WaitForSecondsRealtime(.22f);
        }

        // Stop on each axis using the in-game brake. The aim point changes only via right-drag input.
        IEnumerator Move(Vector3 goal)
        {
            if(failed) yield break;
            yield return Point(Eye.position+Vector3.back);
            var air=FindObjectOfType<EVAAirlockSequence>();
            bool exterior=air && air.IsOutside;
            var pack=exterior?FindObjectOfType<EVASpaceLocomotion>():null;
            bool noPack=Has("-noPack") || (pack && pack.IsNitrogenDepleted);
            if(pack && !noPack && !pack.IsJetpackEnabled)
            {
                yield return Tap(Key.J);
                Check(pack.IsJetpackEnabled,"jetpack on for powered translation");
            }
            float deadline=Time.realtimeSinceStartup+(exterior && noPack?110f:28f);
            for(int axis=2;axis>=0;axis--)
            {
                float epsilon=axis==1?.043f:.045f;
                float best=Mathf.Abs(goal[axis]-Eye.position[axis]);
                float changed=Time.realtimeSinceStartup;
                if(axis==0 && Mathf.Abs(goal[axis]-Eye.position[axis])<.095f) continue;
                while(Mathf.Abs(goal[axis]-Eye.position[axis])>epsilon && Time.realtimeSinceStartup<deadline)
                {
                    float gap=Mathf.Abs(goal[axis]-Eye.position[axis]);
                    if(gap<best-.008f) { best=gap; changed=Time.realtimeSinceStartup; }
                    if(gap<.1f && Time.realtimeSinceStartup-changed>.75f) break;
                    bool positive=goal[axis]>Eye.position[axis];
                    var key=axis==2?(positive?Key.S:Key.W):axis==0?(positive?Key.A:Key.D):(positive?Key.E:Key.Q);
                    if(Mathf.Abs(goal[axis]-Eye.position[axis])>2) Keys(key,Key.LeftShift); else Keys(key);
                    yield return null;
                }
                yield return Tap(Key.C);
            }
            if(pack && noPack) Check(!pack.IsJetpackEnabled,"trim only, pack off");
            else if(pack && pack.IsJetpackEnabled) yield return Tap(Key.J);
            Check(Vector3.Distance(goal,Eye.position)<.15f,"WASD "+goal+" reached "+Eye.position.ToString("F2"));
        }

        IEnumerator Sample(string context)
        {
            if(!Application.isBatchMode) yield break;
            const int n=150;
            float[] ms=new float[n];
            bool measure=Has("-profile2A");
            var alloc=new long[n];
            var draws=new long[n];
            var triangles=new long[n];
            var dc=default(Unity.Profiling.ProfilerRecorder);
            var tris=default(Unity.Profiling.ProfilerRecorder);
            bool canReadAlloc=false;
            if(measure)
            {
                long startAlloc=GC.GetAllocatedBytesForCurrentThread();
                var sample=new byte[4096];
                canReadAlloc=GC.GetAllocatedBytesForCurrentThread()-startAlloc>=sample.Length;
                GC.KeepAlive(sample);
                dc=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Draw Calls Count");
                tris=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Triangles Count");
            }
            // A batch player skips normal presentation. Force 150 full camera renders and
            // synchronize one pixel per frame. Includes GPU readback overhead and no VSync.
            var buffer=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
            var saved=cam.targetTexture;
            var prev=RenderTexture.active;
            try
            {
                for(int i=0;i<n;i++)
                {
                    long before=measure?GC.GetAllocatedBytesForCurrentThread():0;
                    yield return null;
                    if(measure)
                    {
                        // Main thread between renders, including the rest of the scene and the input driver.
                        alloc[i]=GC.GetAllocatedBytesForCurrentThread()-before;
                        if(dc.Valid && dc.Count>0) draws[i]=dc.LastValue;
                        if(tris.Valid && tris.Count>0) triangles[i]=tris.LastValue;
                    }
                    double start=Time.realtimeSinceStartupAsDouble;
                    cam.targetTexture=buffer;
                    cam.Render();
                    cam.targetTexture=saved;
                    RenderTexture.active=buffer;
                    pixel.ReadPixels(new Rect(1,1,1,1),0,0,false);
                    RenderTexture.active=prev;
                    ms[i]=(float)((Time.realtimeSinceStartupAsDouble-start)*1000.0);
                }
            }
            finally
            {
                cam.targetTexture=saved;
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(buffer);
                Destroy(pixel);
                if(dc.Valid) dc.Dispose();
                if(tris.Valid) tris.Dispose();
            }
            if(measure)
            {
                Array.Sort(alloc);Array.Sort(draws);Array.Sort(triangles);
                string Counter(long[] series)=>series[n/2]>0?series[n/2].ToString():"unavailable";
                string allocation=canReadAlloc?$"median {alloc[n/2]} B p95 {alloc[142]} B":"unavailable";
                Log($"{context} main thread between renders {allocation}, "+
                    $"frame draw calls {Counter(draws)}, triangles {Counter(triangles)}");
            }
            Array.Sort(ms);
            float total=0;
            foreach(var v in ms) total+=v;
            Log(context+" 1600x900 camera render + sync readback sample "+n+" mean "+(total/n).ToString("F2")+" ms median "+
                ms[n/2].ToString("F2")+" ms p95 "+ms[(int)(.95f*n)].ToString("F2")+" ms");
        }

        IEnumerator Start()
        {
            StartCoroutine(Deadline());
            folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Validation",DateTime.Now.ToString("MMdd_HHmmss"));
            Directory.CreateDirectory(folder);
            Log(Application.unityVersion+" "+SystemInfo.graphicsDeviceName+" "+Screen.width+"x"+Screen.height+" "+SystemInfo.graphicsDeviceType+" lite="+FlightHardware.Lite);
            // In the opt-in standalone test only, disregard native mouse/keyboard
            // packets in this process. A real OS event must not take Current ownership.
            if(!Application.isBatchMode)
                foreach(var d in InputSystem.devices)
                    if(d.native && (d is Mouse || d is Keyboard)) InputSystem.DisableDevice(d,true);
            keyboard=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
            if (!Application.isBatchMode)
            {
                InputSystem.onAfterUpdate+=KeepTestPointer;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering+=CountFrame;
                foreach(var d in InputSystem.devices)
                    if(d is Keyboard || d is Mouse) Log("input "+d.deviceId+" "+d.name+" native="+d.native+" active="+d.enabled);
                foreach(var vc in Camera.allCameras)
                    Log("camera "+vc.name+" clear="+vc.clearFlags+" layers="+vc.cullingMask+" target="+vc.targetTexture+" depth="+vc.depth);
                foreach(var cc in FindObjectsOfType<Canvas>())
                    if(cc.renderMode!=RenderMode.WorldSpace) Log("canvas "+cc.name+" "+cc.renderMode+" "+cc.sortingOrder);
            }
            pointer=new Vector2(Screen.width*.32f,Screen.height*.45f);
            MouseInput();
            cam=Camera.main;
            if(!Application.isBatchMode) Snap("first");
            yield return null;
            Check(OrbitMenu.Current && OrbitMenu.Current.HomeVisible,"home at first frame");
            if(Application.isBatchMode) Snap("first");
            yield return new WaitForSecondsRealtime(1);
            var opening=FindObjectOfType<DawnSequence>();
            while(opening && opening.Opening) yield return null;
            var gate=FindObjectOfType<HoloUIManager>().welcomePanel.GetComponent<CanvasGroup>();
            float readyBy=Time.realtimeSinceStartup+15;
            while(gate && (!gate.interactable || !gate.blocksRaycasts || gate.alpha<.98f) && Time.realtimeSinceStartup<readyBy)
                yield return null;
            yield return new WaitForSecondsRealtime(.28f);
            cam=Camera.main;
            mission=StationMissionManager.Instance;
            desk=FindObjectOfType<EVADesktopPreviewController>();
            if(!Application.isBatchMode) Log("first camera renders="+renderedFrames+" demand="+UnityEngine.Rendering.OnDemandRendering.renderFrameInterval);
            Check(cam && mission && desk && desk.IsDesktopPreviewActive,"desktop ready");
            Check(gate && gate.interactable && gate.alpha>.98f,"briefing visible");
            Snap("welcome");
            if(Has("-proof")) yield return MenuProof();
            if(!failed && !Has("-proof") && Has("-coast")!=OrbitMenu.InertialEVA)
            {
                yield return Click(gate.transform.Find("Navigation/Settings"));
                yield return Click(InMenu("Settings/More6"));
                Check(Has("-coast")==OrbitMenu.InertialEVA,"inertia mode "+OrbitMenu.InertialEVA);
                yield return Tap(Key.Escape);
            }
            if(!failed && !Has("-proof") && Application.isBatchMode) yield return Sample("briefing");
            if(Has("-brief") || failed)
            {
                Log(failed?"END WITH FAILURES":"FINISHED");
                yield return new WaitForSecondsRealtime(.45f);
                Application.Quit(failed?1:0);
                yield break;
            }
            yield return Click(GameObject.Find("Btn_Start").transform);
            if(Has("-rails") && opening && opening.Opening)
            {
                yield return Await(()=>opening.Release>.89f,7,"gloves raised");
                yield return null;
                Check(FindObjectOfType<OrbitCrew>().Visible,"sleeves visible during wake");
                Snap("raised");
                CrewView("raised");
            }
            else if(Has("-proof") && opening && opening.Opening)
            {
                yield return new WaitForSecondsRealtime(2.58f);
                Snap("wake");
                yield return Tap(Key.Space);
            }
            yield return Await(()=>mission.IsMissionRunning,12,"wake complete");
            yield return new WaitForSecondsRealtime(.55f);
            Check(mission.IsMissionRunning && mission.FullPatrol,"menu starts full patrol");
            int requested=Has("-shift2")?2:Has("-shift1")?1:0;
            for(int k=0;k<requested && !failed;k++)
            {
                yield return Tap(Key.Escape);
                yield return Click(InMenu("Pause/ToHome"));
                yield return Click(InMenu("Confirm/Confirm"));
                Check(OrbitMenu.Current.HomeVisible && !mission.IsMissionRunning,"next shift handover "+k);
                yield return Click(GameObject.Find("Btn_Start").transform);
                yield return Await(()=>mission.IsMissionRunning,8,"shift ready");
                yield return new WaitForSecondsRealtime(.42f);
            }
            Check(mission.Shift.Variant==requested,"running shift "+requested);
            if(!failed && Has("-proof")) yield return FieldProof();
            if(!failed && !Has("-local")) yield return Play();
            if(!failed && Has("-proof") && !Has("-local")) yield return ReturnProof();
            yield return new WaitForSecondsRealtime(.45f);
            Log(failed?"END WITH FAILURES":"FINISHED");
            Application.Quit(failed?1:0);
        }

        Transform InMenu(string path)
        {
            var shell=GameObject.Find("Orbit / flight menu");
            if(!shell)
            {
                foreach(var c in FindObjectsOfType<Canvas>()) if(c.name=="Orbit / flight menu") shell=c.gameObject;
            }
            return shell?shell.transform.Find(path):null;
        }
        IEnumerator Guard(string what)
        {
            var start=Eye.position;
            var heading=Eye.rotation;
            float time=mission.ElapsedSeconds;
            Keys(Key.W,Key.LeftShift,Key.D,Key.V,Key.E,Key.P,Key.N,Key.Tab,Key.Digit1,Key.H);
            MouseInput(false,true,new Vector2(446,-172));
            yield return new WaitForSecondsRealtime(.66f);
            Keys();MouseInput();
            yield return new WaitForSecondsRealtime(.18f);
            Check(Vector3.Distance(Eye.position,start)<.002f && Quaternion.Angle(Eye.rotation,heading)<.12f,what+" held flight and look input blocked");
            Check(!desk.IsCursorLocked && !desk.HeldProp && Mathf.Abs(time-mission.ElapsedSeconds)<.01f,what+" clock and cursor stable");
            Snap(what+"-guard");
        }
        IEnumerator MenuProof()
        {
            var menu=OrbitMenu.Current;
            Check(menu && menu.HomeVisible,"dedicated main screen");
            if(failed) yield break;
            yield return Guard("menu");
            if(Has("-keys"))
            {
                // The input isolation probe above includes Tab, which already selects row one.
                Check(EventSystem.current.currentSelectedGameObject && EventSystem.current.currentSelectedGameObject.name=="Btn_Start","Tab starts focus on patrol");
                yield return Tap(Key.DownArrow);yield return Tap(Key.DownArrow);
                Check(EventSystem.current.currentSelectedGameObject && EventSystem.current.currentSelectedGameObject.name=="Guide","keyboard focus on guide");
                Snap("focus");
                yield return Tap(Key.Enter);
                Check(menu.ActivePage=="Controls","keyboard guide");
                yield return Tap(Key.RightArrow);yield return Tap(Key.Escape);
                Check(menu.HomeVisible,"keyboard guide returns");
                if(failed) yield break;
            }
            var home=FindObjectOfType<HoloUIManager>().welcomePanel.transform;
            yield return Click(home.Find("Navigation/Guide"));
            Check(menu.ActivePage=="Controls","open guide");
            if(failed) yield break;
            for(int n=0;n<5 && !failed;n++)
            {
                string part=InMenu("Guide/Part").GetComponent<TMPro.TMP_Text>().text;
                Check(part.StartsWith((n+1).ToString("00")) && part.EndsWith("05"),"guide "+part);
                Snap("guide"+n);
                if(n<4) yield return Click(InMenu("Guide/Next"));
            }
            yield return Click(InMenu("Guide/Back"));
            yield return Click(home.Find("Navigation/Settings"));
            Check(menu.ActivePage=="Settings","open settings");
            if(failed) yield break;
            Snap("settings");
            if(Has("-coast")!=OrbitMenu.InertialEVA)
                yield return Click(InMenu("Settings/More6"));
            Check(Has("-coast")==OrbitMenu.InertialEVA,"inertia mode "+OrbitMenu.InertialEVA);
            if(Has("-coast")) Snap("inertia");
            bool first=FlightControlVoice.Instance.SubtitlesEnabled;
            yield return Click(InMenu("Settings/More2"));
            Check(FlightControlVoice.Instance.SubtitlesEnabled!=first,"subtitles change");
            yield return Click(InMenu("Settings/Less2"));
            Check(FlightControlVoice.Instance.SubtitlesEnabled==first,"subtitles restored");
            yield return Tap(Key.Escape);
            yield return Click(home.Find("Navigation/Exit"));
            Check(menu.ActivePage=="Quit","exit is guarded");
            if(failed) yield break;
            Snap("confirm");
            yield return Click(InMenu("Confirm/Cancel"));
            Check(menu.HomeVisible,"cancel exit");
            yield return new WaitForSecondsRealtime(.35f);
            Snap("home");
        }
        IEnumerator LookDown(string prefix)
        {
            yield return Point(Eye.position+Vector3.down*2+Vector3.back*.15f);
            yield return new WaitForSecondsRealtime(.46f);
            var crew=FindObjectOfType<OrbitCrew>();
            Check(crew && crew.Visible,prefix+" avatar visible");
            if(crew) Log("pose "+prefix+" eye="+Eye.position+" foot="+crew.Foot(0).position+" wrist="+crew.Wrist(0).position);
            if(prefix=="pressure") {
                var suit=FindObjectOfType<EVASuitController>();
                var mounted=suit.ConsoleMount;
                Check(suit.UsesSuitHarness && mounted && mounted.parent.name=="Orbit_EVAJacket","mounted chest console");
                if(mounted)
                    foreach(var r in mounted.GetComponentsInChildren<MeshRenderer>(true))
                        Log("gear "+r.name+" local center="+mounted.parent.InverseTransformPoint(r.bounds.center).ToString("F3")+" size="+r.bounds.size.ToString("F3"));
            }
            Snap(prefix+"-down");
            yield return null;
            yield return Point(Eye.position+Vector3.down*1.67f+Vector3.back);
            yield return new WaitForSecondsRealtime(.35f);
            Snap(prefix+"-mid");
            yield return null;
        }
        IEnumerator FieldProof()
        {
            var menu=OrbitMenu.Current;
            var board=FindObjectOfType<HoloUIManager>();
            yield return Tap(Key.Tab);
            yield return Tap(Key.Escape);
            Check(menu.Paused && Time.timeScale==0 && AudioListener.pause,"Esc pauses simulation");
            if(failed) yield break;
            Snap("pause");
            yield return Guard("pause");
            yield return Click(InMenu("Pause/Settings"));
            yield return Tap(Key.Escape);
            yield return Click(InMenu("Pause/ToHome"));
            Snap("leave");
            yield return Click(InMenu("Confirm/Cancel"));
            Check(menu.Paused,"cancel returns to pause");
            yield return Click(InMenu("Pause/Resume"));
            Check(!menu.Paused && Time.timeScale>0 && !AudioListener.pause && desk.IsCursorLocked,"resume and restore capture");
            if(failed) yield break;
            yield return Tap(Key.Tab);
            yield return LookDown("cabin");
            var motion=FindObjectOfType<StationMicroGravityPlayer>();
            if(motion.RealisticZeroGMode) yield return Tap(Key.V);
            yield return Move(new Vector3(-.34f,-.15f,.35f));
            yield return Point(board.hudPanel.transform.position);
            yield return new WaitForSecondsRealtime(.43f);
            Snap("F04");
            yield return new WaitForSecondsRealtime(.13f);
            if(Has("-drift")) yield return TrainingProof(board.hudPanel.transform);
            if(failed) yield break;
            yield return Move(new Vector3(.903f,-.127f,1.458f));
            yield return Point(new Vector3(1.32f,-.169f,1.009f));
            yield return new WaitForSecondsRealtime(.29f);
            Snap("breaker");
            yield return null;
        }
        IEnumerator TrainingProof(Transform deskLog)
        {
            var lab=deskLog.Find("DriftLab");
            var other=GameObject.Find("Orbit_MotionBench");
            var sim=mission.Shift.Training;
            int before=mission.Shift.CheckFailures;
            Check(lab && other && sim.Attempts==0 && sim.Completed==0,"two inertia screens, fresh run");
            if(failed) yield break;
            var gym=other.transform;
            Log("lab "+lab.position+" forward "+lab.forward+" gym "+gym.position+" forward "+gym.forward);
            yield return Click(deskLog.Find("Btn_Drift"));
            Check(lab.gameObject.activeInHierarchy,"open drift lab");
            if(failed) yield break;
            Snap("drift");
            yield return Click(lab.Find("Push"));
            Check(sim.Phase==ImpulseTrainer.State.Coasting && Mathf.Abs(sim.Speed-.8f)<.0001f,"48 N s / 60 kg");
            if(failed) yield break;
            yield return Click(lab.Find("Brake"));
            Check(sim.Phase==ImpulseTrainer.State.Short && sim.Completed==0 && sim.Speed==0,$"brake early {sim.Phase} v={sim.Speed:G8} x={sim.Position:F3}");
            if(failed) yield break;
            Snap("early");
            yield return Click(lab.Find("Retry"));
            yield return Click(lab.Find("Push"));
            yield return Await(()=>sim.Position>2.82f,5,"passed capture zone");
            yield return Click(lab.Find("Brake"));
            Check(sim.Phase==ImpulseTrainer.State.Long && sim.Completed==0 && sim.Position<ImpulseTrainer.Length,"brake late");
            if(failed) yield break;
            Snap("late");
            yield return Click(lab.Find("Retry"));
            yield return Click(lab.Find("Push"));
            yield return Tap(Key.Escape);
            var frozen=sim.Position;
            yield return new WaitForSecondsRealtime(.45f);
            Check(OrbitMenu.Current.Paused && Mathf.Abs(frozen-sim.Position)<.00001f,"training holds on pause");
            yield return Tap(Key.Escape);
            yield return Await(()=>sim.Position>2.32f,4,"enter green zone");
            yield return Click(lab.Find("Brake"));
            Check(sim.Completed==1 && sim.Phase==ImpulseTrainer.State.Hit && sim.Speed==0,"60 kg stopped in zone");
            if(failed) yield break;
            Snap("captured");
            yield return Click(lab.Find("Retry"));
            yield return Click(lab.Find("Close"));
            Check(!lab.gameObject.activeSelf && sim.Mass==90,"close lab with tools selected");
            yield return Move(new Vector3(-.25f,.23f,3.03f));
            yield return Point(gym.position);
            yield return new WaitForSecondsRealtime(.38f);
            Snap("gym");
            Check(gym.Find("Complete").GetComponent<TMPro.TMP_Text>().text.Contains("1 / 2") &&
                gym.Find("Values").GetComponent<TMPro.TMP_Text>().text.Contains("90 kg"),"synced gym display");
            if(failed) yield break;
            yield return Click(gym.Find("Push"));
            Check(Mathf.Abs(sim.Speed-48f/90)<.0001f && sim.Attempts==4,"gym launches heavier payload");
            if(failed) yield break;
            yield return Await(()=>sim.Position>1.91f,6,"heavy payload rolling");
            Snap("glide");
            yield return Await(()=>sim.Position>2.34f,2,"heavy payload enters green");
            yield return Click(gym.Find("Brake"));
            Check(sim.Completed==2 && sim.Speed==0 && sim.Phase==ImpulseTrainer.State.Hit &&
                before==mission.Shift.CheckFailures,"90 kg stopped, optional failures do not affect grade");
            if(failed) yield break;
            Snap("trained");
            Check(!FindObjectOfType<OrbitFinder>().CueVisible,"navigation clears both instruments");
            yield return Move(new Vector3(-.34f,-.15f,.35f));
            yield return Point(deskLog.position);
            yield return new WaitForSecondsRealtime(.32f);
            yield return Click(deskLog.Find("Btn_Drift"));
            Check(lab.gameObject.activeInHierarchy && lab.Find("Complete").GetComponent<TMPro.TMP_Text>().text.Contains("2 / 2"),
                "gym results returned to desk");
            yield return Click(lab.Find("Close"));
        }

        IEnumerator ReturnProof()
        {
            var board=FindObjectOfType<HoloUIManager>();
            yield return Click(board.welcomePanel.transform.Find("Btn_ShortPatrol"));
            Check(!mission.FullPatrol && mission.IsMissionRunning,"short mode from home");
            yield return Tap(Key.Escape);
            if(failed) yield break;
            yield return Click(InMenu("Pause/ToHome"));
            yield return Click(InMenu("Confirm/Confirm"));
            Check(!mission.IsMissionRunning && OrbitMenu.Current.HomeVisible && Time.timeScale==1,"confirmed abandon returns to title");
            Snap("returned");
        }

        IEnumerator Await(Func<bool> condition,float limit,string label)
        {
            float end=Time.realtimeSinceStartup+limit;
            while(!failed && !condition() && Time.realtimeSinceStartup<end) yield return null;
            if(!failed) Check(condition(),label);
        }

        // Minimum projected distance from a triangle to the tube axis, using
        // the actual rendered pose rather than the IK target.
        static float MeshClearance(Transform wrist,Vector3 centre,Vector3 axis)
        {
            float best=float.PositiveInfinity;
            var baked=new Mesh();
            try
            {
                foreach(var skin in wrist.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(baked);
                    var p=baked.vertices;
                    for(int i=0;i<p.Length;i++)
                        p[i]=Vector3.ProjectOnPlane(skin.transform.TransformPoint(p[i])-centre,axis);
                    var tri=baked.triangles;
                    for(int i=0;i<tri.Length;i+=3)
                    {
                        int sign=0;
                        for(int j=0;j<3;j++)
                        {
                            Vector3 a=p[tri[i+j]], b=p[tri[i+(j+1)%3]], edge=b-a;
                            float u=Mathf.Clamp01(-Vector3.Dot(a,edge)/Mathf.Max(1e-14f,edge.sqrMagnitude));
                            best=Mathf.Min(best,(a+edge*u).sqrMagnitude);
                            float side=Vector3.Dot(Vector3.Cross(a,b),axis);
                            sign+=side>0?1:side<0?-1:0;
                        }
                        if(Mathf.Abs(sign)==3) return 0;
                    }
                }
            }
            finally { Destroy(baked); }
            return Mathf.Sqrt(best);
        }

        // Compare the final glove vertices with the actual faceplate mesh's
        // local box. This also works for the rotating and scaled instruments.
        void CheckPanel(Transform group,string board)
        {
            if(!Has("-motionProbe")) return;
            var face=group.Find("Orbit_"+board);
            var avatar=FindObjectOfType<OrbitCrew>();
            if(!face || !avatar){Check(false,"missing panel "+board);return;}
            var bounds=face.GetComponent<MeshFilter>().sharedMesh.bounds;
            var support=group.GetComponent<SpaceStationVR.Stage5.Stage5Strut>();
            float min=float.PositiveInfinity, post=float.PositiveInfinity;
            var first=support?support.from.position:Vector3.zero;
            var line=support?support.to.position-first:Vector3.zero;
            float length=line.magnitude;
            var axis=line.normalized;
            var baked=new Mesh();
            try
            {
                for(int side=0;side<2;side++)
                    foreach(var skin in avatar.Wrist(side).GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        skin.BakeMesh(baked);
                        foreach(var v in baked.vertices)
                        {
                            var world=skin.transform.TransformPoint(v);
                            var local=face.InverseTransformPoint(world);
                            var closest=face.TransformPoint(bounds.ClosestPoint(local));
                            min=Mathf.Min(min,(closest-world).magnitude);
                            if(!support) continue;
                            var offset=world-first;
                            float along=Mathf.Clamp(Vector3.Dot(offset,axis),0,length);
                            post=Mathf.Min(post,(offset-axis*along).magnitude-support.radius);
                        }
                    }
            }
            finally { Destroy(baked); }
            Check(min>.001f && !float.IsInfinity(min),$"{board} glove clearance {min*1000:F1} mm");
            Log($"{board} post endpoints {first:F3} to {first+line:F3}");
            Check(support && length>.05f && post>.001f && !float.IsInfinity(post),
                $"{board} glove to load-bearing post {post*1000:F1} mm");
        }

        // Sample the incoming and departing gloves during the stroke, not just
        // at the two seated poses. Ignore the extension of the tube past its ends.
        sealed class StrokeSamples
        {
            public float min=1,when;
            public int count;
            public void Read(Transform wrist, Vector3 point,Vector3 axis,int number,float time)
            {
                var delta=wrist.position-point;
                float half=number==4?.178f:number==5?.409f:.259f;
                if(Mathf.Abs(Vector3.Dot(delta,axis))>half || delta.sqrMagnitude>.32f*.32f) return;
                float distance=MeshClearance(wrist,point,axis);
                count++;
                if(distance<min){min=distance;when=time;}
            }
        }

        // Travel and camera framing both move the rig in coroutines. Measure
        // after the IK solve, never between the rig move and the wrist update.
        Action samplePose;
        void LateUpdate()
        {
            samplePose?.Invoke();
            if(captureStage!=null) CaptureMotion();
        }

        IEnumerator RailTrial()
        {
            var run=OrbitTraverse.Current;
            var avatar=FindObjectOfType<OrbitCrew>();
            var tie=FindObjectOfType<EVASafetyTether>();
            var drive=FindObjectOfType<EVASpaceLocomotion>();
            int last=0;
            Vector3 priorPoint=default,priorAxis=default;
            int priorRail=0;
            bool sample=Has("-motionProbe");
            bool branches=Has("-branches");
            var route=FindObjectOfType<OrbitFinder>();
            if(Has("-routeCheck")) yield return Tap(Key.N);
            Log("tether base="+tie.OriginPosition.ToString("F3")+" spawn="+FindObjectOfType<EVAAirlockSequence>().InteriorReturnPoint.position);
            bool railOnly=Has("-noPack") || Has("-depleteN2");
            int[] order=railOnly && !branches?new[]{1,2,3,4,5,6,7,8}:branches?new[]{1,2,3,4,9,10,9,4,11,12,11,4,5,6,7,8}:new[]{1,2,3};
            for(int step=0;step<order.Length && !failed;step++)
            {
                int i=order[step];
                CaptureStage("rail"+i);
                var rail=GameObject.Find("EVA_Handrail_"+i.ToString("D2")).GetComponent<EVAHandrail>();
                OrbitTraverse.Contact(rail,out var point,out var tangent,out var normal);
                yield return Point(point);
                yield return new WaitForSecondsRealtime(.25f);
                if(Has("-routeCheck"))
                {
                    Log($"guide current {i:D2}, offer {route.SuggestedRail:D2} at {Eye.position:F2}");
                    if(step<=3 || i>=5 && i<=7)
                        Check(route.Navigating && route.CueVisible && route.SuggestedRail==i,"next reachable grip "+i.ToString("D2"));
                }
                Snap("gold"+i+"at"+step);
                if(Has("-probePose"))
                {
                    var ray=new Ray(Eye.position,Eye.forward);
                    var held=new List<Renderer>();
                    foreach(var mr in FindObjectsOfType<Renderer>())
                    {
                        if(!mr.enabled || !mr.bounds.IntersectRay(ray,out float hit) || hit>.46f || !(mr is MeshRenderer || mr is SkinnedMeshRenderer)) continue;
                        Log($"near {i} {mr.name} centre {mr.bounds.center:F2} entry {hit:F3}");
                        if(mr.transform.IsChildOf(avatar.transform) && mr.name.StartsWith("Orbit_"))
                            held.Add(mr);
                    }
                    if(held.Count>0 && Application.isBatchMode)
                    {
                        try
                        {
                            foreach(var r in held) r.enabled=false;
                            Snap("compare"+i+"at"+step);
                        }
                        finally { foreach(var r in held) if(r) r.enabled=true; }
                    }
                }
                var start=Eye.position;
                Log($"rail view {i} at {start:F3} target {point:F3} normal distance {Vector3.Dot(start-point,normal):F3} range {(start-point).magnitude:F3} hit {desk.HoveredColliderForTests?.name}");
                int seats=run.Seats;
                if(Has("-brakeProbe") && step==0)
                {
                    MouseInput(true);
                    yield return null;
                    MouseInput();
                    yield return new WaitForSecondsRealtime(.42f);
                    Check(run.Moving,"assisted reach before brake");
                    yield return Tap(Key.C);
                    Vector3 stopped=Eye.position;
                    yield return new WaitForSecondsRealtime(.21f);
                    Check(!run.Moving && !run.Latched && (Eye.position-stopped).magnitude<.001f,"brake during reach");
                    yield return Point(point);
                    yield return new WaitForSecondsRealtime(.16f);
                }
                MouseInput(true);
                yield return null;
                MouseInput();
                yield return null;
                Log("select "+i+" hit="+desk.HoveredColliderForTests?.name+" point="+point+" eye="+Eye.position+" advise="+run.Advice);
                yield return Await(()=>run.Moving,.56f,"reach for rail "+i);
                if(failed) yield break;
                bool reaches=false,holds=false;
                float end=Time.realtimeSinceStartup+10;
                float miss=0,extension=0,bend=0;
                var arriving=new StrokeSamples();
                var departing=new StrokeSamples();
                float t0=Time.time, nextSample=0;
                var hand=avatar.Wrist(run.LastHand<0?0:1);
                var other=avatar.Wrist(run.LastHand<0?1:0);
                Quaternion previous=hand.rotation;
                float peakTurn=0;
                samplePose=()=>
                {
                    if(Time.deltaTime<=0) return;
                    if(!reaches && avatar.GripWeight>.4f && avatar.Closure<.3f){ Snap("extend"+i); reaches=true; }
                    if(run.Latched)
                    {
                        miss=Mathf.Max(miss,avatar.ContactError);
                        if(avatar.Closure>.93f) bend=Mathf.Max(bend,avatar.WristBend);
                        extension=Mathf.Max(extension,avatar.ElbowReach);
                        if(!holds && avatar.Closure>.93f)
                        {
                            Snap("hold"+i); holds=true;
                            if(i==1) CrewView("hold"+i);
                            float firstGap=MeshClearance(hand,point,tangent);
                            Check(firstGap>=.01645f && firstGap<.022f,$"rail {i} contact radius {firstGap*1000:F2} mm");
                            Log("rail "+i+" wrist="+avatar.Wrist(run.LastHand<0?0:1).position+" palm="+avatar.Palm+" eye="+Eye.position);
                        }
                    }
                    if(!sample) return;
                    float t=Time.time-t0;
                    peakTurn=Mathf.Max(peakTurn,Quaternion.Angle(previous,hand.rotation));
                    previous=hand.rotation;
                    if(t<nextSample) return;
                    nextSample=t+.021f;
                    arriving.Read(hand,point,tangent,i,t);
                    if(priorRail>0 && t<.65f) departing.Read(other,priorPoint,priorAxis,priorRail,t);
                };
                bool checkSideLook=Has("-jointProbe") && step<2;
                while(run.Moving && Time.realtimeSinceStartup<end)
                {
                    if(checkSideLook && run.Latched)
                    {
                        checkSideLook=false;
                        // A real mouse turn interrupts automatic framing during the pull.
                        yield return Point(Eye.position+Quaternion.Euler(26,180+run.LastHand*55,0)*Vector3.forward);
                        yield return new WaitForSecondsRealtime(.14f);
                        Snap("pullSide"+i);
                        CrewView("pullSide"+i);
                        int sideIndex=run.LastHand<0?0:1;
                        var upper=avatar.UpperArm(sideIndex);
                        var fore=avatar.Forearm(sideIndex);
                        float margin=SleeveMargin(upper,fore);
                        float seam=Vector3.Distance(upper.TransformPoint(0,-.31f,0),fore.position);
                        Check(margin>0 && seam<.001f && avatar.SleeveError(sideIndex)<.001f,
                            $"rail {i} manual turn during pull, aim margin {margin:F3} m, elbow seam {seam:F4} m");
                    }
                    yield return null;
                }
                yield return null;
                samplePose=null;
                if(sample) Log($"sweep {priorRail}->{i} in {arriving.min*1000:F2} mm at {arriving.when:F3} s out {departing.min*1000:F2} mm at {departing.when:F3} s n={arriving.count}+{departing.count} step={peakTurn:F1}");
                if(sample) Check(arriving.count>0 && arriving.min>=.01645f &&
                    (priorRail==0 || departing.count>0 && departing.min>=.01645f),$"gloves clear during transfer {priorRail}->{i}");
                priorPoint=point;priorAxis=tangent;priorRail=i;
                Check(bend<22f,$"rail {i} peak wrist bend {bend:F1} degrees");
                Check(holds && reaches && run.Latched && !run.Moving && run.Seats==seats+1 && run.LastHand!=last &&
                    (Eye.position-start).magnitude>.22f && miss<.014f && extension<.687f && run.Peak<1.15f && !tie.IsClamped,
                    $"stroke {i} hand {run.LastHand} gap {miss:F4} m arm {extension:F3} m moved {(Eye.position-start).magnitude:F2} m peak {run.Peak:F3} m/s line {tie.CurrentDistance:F2} m");
                last=run.LastHand;
                float gap=MeshClearance(avatar.Wrist(run.LastHand<0?0:1),point,tangent);
                Check(gap>=.01645f && gap<.021f,$"rail {i} nearest glove surface {gap*1000:F2} mm from axis");
                Snap("latched"+i);
                yield return null;
                if(Has("-jointProbe") && step<2) yield return InspectRailTurns(avatar,i);
                if(i==7)
                {
                    Check(run.Latched && avatar.ContactError<.014f && avatar.WristBend<22f,"rail 07 climbing grip");
                }
            }
            if(Has("-routeCheck")) yield return Tap(Key.N);
            if(failed) yield break;
            if(Has("-interrupt"))
            {
                yield return Tap(Key.Escape);
                Vector3 held=Eye.position;
                yield return new WaitForSecondsRealtime(.5f);
                Check(OrbitMenu.Current.Paused && Vector3.Distance(held,Eye.position)<.001f && run.Latched,"hold through pause");
                yield return Tap(Key.Escape);
                yield return null;
            }
            if(railOnly)
            {
                yield return new WaitForSecondsRealtime(.22f);
                Snap("transferPrompt");
                Check(run.NearDockRail && !drive.IsJetpackEnabled,"08 hand-over available without jetpack");
                if(Has("-b4Probe"))
                {
                    var dockBtn=FindObjectOfType<EVAStage4Controller>().ArmDockControl;
                    // Mis-aim into open sky must never dock.
                    yield return Point(Eye.position+Vector3.up*2f);
                    yield return new WaitForSecondsRealtime(.12f);
                    MouseInput(true); yield return null; MouseInput(); yield return null;
                    Check(!run.Moving,"mis-aim near 08 rail never docks");
                    // Aim directly at ArmDockControl and Left Click WITHOUT pressing F (B4-03).
                    yield return Click(dockBtn,true);
                    Check(run.Moving,"B4-03 primary click begins hand-over without F");
                }
                else
                {
                    yield return Tap(Key.F);
                    Check(run.Moving,"F begins hand-over");
                }
                yield return Await(()=>!run.Moving,6,"transfer complete");
                yield return null;
                var button=FindObjectOfType<EVAStage4Controller>().ArmDockControl;
                Log($"dock eye={Eye.position:F3} button={button.position:F3} distance={Vector3.Distance(button.position,Eye.position):F3}");
                Snap("approachDock");
                Check(!drive.IsJetpackEnabled && Vector3.Angle(Eye.forward,button.position-Eye.position)<12,"facing lock key, pack off");
                yield break;
            }
            var origin=Eye.position;
            CaptureStage("coast");
            yield return Tap(Key.Space);
            float fast=drive.CurrentVelocity.magnitude;
            Snap("castoff");
            yield return new WaitForSecondsRealtime(.56f);
            if(Has("-handsOn")) Snap("momentum");
            float after=drive.CurrentVelocity.magnitude;
            bool accurate=Has("-coast")?Mathf.Abs(after-fast)<.002f:after<fast*.65f;
            Check(!run.Latched && !run.Releasing && fast>.25f && accurate &&
                Vector3.Distance(origin,Eye.position)>.15f,$"release inertia={OrbitMenu.InertialEVA} {fast:F3} to {after:F3} m/s");
            yield return Tap(Key.C);
            Check(drive.CurrentVelocity.magnitude<.01f,"brake after release");
            if(failed) yield break;
            if(branches)
            {
                yield return Point(Eye.position+Vector3.back);
                yield return Tap(Key.J);
                float until=Time.realtimeSinceStartup+8;
                Keys(Key.W);
                while(!tie.IsClamped && Time.realtimeSinceStartup<until) yield return null;
                Keys();
                Check(tie.IsClamped && tie.IsWarning && tie.CurrentDistance<=tie.MaxTetherLength+.003f,"14 m line stop "+tie.CurrentDistance.ToString("F3"));
                if(failed) yield break;
                yield return null;
                yield return LineTrial(tie);
                if(failed) yield break;
            }
            yield return Move(new Vector3(0,3.87f,5.02f));
        }

        IEnumerator LineTrial(EVASafetyTether line)
        {
            Vector3 prev=Eye.position;
            float peak=0,min=100f,cordGap=100f,skinGap=100f;
            int frames=0;
            bool heardReel=false;
            var evaAudio=FindObjectOfType<EVAAudioAtmosphere>();
            float end=Time.realtimeSinceStartup+17;
            Keys(Key.B); yield return null; Keys();
            Check(line.IsReeling,"reel engaged");
            while(line.IsReeling && Time.realtimeSinceStartup<end)
            {
                if(evaAudio && evaAudio.IsReelAudioPlaying) heardReel=true;
                if(Time.deltaTime>.0001f) peak=Mathf.Max(peak,Vector3.Distance(prev,Eye.position)/Time.deltaTime);
                prev=Eye.position;
                min=Mathf.Min(min,new Vector2(prev.x,prev.y).magnitude-EVASpaceLocomotion.HullEnvelope(prev.z));
                cordGap=Mathf.Min(cordGap,line.LineClearance);
                skinGap=Mathf.Min(skinGap,OrbitShell.Radius(prev)-OrbitShell.Skin(prev));
                if(++frames==30)
                {
                    Snap("reel"+Mathf.RoundToInt(line.CurrentDistance));
                    if(Has("-interrupt"))
                    {
                        yield return Tap(Key.Escape);
                        var stop=Eye.position;
                        float cord=line.CurrentDistance;
                        yield return new WaitForSecondsRealtime(.38f);
                        Check(line.IsReeling && OrbitMenu.Current.Paused && (stop-Eye.position).sqrMagnitude<1e-7f &&
                            Mathf.Abs(cord-line.CurrentDistance)<.001f,"reel holds through pause");
                        yield return Tap(Key.Escape);
                        prev=Eye.position;
                    }
                }
                yield return null;
            }
            Log($"line path clearance {cordGap:F3} m after reel {line.ActualLineLength:F3} m eye above fitted shell {skinGap:F3} m visorGap {line.MinVisorClearance:F3} m");
            Check(cordGap>.02f && skinGap>.13f,"reel clears barrel bands");
            Check(heardReel && (!evaAudio || !evaAudio.IsReelAudioPlaying),"B3-06 metallic reel audio synchronized");
            Check(!line.IsReeling && line.CurrentDistance<1.6f && !line.IsWarning && min>.24f && peak<1.92f,
                $"reel to platform {line.CurrentDistance:F3} m peak {peak:F3} m/s min clearance {min:F3} m");
        }

        IEnumerator Expedition()
        {
            var record=FindObjectOfType<OrbitRecorder>();
            yield return Await(()=>record.Available,4,"research enabled");
            if(failed) yield break;
            Check(mission.Shift.EarthMission!=Has("-sprout"),"science "+mission.Shift.Subject);
            if(Has("-b4Probe"))
            {
                // B4-02: H manual & P viewfinder Esc single-layer dismissal + V/Space isolation while aiming.
                yield return Tap(Key.H);
                Check(desk.HelpOpen,"B4-02 H opens manual");
                yield return Tap(Key.Escape);
                Check(!desk.HelpOpen && !OrbitMenu.Current.Paused,"B4-02 Esc closes manual without pausing");
                yield return Tap(Key.P);
                Check(record.Aiming,"B4-02 viewfinder open");
                var motionCheck=FindObjectOfType<StationMicroGravityPlayer>();
                bool prevMode=motionCheck && motionCheck.RealisticZeroGMode;
                yield return Tap(Key.V);
                yield return Tap(Key.Space);
                Check(record.Aiming && (!motionCheck || motionCheck.RealisticZeroGMode==prevMode),"B4-02 V and Space blocked during viewfinder");
                yield return Tap(Key.Escape);
                Check(!record.Aiming && !OrbitMenu.Current.Paused,"B4-02 Esc closes viewfinder without pausing");
            }
            if(!Has("-skipPhoto"))
            {
                if(Has("-sprout"))
                {
                    yield return Move(record.PhotoSpot);
                    if(failed) yield break;
                }
                yield return Point(record.Target);
                yield return Tap(Key.P);
                Check(record.Aiming,"photo frame");
                Snap("expose");
                yield return Await(()=>mission.Shift.FieldRecord && record.Photograph,3,"photo in memory");
                if(failed) yield break;
            }
            var air=FindObjectOfType<EVAAirlockSequence>();
            var suit=FindObjectOfType<EVASuitController>();
            var gear=GameObject.Find("EVA_Suit_Equip_Trigger").transform;
            var helmet=GameObject.Find("EVA_Helmet_Prop").transform;
            var vent=GameObject.Find("EVA_Btn_Depressurize").transform;
            var exit=GameObject.Find("EVA_ExitControl").transform;
            yield return Move(new Vector3(.21f,-.12f,8.47f));
            if(failed) yield break;
            yield return Click(gear,true);
            yield return Await(()=>suit.IsSuitWorn && !suit.IsHelmetOn,2,"equip suit");
            if(failed) yield break;
            yield return new WaitForSecondsRealtime(1.08f);
            yield return Move(new Vector3(.25f,.27f,8.41f));
            yield return Click(helmet,true);
            yield return Await(()=>suit.IsHelmetOn,2,"latch helmet");
            if(failed) yield break;
            yield return Move(new Vector3(-.38f,.14f,8.34f));
            if(failed) yield break;
            if(Has("-proof")) yield return LookDown("pressure");
            yield return Point(vent.position+Vector3.up*.14f);
            Snap("controls");
            if(Has("-p1"))
            {
                var console=GameObject.Find("Orbit_LockConsole").transform;
                var basePoint=console.TransformPoint(0,-.56f,.21f);
                Engineer("pressure-id",basePoint+console.forward*.48f,basePoint,38);
                CaptureStage("hatch");
            }
            yield return Click(vent);
            yield return Await(()=>air.CurrentState==EVAAirlockState.Depressurizing,1,"vent reached");
            float maxSuitJump=0f;
            if(Has("-b3Probe"))
            {
                var hudProbe=FindObjectOfType<EVAWristAndHelmetHUD>();
                float prevSuit=hudProbe.SuitPressureKpa;
                float startSuit=prevSuit;
                float endVent=Time.realtimeSinceStartup+16f;
                while(air.CurrentState==EVAAirlockState.Depressurizing && Time.realtimeSinceStartup<endVent)
                {
                    float now=hudProbe.SuitPressureKpa;
                    maxSuitJump=Mathf.Max(maxSuitJump,Mathf.Abs(now-prevSuit));
                    prevSuit=now;
                    yield return null;
                }
                Check(air.CurrentState==EVAAirlockState.DepressurizedIndoors && maxSuitJump<.35f &&
                    hudProbe.SuitPressureKpa>=39.4f && hudProbe.SuitPressureKpa<=40.7f,
                    $"B3-02 continuous suit pressure depressurize {startSuit:F2}->{hudProbe.SuitPressureKpa:F2} kPa maxJump={maxSuitJump:F3}");
            }
            else yield return Await(()=>air.CurrentState==EVAAirlockState.DepressurizedIndoors,16,"vent complete");
            if(failed) yield break;
            yield return Move(new Vector3(0,.15f,8.94f));
            if(failed) yield break;
            if(Has("-proof"))
            {
                yield return Point(new Vector3(0,1.2f,7.97f));
                yield return new WaitForSecondsRealtime(.35f);
                Snap("ladder");
            }
            yield return Point(exit.position);
            Snap("hatch");
            float doorGap=float.MaxValue;
            if(Has("-p1"))
            {
                var well=GameObject.Find("Orbit_ZenithWell").transform;
                var leaf=well.parent.Find("Knuckle/Orbit_HatchLeaf");
                samplePose=()=>
                {
                    var p=leaf.InverseTransformPoint(Eye.position);
                    var nearest=Vector2.ClampMagnitude(new Vector2(p.x,p.y),.55f);
                    var local=new Vector3(nearest.x,nearest.y,Mathf.Clamp(p.z,-.1f,.15f));
                    doorGap=Mathf.Min(doorGap,Vector3.Distance(Eye.position,leaf.TransformPoint(local))-.15f);
                    var shoe=new Vector3(Mathf.Clamp(p.x,.36f,.58f),Mathf.Sign(p.y)*Mathf.Clamp(Mathf.Abs(p.y),.27f,.35f),Mathf.Clamp(p.z,0,.13f));
                    doorGap=Mathf.Min(doorGap,Vector3.Distance(Eye.position,leaf.TransformPoint(shoe))-.15f);
                };
                // Project the outside circle of the opened leaf into the actual player view.
                int hit=0,centre=0;
                for(int y=0;y<90;y++) for(int x=0;x<160;x++)
                {
                    var ray=cam.ViewportPointToRay(new Vector3((x+.5f)/160,(y+.5f)/90));
                    if(!new Plane(leaf.forward,leaf.position).Raycast(ray,out float t)) continue;
                    if(leaf.InverseTransformPoint(ray.GetPoint(t)).sqrMagnitude>.547f*.547f) continue;
                    hit++;
                    if(x>=40 && x<120 && y>=22 && y<68) centre++;
                }
                Log($"P1 hatch disc {hit}/14400, central {centre}/3680, travel {air.HatchTravel:F3}");
                Check(centre==0 && hit<2304 && air.HatchTravel>.99f,"P1 open hatch clears centre and covers under 16 percent");
            }
            if(Has("-rungs"))
            {
                yield return Point(OrbitAirlock.Rung(2));
                yield return new WaitForSecondsRealtime(.13f);
                Log("rung target "+desk.HoveredColliderForTests?.name);
                Check(desk.HoveredColliderForTests && desk.HoveredColliderForTests.GetComponentInParent<EVAHandrail>(),"ladder hit on sleeve");
                if(failed) yield break;
                MouseInput(true);yield return null;MouseInput();yield return null;
            }
            else yield return Click(exit);
            if(Has("-proof"))
            {
                var climb=OrbitTraverse.Current;
                for(int n=1;n<=3 && !failed;n++)
                {
                    int expected=n;
                    yield return Await(()=>climb && climb.Steps>=expected,4,"ladder grip "+n);
                    if(n==2 && Has("-interrupt"))
                    {
                        yield return Tap(Key.Escape);
                        var stoppedAt=Eye.position;
                        yield return new WaitForSecondsRealtime(.4f);
                        Check(OrbitMenu.Current.Paused && Vector3.Distance(stoppedAt,Eye.position)<.001f,"freeze on ladder");
                        yield return Tap(Key.Escape);
                    }
                    yield return new WaitForSecondsRealtime(.123f);
                    var avatar=FindObjectOfType<OrbitCrew>();
                    Log("step "+n+" eye="+Eye.position+" look="+Eye.forward+" hand="+avatar.Lead+
                        " seat="+avatar.GripPoint+" wrist="+avatar.Wrist(avatar.Lead<0?0:1).position+
                        " gap="+avatar.ContactError+" weight="+avatar.GripWeight);
                    Snap("step"+n);
                }
            }
            yield return Await(()=>air.IsOutside,9,"EVA via hatch");
            if(Has("-p1"))
            {
                samplePose=null;
                Check(doorGap>0 && doorGap<float.MaxValue,$"P1 head to open hatch {doorGap:F3} m");
                CaptureStage(null);
            }
            if(failed) yield break;
            yield return new WaitForSecondsRealtime(.8f);
            if(Has("-p1")) InspectExterior();
            if(Has("-proof"))
            {
                Log("hatch eye="+Eye.position+" fwd="+Eye.forward);
                foreach(var rail in FindObjectsOfType<EVAHandrail>())
                {
                    OrbitTraverse.Contact(rail,out var pos,out var tangent,out var normal);
                    var c=rail.GetComponent<Collider>();
                    var r=rail.GetComponent<Renderer>();
                    Log("contact "+rail.name+" mesh="+(r?r.bounds.ToString("F2"):"-")+" band="+pos.ToString("F3")+
                        " along="+tangent.ToString("F2")+" normal="+normal.ToString("F2")+" trigger="+(c?c.bounds.ToString("F2"):"-"));
                }
            }
            var station=FindObjectOfType<EVAStage4Controller>();
            var points=FindObjectOfType<EVAInspectController>();
            yield return Point(new Vector3(.1f,2,-3));
            Snap("truss");
            var sky=FindObjectOfType<OrbitSky>();
            Check(sky && sky.ExteriorKeyAligned,"EVA key and solar ephemeris aligned");
            Engineer("sun",Eye.position,Eye.position+OrbitSky.Sun,15);
            if(Has("-dual"))
            {
                yield return Point(Eye.position+OrbitSky.Sun);
                Snap("sun-sighting");
                yield return Point(Eye.position+new Vector3(-1,-.085f,-.48f));
                Snap("orbital-dusk");
                yield return Point(new Vector3(.1f,2,-3));
            }
            Engineer("daybreak",Eye.position,Eye.position+new Vector3(.14f,.23f,-1f),38);
            Engineer("night",new Vector3(-7,5,-12),new Vector3(-8,4.8f,-12.33f),69);
            var finder=FindObjectOfType<OrbitFinder>();
            yield return Tap(Key.N);
            Check(finder && finder.Navigating && finder.CueVisible,"EVA route");
            Snap("route");
            yield return Tap(Key.N);
            Check(finder.Hidden,"EVA route disabled");
            if(Has("-resetReel"))
            {
                yield return Move(new Vector3(.22f,3.86f,-2.1f));
                yield return Tap(Key.T);
                yield return Click(station.ReturnNowControl);
                var lead=FindObjectOfType<EVASafetyTether>();
                yield return Await(()=>air.ReturningToPort && lead.IsReeling,2,"confirmed early return starts reel");
                if (failed) yield break;
                yield return Tap(Key.Escape);
                yield return Click(InMenu("Pause/ToHome"));
                yield return Click(InMenu("Confirm/Confirm"));
                yield return new WaitForSecondsRealtime(1.2f);
                Check(OrbitMenu.Current.HomeVisible && !air.ReturningToPort && !lead.IsReeling &&
                    !lead.IsTetherActive && !station.ReturnPromptOpen && !mission.IsMissionRunning &&
                    air.CurrentState == EVAAirlockState.PressurizedIndoors && !suit.IsSuitWorn,
                    "abandon during reel clears all return state");
                Snap("resetReel");
                yield break;
            }
            if(Has("-checkReturn"))
            {
                yield return Tap(Key.Tab);
                Check(desk.IsCursorLocked,"captured before T");
                yield return Tap(Key.T);
                Check(!desk.IsCursorLocked,"early return releases the pointer");
                Check(station.ReturnPromptOpen && station.ReturnPromptText.Contains("还剩 3 项") &&
                    air.IsOutside && !air.ReturningToPort,"T opens 0/3 confirmation");
                Snap("earlyReturn");
                var resting=Eye.position;
                Keys(Key.N,Key.J,Key.T,Key.W,Key.B);
                yield return null;
                Keys();
                yield return new WaitForSecondsRealtime(.25f);
                Check(station.ReturnPromptOpen && finder.Hidden && !air.ReturningToPort &&
                    !FindObjectOfType<EVASpaceLocomotion>().IsJetpackEnabled &&
                    !FindObjectOfType<EVASafetyTether>().IsReeling && (Eye.position-resting).magnitude<.005f,
                    "return decision isolates movement, navigation and repeated commands");
                yield return Click(station.ReturnContinueControl);
                Check(!station.ReturnPromptOpen && air.IsOutside && !air.ReturningToPort,"stay outside after T");
                if(failed) yield break;
            }
            var assist=FindObjectOfType<EVASpaceLocomotion>();
            var hudNow=FindObjectOfType<EVAWristAndHelmetHUD>();
            var tetherNow=FindObjectOfType<EVASafetyTether>();
            var crewNow=FindObjectOfType<OrbitCrew>();
            if(crewNow && crewNow.WaistRingTransform && crewNow.TetherHookTransform && tetherNow)
            {
                Check(crewNow.WaistRingTransform.gameObject.activeInHierarchy && crewNow.TetherHookTransform.gameObject.activeInHierarchy &&
                    tetherNow.HookEndpointError<.005f,"B3-05 waist ring and metallic hook linked to tether");
            }
            if(Has("-b3Probe"))
            {
                yield return Phase2BTelemetryProbe(assist,hudNow,tetherNow,crewNow);
                if(failed) yield break;
            }
            if(Has("-earlyReturn"))
            {
                yield return Tap(Key.T);
                Check(station.ReturnPromptOpen,"B4-09 early return confirmation opens");
                if(Has("-b4Probe"))
                {
                    yield return Tap(Key.Escape);
                    Check(!station.ReturnPromptOpen && !OrbitMenu.Current.Paused,"B4-02 Esc dismisses return prompt without pausing");
                    yield return Tap(Key.T);
                }
                yield return Click(station.ReturnNowControl);
                yield return Await(()=>mission.IsMissionComplete && air.CurrentState==EVAAirlockState.PressurizedIndoors,16,"early return completes shift");
                if(failed) yield break;
                yield return new WaitForSecondsRealtime(.55f);
                var earlyLog=FindObjectOfType<HoloUIManager>().GetComponent<OrbitTerminal>();
                Snap("report-early");
                Check(earlyLog && earlyLog.Signed && !earlyLog.StampVisible && earlyLog.PendingBadgeVisible &&
                    (!Has("-skipPhoto") || !earlyLog.DisplaysPhoto),
                    "B4-05/B4-09 early return uncertified, no stamp, unshot status clear");
                yield return Click(FindObjectOfType<HoloUIManager>().resultPanel.transform.Find("Btn_Menu"));
                yield return new WaitForSecondsRealtime(.65f);
                Check(!earlyLog.StampVisible && !record.Photograph && hudNow.OxygenPct>=99.5f && assist.NitrogenPct>=99.9f,
                    "early return reset clears stamp, photo, O2, N2");
                yield break;
            }
            bool usedPack=assist.IsJetpackEnabled;
            if(Has("-noPack")) assist.JetpackModeChanged+=on=>usedPack|=on;
            var still=Eye.position;
            Keys(Key.W,Key.D,Key.E,Key.LeftShift);
            yield return new WaitForSecondsRealtime(.45f);
            Keys();
            yield return null;
            float displacement=Vector3.Distance(still,Eye.position);
            Check(!assist.IsJetpackEnabled && displacement>.02f && displacement<.14f && assist.CurrentVelocity.magnitude<=.241f,
                $"slow trim with diagonal and shift {displacement:F3} m speed {assist.CurrentVelocity.magnitude:F3}");
            if(Has("-motionProbe"))
            {
                var released=Eye.position;
                yield return new WaitForSecondsRealtime(.54f);
                float coast=Vector3.Distance(released,Eye.position);
                Check(OrbitMenu.InertialEVA?coast>.10f && coast<.16f:coast>.02f && coast<.054f,
                    $"trim release {coast:F3} m inertia={OrbitMenu.InertialEVA}");
            }
            yield return Tap(Key.C);
            Check(assist.CurrentVelocity.magnitude<.001f,"trim brake");
            if(Has("-rails") || Has("-noPack")) yield return RailTrial();
            if(failed) yield break;
            if(Has("-interrupt"))
            {
                yield return Tap(Key.N);
                yield return Move(new Vector3(.22f,3.86f,-2.10f));
                yield return Point(new Vector3(.21f,3.64f,-6));
                yield return new WaitForSecondsRealtime(.32f);
                var safetyLine=FindObjectOfType<EVASafetyTether>();
                Check(safetyLine.IsWarning && finder.Navigating && finder.CueVisible,"route remains usable on amber warning "+safetyLine.CurrentDistance);
                Snap("approach");
                yield return Tap(Key.N);
            }
            if(!Has("-noPack") && !Has("-depleteN2"))
            {
                CaptureStage("approach");
                yield return Move(new Vector3(.25f,3.82f,-4.59f));
                if(failed) yield break;
                yield return Point(station.ArmDockControl.position);
            }
            yield return null;
            Check(finder.LessonDevice==1,"arm lesson");
            CaptureStage("dock");
            CheckPanel(station.ArmDockControl.parent,"FootBoard");
            if(Has("-p0"))
            {
                var brace=station.ArmDockControl.parent.GetComponent<SpaceStationVR.Stage5.Stage5Strut>();
                var pin=brace.to.position;
                var foot=brace.to.parent.position;
                Engineer("dock-support",new Vector3(-3.45f,5.36f,-6.75f),(foot+brace.from.position)*.5f,55);
                Engineer("dock-foot",foot+new Vector3(-.62f,.48f,.28f),foot,39);
                Engineer("dock-swivel",pin+new Vector3(-.40f,.31f,-.45f),pin,42);
                Engineer("dock-joint",brace.from.position+new Vector3(-.56f,.28f,-.24f),brace.from.position,44);
            }
            Snap("arm");
            CrewView("arm");
            InspectCuffs("dock");
            yield return Click(station.ArmDockControl);
            if(Has("-interrupt") && !failed)
            {
                yield return Tap(Key.Escape);
                yield return new WaitForSecondsRealtime(1.08f);
                Check(OrbitMenu.Current.Paused && !station.ArmLocked && station.ArmStatus=="对中标线中","paused alignment preserved");
                yield return Tap(Key.Escape);
            }
            yield return Await(()=>points.IsCompleted(0),3,"arm aligned");
            if(failed) yield break;
            if(Has("-noPack")) Check(station.ArmLocked && !assist.IsJetpackEnabled,"mechanical arm checkpoint without jetpack");
            if(Has("-handsOn") && !Has("-skipCargo"))
            {
                CaptureStage("cargo");
                yield return FreightTrial(station);
                if(failed) yield break;
            }
            var truss=FindObjectOfType<OrbitTruss>();
            Check(truss && truss.Connected,"rigid telescopic links installed");
            if(failed) yield break;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-ride")>=0)
            {
                var ride=FindObjectOfType<EVARoboticArmRide>();
                var safety=FindObjectOfType<EVASafetyTether>();
                Vector3 home=ride.ArmRideAnchor.position;
                float first=truss.Stroke, peak=0,travel=0;
                bool clear=true;float linePeak=0;bool linked=true;
                Vector3 footBefore=Eye.position;
                yield return Tap(Key.R);
                Check(ride.IsRiding && ride.Boarding && Vector3.Distance(footBefore,Eye.position)<.12f,"R begins a smooth transfer");
                if(failed) yield break;
                yield return Point(home+Vector3.back*.18f);
                yield return Await(()=>ride.Seating>.60f,7,"boots approaching");
                Snap("stepOn");
                if(Has("-interrupt"))
                {
                    yield return Tap(Key.Escape);
                    float locked=ride.Seating;
                    var here=Eye.position;
                    yield return new WaitForSecondsRealtime(.4f);
                    Check(OrbitMenu.Current.Paused && Mathf.Abs(locked-ride.Seating)<.0001f && (Eye.position-here).magnitude<.001f,"mount freezes");
                    yield return Tap(Key.Escape);
                }
                yield return Await(()=>ride.Seating>=1,6,"seat occupied");
                if(failed) yield break;
                var legs=FindObjectOfType<OrbitCrew>();
                yield return Point(ride.ArmRideAnchor.position+Vector3.back*.11f);
                yield return new WaitForSecondsRealtime(.28f);
                Snap("lockedFeet");
                float footGap=0;
                float timeout=Time.realtimeSinceStartup+39;
                yield return Point(new Vector3(0,2.2f,2.5f));
                bool mid=false;
                while(ride.IsRiding && Time.realtimeSinceStartup<timeout)
                {
                    peak=Mathf.Max(peak,ride.CurrentSpeed);
                    travel=Mathf.Max(travel,Mathf.Abs(first-truss.Stroke));
                    linePeak=Mathf.Max(linePeak,safety.CurrentDistance);
                    if(ride.IsRiding)
                        for(int side=0;side<2;side++)
                            footGap=Mathf.Max(footGap,Vector3.Distance(legs.Foot(side).position,ride.Ankle(side==0?-1:1)));
                    linked &= truss.Connected;
                    clear &= truss.Connected && !safety.IsClamped;
                    if(!mid && ride.Progress01>.48f)
                    {
                        Snap("scenic"); mid=true;
                        if(Has("-abortArm"))
                        {
                            yield return Tap(Key.J);
                            yield return Tap(Key.B);
                            Check(ride.IsRiding && !safety.IsReeling && !FindObjectOfType<EVASpaceLocomotion>().IsJetpackEnabled,
                                "interlocks while in restraints");
                            var from=Eye.position;
                            yield return Tap(Key.R);
                            Check(ride.Docking && ride.IsRiding && Vector3.Distance(from,Eye.position)<.1f,"no jump on early docking");
                            Snap("goHome");
                        }
                    }
                    yield return null;
                }
                Check(footGap<.035f,"restraint maximum boot deviation "+footGap.ToString("F4"));
                Log($"arm arc linked {linked} peak line {linePeak:F3} m stroke start {first:F3} m");
                Check(!ride.IsRiding && clear && mid && peak<=.451f && travel>.08f &&
                      Vector3.Distance(home,ride.ArmRideAnchor.position)<.005f,
                      "tour dock, tether, link travel "+travel.ToString("F3")+" m, peak "+peak.ToString("F3")+" m/s");
                if(failed) yield break;
            }
            CaptureStage("transfer");
            yield return Move(new Vector3(2.43f,1.69f,3.73f));
            CaptureStage("solar");
            if(failed) yield break;
            yield return Point(Eye.position+new Vector3(.58f,-.60f,.56f));
            yield return null;
            Check(finder.LessonDevice==2,"solar lesson");
            CheckPanel(station.SolarGroupTransform,"ArrayBoard");
            yield return new WaitForSecondsRealtime(.36f);
            Snap("solar");
            FrameMeter(station.SolarGroupTransform,OrbitArray.PanelSize.x,OrbitArray.PanelSize.y);
            CrewView("solar");
            InspectCuffs("solar");
            yield return Tap(Key.K);
            Check(finder.LessonDevice==0,"hide lesson");
            yield return Tap(Key.K);
            Check(finder.LessonDevice==2,"restore lesson");
            yield return FollowSun(station);
            if(failed) yield break;
            Check(mission.Shift.Tracking && OrbitShift.SolarOutput(0)==120 && Mathf.Abs(OrbitShift.SolarOutput(60)-60)<.01f,"solar angle");
            Snap("solarAligned");
            if(failed) yield break;
            yield return Click(station.SolarAControl);
            if(Has("-interrupt") && !failed)
            {
                yield return Tap(Key.Escape);
                yield return new WaitForSecondsRealtime(1.5f);
                Check(OrbitMenu.Current.Paused && station.SolarReading && !points.IsCompleted(1),"paused solar reading preserved");
                yield return Tap(Key.Escape);
            }
            yield return Await(()=>points.IsCompleted(1),3,"main bus");
            if(failed) yield break;
            CaptureStage("returnCoast");
            yield return Move(new Vector3(2.10f,3.45f,4.68f));
            yield return Move(new Vector3(-1.38f,3.99f,.646f));
            if(failed) yield break;
            CaptureStage("thermal");
            yield return CoolingTrial(station,points,finder);
            CloseCapture();
            if(failed) yield break;
            yield return Tap(Key.V);
            yield return new WaitForSecondsRealtime(.35f);
            Snap("wrist");
            if(Has("-b4Probe"))
            {
                // B4-02: Esc stows wrist HUD without opening pause menu.
                Check(desk.WristUp,"B4-02 V raises wrist outdoors");
                yield return Tap(Key.Escape);
                Check(!desk.WristUp && !OrbitMenu.Current.Paused,"B4-02 Esc stows wrist without pausing");
                yield return Tap(Key.V);
                yield return new WaitForSecondsRealtime(.20f);
            }
            if(Has("-handsOn"))
            {
                var voice=FlightControlVoice.Instance;
                foreach(var id in new[]{"power","air","root","arm","solar","heat","suit","tether"})
                {
                    string line="lab_"+id;
                    var audio=Resources.Load<AudioClip>("FlightControl/"+line);
                    Check(audio && audio.length>2 && voice.CountInHistory(line)<=1 &&
                        (id=="tether" && (Has("-noPack") || Has("-depleteN2")) || voice.HasLine(line)),"lesson audio "+line);
                }
            }
            var tether=FindObjectOfType<EVASafetyTether>();
            if(Has("-checkReturn") || Has("-returnKey"))
            {
                if(Has("-returnKey"))
                {
                    yield return Tap(Key.V);
                    yield return Tap(Key.T);
                }
                else
                {
                    var b=GameObject.Find("Btn_EVA_Return");
                    yield return Click(b?b.transform:null);
                }
                yield return Await(()=>air.ReturningToPort && tether.IsReeling,1.5f,"3/3 remote return via "+(Has("-returnKey")?"T":"wrist"));
                if(failed) yield break;
                Check(!desk.WristUp && !GameObject.Find("EVA_WristHUD_Canvas"),"wrist stowed before reeling");
                yield return Tap(Key.T);
                yield return Tap(Key.J);
                Check(air.IsOutside && tether.IsReeling && !station.ReturnPromptOpen &&
                    !FindObjectOfType<EVASpaceLocomotion>().IsJetpackEnabled,"return command and jet lock during approach");
                Snap("toPort");
                yield return Await(()=>!air.IsOutside && !tether.IsReeling && !air.ReturningToPort,16,"dock before repressurization");
                if(failed) yield break;
            }
            else
            {
                yield return Tap(Key.V);
                yield return LineTrial(tether);
                if(failed) yield break;
                yield return new WaitForSecondsRealtime(.55f);
                yield return Click(station.ReturnTarget,true);
            }
            if(Has("-noPack")) Check(!usedPack && assist.NitrogenPct>=99.9f,"no jetpack activation throughout exterior route");
            Log($"EVA telemetry summary burn={assist.TotalJetpackBurnSeconds:F2}s N2={assist.NitrogenPct:F1}% O2={hudNow.OxygenPct:F1}% HR={hudNow.HeartRateBpm} alerts={mission.Shift.SafetyAlertCount}");
            if(Has("-proof"))
            {
                var run=OrbitTraverse.Current;
                var avatar=FindObjectOfType<OrbitCrew>();
                for(int n=1;n<=3 && !failed;n++)
                {
                    yield return Await(()=>run.Descending && run.ReturnSteps==n,3,"inbound rung "+n);
                    yield return new WaitForSecondsRealtime(.09f);
                    Check(avatar.GripWeight>.94f && avatar.ContactError<.014f && avatar.Lead==(n==2?-1:1),
                        $"inbound grip {n} side {avatar.Lead} gap {avatar.ContactError:F4} arm {avatar.ElbowReach:F3}");
                    Check(!desk.WristUp && !GameObject.Find("EVA_WristHUD_Canvas"),"both hands free on descent "+n);
                    Snap("inbound"+n);
                    if(n==2 && Has("-interrupt"))
                    {
                        yield return Tap(Key.Escape);
                        var at=Eye.position;
                        yield return new WaitForSecondsRealtime(.35f);
                        Check(OrbitMenu.Current.Paused && (Eye.position-at).magnitude<.001f && run.ReturnSteps==n,"pause on descent");
                        yield return Tap(Key.Escape);
                    }
                }
                if(failed) yield break;
                yield return Await(()=>air.CurrentState==EVAAirlockState.Repressurizing,4,"clear ladder before repressurization");
                Check(!run.Descending && Eye.position.y<.3f,"clear hatch");
                Snap("clear");
            }
            yield return Await(()=>mission.IsMissionComplete && air.CurrentState==EVAAirlockState.PressurizedIndoors,12,"report signed");
            if(failed) yield break;
            if(Has("-depleteN2") || Has("-b3Probe"))
                Check(assist.NitrogenPct>=99.9f && hudNow.OxygenPct>=99.5f,$"B3-01/B3-07 airlock return refills N2={assist.NitrogenPct:F1}% O2={hudNow.OxygenPct:F1}%");
            yield return new WaitForSecondsRealtime(.68f);
            Snap("report");
            var terminal=FindObjectOfType<HoloUIManager>().GetComponent<OrbitTerminal>();
            float prepSec=Mathf.Max(0,mission.TotalTime-mission.EvaTime-mission.IndoorTime);
            Check(terminal && terminal.Signed && terminal.StampVisible &&
                Mathf.Abs((mission.IndoorTime+prepSec+mission.EvaTime)-mission.TotalTime)<.02f &&
                terminal.DetailText.Contains($"独立手修率 {mission.Shift.ManualPercent}%"),
                $"B4 handover card manual={mission.Shift.ManualPercent}% stars={mission.Shift.StarRating(true,mission.FixedCount,mission.CheckpointsCompleted)}");
            if(!Has("-skipPhoto"))
                Check(terminal.DisplaysPhoto && terminal.PhotoAndStampSeparated,"B4-05/B4-09 photo and signoff stamp coexist without overlap");
            if(Has("-skipCargo") && mission.Shift.IncidentTotal==0)
                Check(mission.Shift.StarRating(true,mission.FixedCount,mission.CheckpointsCompleted)==3 &&
                    terminal.ScoreText.Contains("★★★") && terminal.DetailText.Contains("不扣必做分"),
                    "B4-07 skipping optional cargo keeps 3-star zero-mistake rating");
            if(Has("-proof")) yield return Guard("report");
            var panel=FindObjectOfType<HoloUIManager>().resultPanel.transform;
            if(Has("-drift")) Check(panel.Find("Caption").GetComponent<TMPro.TMP_Text>().text.Contains("惯性 2/2"),"training on signed record");
            yield return Click(panel.Find("Btn_ReportStudy"));
            var study=panel.Find("Study").GetComponent<OrbitReview>();
            for(int i=0;i<5 && !failed;i++)
            {
                Check(study.isActiveAndEnabled && study.Topic==i,"study "+i);
                if(failed) yield break;
                Check(study.OptionCount==4 && study.Lesson.Options!=null && study.Lesson.Options.Length==4 &&
                    !string.IsNullOrEmpty(study.Lesson.Reading),"B4-04 4-option live diagnostic "+i);
                if(i==0 || i==4)
                {
                    Snap("question"+i);
                    yield return Click(study.transform.Find("Answer"+((study.Lesson.Answer+1)%study.OptionCount)));
                    Check(!mission.Shift.Studied(i),"retry without credit "+i);
                    Snap("retry"+i);
                }
                yield return Click(study.transform.Find("Answer"+study.Lesson.Answer));
                Check(mission.Shift.Studied(i),"answered "+i);
                if(i==4) Snap("review");
                yield return Click(study.transform.Find("Next"));
            }
            if(failed) yield break;
            Check(!study.isActiveAndEnabled && mission.Shift.Mastered==5,"lesson finish and score");
            Snap("signed");
            yield return Click(panel.Find("Btn_Menu"));
            yield return new WaitForSecondsRealtime(.86f);
            Check(!mission.IsMissionRunning && !mission.IsMissionComplete && !record.Photograph && !suit.IsSuitWorn &&
                !terminal.StampVisible && hudNow.OxygenPct>=99.5f && assist.NitrogenPct>=99.9f,"return to selection");
            Check(mission.Shift.Training.Attempts==0 && mission.Shift.Training.Completed==0 && mission.Shift.Training.Mass==60,"new shift clears both training panels");
            Check(mission.Shift.AssistedMask==0 && mission.Shift.HandledMask==0 &&
                !CabinPowerCascade.Instance.Done && CabinPowerCascade.Instance.FanSpeed==0,"new shift resets power bus and assistance");
            Check(station.Freight && !station.Freight.Busy && !station.Freight.Delivered &&
                !station.Freight.Laser && station.Freight.HoldSeconds==0,"new shift restores freight cradle");
            var heat=station.HeatDrive;
            Check(heat && heat.Seated && !station.ThermalOpen && !station.ThermalDone && !mission.Shift.ThermalVerified &&
                heat.Settled && Quaternion.Angle(heat.Blade(0).localRotation,Quaternion.identity)<.1f &&
                !mission.Shift.HeatMeasured && mission.Shift.ApparatusTemperature==37,"shift clears thermal motion and readings");
            Check(station.ArrayDrive.Settled && !station.SolarReading && !station.SolarStable &&
                Mathf.Abs(station.ArrayDrive.WingAngle-60)<.01f && !mission.Shift.SolarVerified,"solar drive resets on return");
            Snap("reset");
        }

        IEnumerator Play()
        {
            var motion=FindObjectOfType<StationMicroGravityPlayer>();
            var finder=FindObjectOfType<OrbitFinder>();
            yield return Tap(Key.H);
            Snap("manual");
            if(Has("-p1"))
            {
                var aim=Eye.forward;
                yield return Point(Eye.position+Quaternion.AngleAxis(32,Vector3.up)*aim);
                Snap("manual-turn");
                yield return Point(Eye.position+aim);
            }
            yield return Tap(Key.H);
            yield return Tap(Key.N);
            Check(finder && finder.Navigating,"N navigation");
            yield return Tap(Key.N);
            if(motion.RealisticZeroGMode) yield return Tap(Key.V);
            Check(!motion.RealisticZeroGMode,"V free flight");
            if(failed) yield break;
            for(int i=0;i<3;i++)
            {
                var station=StationOps.Instance.Find(i==0?"Power":i==1?"LifeSupport":"BioLab");
                var deck=station.console;
                yield return Move(i==0?new Vector3(.34f,-.12f,.32f):i==1?new Vector3(-.3f,-.12f,-2.27f):new Vector3(0,-.09f,-5.64f));
                if(failed) yield break;
                yield return Point(station.panel.transform.position-Vector3.up*.217f);
                yield return new WaitForSecondsRealtime(.25f);
                Snap(station.id);
                if(Has("-p1")) InspectCabinet(i);
                if(i==0)
                {
                    yield return Sample("power rack");
                    CheckEmergency();
                    if(failed) yield break;
                    Corridor("dark");
                    CrewView("Power");
                }
                yield return Click(deck.Key(0));
                Check(deck.LessonOpen,station.id+" lesson");
                if(failed) yield break;
                yield return Point(station.panel.transform.position);
                Snap(station.id+"-lesson");
                yield return Click(deck.Key(1));
                yield return Click(deck.Key(1));
                yield return Click(station.prop);
                Check(desk.HeldProp && desk.HeldProp.transform==station.prop,station.id+" pick up");
                if(failed) yield break;
                yield return Click(station.socket.transform,true);
                yield return new WaitForSecondsRealtime(.38f);
                Check(station.standby && !station.completed,station.id+" inserted");
                if(failed) yield break;
                yield return Point(station.panel.transform.position-Vector3.up*.18f);
                Snap(station.id+"-tune");
                var shift=mission.Shift;
                if(i==1 && !shift.Guided)
                {
                    // B1-01: confirm no target ratio or white-line spoiler in Full Patrol.
                    Check(!deck.Metric.Contains("/ "+shift.Demand) && !deck.SubText.Contains("白线") && !deck.Instruction.Contains("白线"),
                        "B1-01 L-02 hides target ratio and white line");
                    if(Has("-b1Probe"))
                    {
                        yield return B1LifeSupportProbe(deck,shift);
                        if(failed) yield break;
                    }
                }
                if(i==2 && !shift.Guided)
                {
                    // B2-02: confirm B-03 console reflects P-01 load shedding choice.
                    Check(shift.EarthMission ? deck.SubText.Contains("补光已暂卸") : deck.SubText.Contains("补光供电中"),
                        "B2-02 B-03 workstation reflects P-01 load choice");
                }
                for(int k=0;k<16 && !shift.Ready(i) && !failed;k++)
                {
                    int key=i==0?(Has("-sprout")?2:1):i==1?(shift.AirLeft<shift.Demand?0:shift.AirLeft>shift.Demand?2:1):shift.Water<shift.Low?2:0;
                    yield return Click(deck.Key(key));
                    if(i==1 && key!=1 && shift.AirLeft==shift.Demand)
                        Check(deck.Co2LampColor(0)==OrbitView.Mint && deck.Co2LampColor(1)==OrbitView.Mint,"B1-02 both CO2 lamps turn green when balanced");
                    if(i==1 && key==1) yield return new WaitForSecondsRealtime(1.8f);
                }
                Check(shift.Ready(i),station.id+" calibrated");
                if(failed) yield break;
                if(i==0) { CaptureStage("power"); StartCoroutine(ObservePower()); }
                bool doManual = Has("-mixedAssist1") ? (i == 0) : Has("-mixedAssist2") ? (i < 2) : Has("-handsOn");
                if(doManual) yield return Operate(station);
                else yield return Click(station.restart.transform,true);
                if(failed) yield break;
                yield return new WaitForSecondsRealtime(.84f);
                if(i>0) yield return Click(station.restart.transform,true);
                yield return new WaitForSecondsRealtime(.65f);
                Check(station.completed,station.id+" restored");
                if(failed) yield break;
                if(i>0)
                {
                    yield return Point(station.panel.transform.position-Vector3.up*.06f);
                    yield return new WaitForSecondsRealtime(.15f);
                }
                Snap(station.id+"-online");
                if(Has("-p1") && i==1)
                {
                    Engineer("aisle-aft",new Vector3(0,.1f,-1),new Vector3(-.3f,-.18f,-4),72);
                    Engineer("aisle-forward",new Vector3(0,.1f,-3.9f),new Vector3(-.3f,-.18f,-1),72);
                }
                if(i==2)
                {
                    var chamber=GameObject.Find("GrowthChamber");
                    var cr=chamber?chamber.GetComponentInChildren<Renderer>():null;
                    Vector3 aimPt=cr?Vector3.Lerp(cr.bounds.center,station.panel.transform.position,.42f)
                        :(station.panel.transform.position+Vector3.left*.38f-Vector3.up*.12f);
                    yield return Point(aimPt);
                    yield return new WaitForSecondsRealtime(.15f);
                    Snap("BioLab-chamber");
                }
                if(i==0)
                {
                    var bus=CabinPowerCascade.Instance;
                    yield return Await(()=>bus.Done && bus.FanSpeed>.999f,4,"three lighting banks and blower at rated speed");
                    var hardware=FindObjectOfType<OrbitHardware>();
                    InspectBreaker("closed");
                    Check(hardware && hardware.Contact(0) && hardware.Contact(3) &&
                        hardware.Contact(1)==shift.Has(OrbitShift.Grow) && hardware.Contact(2)==shift.Has(OrbitShift.Camera),
                        "four contact witnesses follow loads");
                    Check(hardware && hardware.RockerAngle(3)>18f && hardware.RockerAngle(0)>18f &&
                        hardware.RockerAngle(1)*(shift.Has(OrbitShift.Grow)?1:-1)>18f &&
                        hardware.RockerAngle(2)*(shift.Has(OrbitShift.Camera)?1:-1)>18f,"physical load switches and breaker follow bus");
                    Check(mission.cabinLights.TrueForAll(l=>l && l.intensity>=mission.normalIntensity-.001f &&
                        l.color==mission.normalColor) && bus.LitSections==3,"1216 main light intensity and colour restored");
                    Check(FlightControlVoice.Instance.CountInHistory("power_03")==1,"bus call once");
                    Corridor("lit");
                    CaptureStage(null);
                    Check(((mission.Shift.AssistedMask & 1)==0)==doManual,"breaker operation source preserved");
                    if(Has("-powerOnly")) yield break;
                }
                Check(((mission.Shift.AssistedMask & (1<<i))==0)==doManual,station.id+" truthful assist accounting");
                if(i==0 && Has("-proof"))
                {
                    yield return Move(new Vector3(.903f,-.127f,1.458f));
                    yield return Point(new Vector3(1.32f,-.169f,1.009f));
                    yield return new WaitForSecondsRealtime(.28f);
                    Snap("breaker-closed");
                    yield return Move(new Vector3(.32f,-.12f,.34f));
                }
            }
            Check(mission.IsAllFixed,"all three in one run");
            int expectedManual = Has("-mixedAssist1") ? 33 : Has("-mixedAssist2") ? 67 : (Has("-handsOn") ? 100 : 0);
            Check(mission.Shift.ManualPercent==expectedManual,"manual maintenance "+mission.Shift.ManualPercent+"%");
            yield return Move(new Vector3(0,.28f,-6.87f));
            if(failed) yield break;
            yield return Point(new Vector3(0,.47f,-8.16f));
            yield return new WaitForSecondsRealtime(4.6f);
            Check(mission.WindowOpenedThisRun,"automatic cupola dwell");
            Snap("vista");
            yield return Sample("cupola");
            yield return ObserveSky(finder);
            if(Has("-orbitOnly")) yield break;
            if(!failed) yield return Expedition();
        }
    }
}
#endif
