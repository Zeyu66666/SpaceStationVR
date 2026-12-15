using SpaceStationVR.EVA;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace SpaceStationVR.Dawn
{
    // Optional science record. The image stays in this round's memory, including the report.
    public sealed class OrbitRecorder : MonoBehaviour
    {
        StationMissionManager mission;
        EVAAirlockSequence airlock;
        Camera eye;
        bool shutterWasDown, guideWasDown;
        OrbitFinder finder;
        public bool Capturing { get; private set; }
        public bool InPosition { get; private set; }
        public float PhotoFov => mission.Shift.EarthMission ? 32f :
            Mathf.Clamp(20f/Mathf.Max(.1f,Vector3.Distance(eye.transform.position,Target)),15,44);
        public string Advice { get; private set; } = "";
        public Vector3 PhotoSpot => mission.Shift.EarthMission ? new Vector3(0,.36f,-6.35f) : new Vector3(.45f,-.27f,-5.73f);
        float dwell, promptUntil;
        public bool Aiming { get; private set; }
        public float Exposure => Mathf.Clamp01(dwell/1.05f);
        public Texture2D Photograph { get; private set; }
        public string Prompt => Time.unscaledTime < promptUntil ? prompt : "";
        string prompt;
        public bool Unlocked => mission && mission.FullPatrol && mission.IsPowerFixed && mission.Shift.Locked(0);
        public bool Available => Unlocked && !mission.Shift.FieldRecord && mission.IsMissionRunning && !mission.IsMissionComplete &&
            (mission.Shift.EarthMission ? mission.WindowFullyOpen : mission.IsBioFixed) &&
            airlock && airlock.CurrentState == EVAAirlockState.PressurizedIndoors;
        public Vector3 Target => mission.Shift.EarthMission ? new Vector3(0,.397f,-8.02f) : new Vector3(.45f,-.362f,-6.64f);

        public void Install(StationMissionManager owner, EVAAirlockSequence hatch, Camera cam)
        {
            mission=owner;
            airlock=hatch;
            eye=cam;
            mission.OnMissionResetEvent.AddListener(ResetRecord);
            finder=gameObject.AddComponent<OrbitFinder>();
            finder.Install(this,mission,airlock,eye);
        }

        void OnDestroy()
        {
            if (mission) mission.OnMissionResetEvent.RemoveListener(ResetRecord);
            ResetRecord();
        }

        void ResetRecord()
        {
            Aiming=InPosition=Capturing=false;
            Advice="";
            dwell=promptUntil=0;
            if (finder) finder.Clear();
            if (Photograph) Destroy(Photograph);
            Photograph=null;
        }

        void Say(string value)
        {
            prompt=value;
            promptUntil=Time.unscaledTime+2.7f;
        }

        public void RequestCapture()
        {
            if (!mission || !mission.FullPatrol || !mission.Shift.Running) return;
            if (!Unlocked) { Say("先在能源柜选择一项观测任务"); return; }
            if (mission.Shift.FieldRecord) { Say("观测照片已存入交班记录"); return; }
            if (!Available)
            {
                Say(mission.Shift.EarthMission ? "等穹顶打开后，在窗前拍地球" : "先启动培养盒，在实验台拍幼苗");
                return;
            }
            dwell=promptUntil=0;
            Aiming=!Aiming;
            if (!Aiming) Say("已收起取景框");
        }

        void Update()
        {
            if (OrbitMenu.Blocked || !mission || !eye || !mission.Shift.Running) return;
            bool pressed = Keyboard.current!=null && Keyboard.current.pKey.isPressed;
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b)) pressed |= b;
            if (pressed && !shutterWasDown && airlock && airlock.CurrentState==EVAAirlockState.PressurizedIndoors) RequestCapture();
            shutterWasDown=pressed;
            bool guide = Keyboard.current!=null && Keyboard.current.nKey.isPressed;
            if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool a)) guide |= a;
            if (guide && !guideWasDown && !Aiming && airlock && !airlock.ChoosingReturn && !airlock.ReturningToPort &&
                (airlock.IsOutside || airlock.CurrentState==EVAAirlockState.PressurizedIndoors))
                finder.Toggle();
            guideWasDown=guide;
            if (!Aiming) return;
            if (!Available) { Aiming=false; dwell=0; return; }
            var pos=eye.transform.position;
            var d=Target-pos;
            bool earth=mission.Shift.EarthMission;
            float distance=d.magnitude;
            InPosition=earth
                ? d.z<-.55f && distance<3.2f && Mathf.Abs(d.x)<1f && Mathf.Abs(d.y)<.76f
                : d.z<-.39f && distance<1.55f && Mathf.Abs(d.x)<.45f && d.y>-.42f && d.y<.29f;
            float tolerance=earth?8.5f:Mathf.Min(5f, PhotoFov*.19f);
            bool onTarget=InPosition && Vector3.Dot(eye.transform.forward,d.normalized)>Mathf.Cos(tolerance*Mathf.Deg2Rad);
            Advice=!InPosition ? (earth?"移到舷窗正前方":"移到培养盒正前方") :
                !onTarget ? (earth?"将地平线移到画面中央":"将幼苗移到画面中央") : "保持稳定";
            dwell=onTarget?dwell+Mathf.Min(.10f,Time.unscaledDeltaTime):0;
            if (Exposure<1) return;
            Aiming=false;
            if (Capture(earth) && mission.Shift.Record())
            {
                DawnAudio.PlayAt("relay",pos,.5f,1.17f);
                Say("已记录"+(earth?"地球晨光":"根区幼苗")+"，交班时可查看");
            }
            else Say("曝光未完成，请重新取景");
            dwell=0;
        }

        bool Capture(bool earth)
        {
            if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return false;
            const int w=768,h=480;
            var go=new GameObject("Orbit_StillCamera");
            var c=go.AddComponent<Camera>();
            var target=RenderTexture.GetTemporary(w,h,24);
            var previous=RenderTexture.active;
            try
            {
                c.enabled=false;
                c.CopyFrom(eye);
                c.enabled=false;
                c.stereoTargetEye=StereoTargetEyeMask.None;
                c.targetTexture=target;
                c.aspect=w/(float)h;
                c.fieldOfView=PhotoFov;
                c.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
                c.nearClipPlane=earth?.32f:.12f;
                c.transform.SetPositionAndRotation(eye.transform.position,eye.transform.rotation);
                c.ResetProjectionMatrix();
                Capturing=true;
                finder.HideForExposure();
                c.Render();
                RenderTexture.active=target;
                var still=new Texture2D(w,h,TextureFormat.RGB24,false);
                still.ReadPixels(new Rect(0,0,w,h),0,0);
                still.Apply(false,true);
                Photograph=still;
                return true;
            }
            finally
            {
                Capturing=false;
                c.targetTexture=null;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                Destroy(go);
            }
        }
    }
}