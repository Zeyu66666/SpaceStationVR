using System;
using System.Collections;
using UnityEngine;
using SpaceStationVR.Dawn;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 舱外安全系绳。按绕过舱壁的路径估算放绳长度，松弛方向来自运动和锚点。
    /// 收绳使用眼部净空单独规划，保留头显的跟踪位移。
    /// </summary>
    [DefaultExecutionOrder(989)]
    [DisallowMultipleComponent]
    public class EVASafetyTether : MonoBehaviour
    {
        [Header("绑定引用")]
        [SerializeField] private Transform tetherOrigin;
        [SerializeField] private Transform playerAttach;
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform airlockReturnPoint;
        [SerializeField] private LineRenderer lineRenderer;

        [Header("安全距离阈值（米）")]
        [SerializeField] private float warningDistance = 10.0f;
        [SerializeField] private float maxTetherLength = 14.0f;
        [SerializeField] private float reelSpeed = 1.8f;
        [SerializeField] private int segmentCount = 16;

        [Header("颜色")]
        [SerializeField] private Color normalColor = new Color(0.96f, 0.76f, 0.22f, 1f);
        [SerializeField] private Color warningColor = new Color(1.0f, 0.22f, 0.18f, 1f);

        private bool isTetherActive;
        private bool isWarning;
        private bool isClamped;
        private bool isReeling;
        private float currentDistance;
        private Coroutine reelRoutine;
        readonly OrbitShell cord=new OrbitShell(), route=new OrbitShell(), reach=new OrbitShell();
        readonly Vector3[] display=new Vector3[OrbitShell.Last+1];
        EVASpaceLocomotion drive;
        EVARoboticArmRide ride;
        EVAAudioAtmosphere audioAtmosphere;
        OrbitCrew crew;
        Transform eye;
        Transform anchorShackle;
        Vector3 lastClip,slip;
        bool initialized;
        bool wasClamped;
        public float ActualLineLength {get;private set;}
        public float LineClearance {get;private set;}
        public float MinVisorClearance {get;private set;} = 999f;
        public float HookEndpointError {get;private set;}
        public float Tension01 {get;private set;}
        public float ReelSpeedNow {get;private set;}
        public Transform AnchorShackle => anchorShackle;
        public bool CanReach(Vector3 grip,float reserve)
        {
            return !isTetherActive || reach.Fit(OriginPosition,grip,.034f)<=maxTetherLength-reserve;
        }

        public bool IsTetherActive => isTetherActive;
        public bool IsWarning => isWarning;
        public bool IsClamped => isClamped;
        public bool IsReeling => isReeling;
        public bool AtPort => playerRig && airlockReturnPoint &&
            (playerRig.position - airlockReturnPoint.position).sqrMagnitude < .45f * .45f;
        public float CurrentDistance => currentDistance;
        public float WarningDistance => warningDistance;
        public float MaxTetherLength => maxTetherLength;
        public Vector3 OriginPosition => tetherOrigin ? tetherOrigin.position : transform.position;

        public event Action<bool> WarningStateChanged;
        public event Action ReelCompleted;

        public void Bind(Transform origin, Transform attach, Transform rig, Transform returnPoint, LineRenderer lr)
        {
            tetherOrigin = origin;
            playerAttach = attach;
            playerRig = rig;
            airlockReturnPoint = returnPoint;
            lineRenderer = lr;
        }

        private void Awake()
        {
            EnsureLineRenderer();
            SetTetherActive(false);
        }

        public void SetTetherActive(bool active)
        {
            isTetherActive = active;
            initialized=false;
            wasClamped=false;
            currentDistance=ActualLineLength=ReelSpeedNow=Tension01=HookEndpointError=0;
            MinVisorClearance=999f;
            if(active)
            {
                eye=Camera.main?Camera.main.transform:null;
                drive=GetComponent<EVASpaceLocomotion>();
                ride=GetComponent<EVARoboticArmRide>();
                audioAtmosphere=GetComponent<EVAAudioAtmosphere>();
                crew=FindObjectOfType<OrbitCrew>();
            }
            if(isWarning) WarningStateChanged?.Invoke(false);
            isWarning = false;
            isClamped = false;
            if (!active)
            {
                if (reelRoutine != null)
                {
                    StopCoroutine(reelRoutine);
                    reelRoutine = null;
                    isReeling = false;
                }
                audioAtmosphere?.StopTetherReelAudio();
            }

            EnsureLineRenderer();
            EnsureAnchorHardware();
            if (anchorShackle != null) anchorShackle.gameObject.SetActive(active);
            if (lineRenderer != null)
            {
                lineRenderer.enabled = active;
            }
        }

        void OnDisable()
        {
            audioAtmosphere?.StopTetherReelAudio();
        }

        void EnsureAnchorHardware()
        {
            if (anchorShackle != null || tetherOrigin == null) return;
            var root = new GameObject("Orbit_TetherAnchorClip").transform;
            root.SetParent(tetherOrigin, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            var mat = SpaceStationVR.Stage5.Stage5Surface.Brushed;
            var dark = SpaceStationVR.Stage5.Stage5Surface.DarkMetal;
            MakeAnchorMesh("BasePlate", PrimitiveType.Cylinder, root, Vector3.zero, Quaternion.identity, new Vector3(.062f, .010f, .062f), dark);
            MakeAnchorMesh("ShackleLoop", PrimitiveType.Cube, root, new Vector3(0f, .022f, 0f), Quaternion.identity, new Vector3(.036f, .032f, .016f), mat);
            anchorShackle = root;
        }

        static void MakeAnchorMesh(string id, PrimitiveType kind, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(kind);
            go.name = id;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            if (r)
            {
                if (mat) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void LateUpdate()
        {
            if (!isTetherActive || tetherOrigin == null || playerRig == null) return;

            if(OrbitMenu.Current && OrbitMenu.Current.Paused)
            {
                audioAtmosphere?.StopTetherReelAudio();
                return;
            }
            Vector3 start=tetherOrigin.position;
            Vector3 clip=crew && crew.TetherHookTip ? crew.TetherHookTip.position :
                playerAttach ? playerAttach.position : playerRig.position+Vector3.up;
            bool main=OrbitTraverse.Current;
            currentDistance=main?cord.Fit(start,clip,.042f):Vector3.Distance(start,clip);
            isClamped=false;
            if(!isReeling && currentDistance>maxTetherLength)
            {
                isClamped=true;
                // If we hit the end, remove only the outgoing component.
                // Sliding along the limit or moving back is still possible.
                for(int iteration=0;iteration<3 && currentDistance>maxTetherLength+.0001f;iteration++)
                {
                    Vector3 nearest=main?cord.At(maxTetherLength):start+(clip-start).normalized*maxTetherLength;
                    var correction=nearest-clip;
                    if(main && eye) correction=OrbitShell.Outside(eye.position+correction,.254f)-eye.position;
                    if(drive) drive.LimitOutwardVelocity(-correction.normalized);
                    playerRig.position+=correction;
                    clip+=correction;
                    currentDistance=main?cord.Fit(start,clip,.042f):Vector3.Distance(start,clip);
                }
            }
            // A small deadband prevents the buzzer retriggering with every breath.
            bool warn=currentDistance>warningDistance-(isWarning?.18f:0);
            if(warn!=isWarning)
            {
                isWarning=warn;
                WarningStateChanged?.Invoke(warn);
            }
            Tension01 = (isClamped || isReeling) ? 1f : Mathf.InverseLerp(warningDistance * 0.65f, maxTetherLength, currentDistance);
            audioAtmosphere?.UpdateTetherReelAudio(isReeling, ReelSpeedNow, isClamped && !wasClamped);
            wasClamped = isClamped;
            DrawLine(start,clip,main);
        }

        public void ReelBackToAirlock(Action onArrived = null)
        {
            if (!isTetherActive || playerRig == null) return;
            if (SpaceStationVR.Dawn.OrbitMenu.Blocked || isReeling) return;
            if (ride && ride.IsRiding) return;
            if (OrbitTraverse.Current) OrbitTraverse.Current.Cancel();
            var locomotion=drive;
            if (locomotion)
            {
                locomotion.ReleaseForReel();
                if(locomotion.IsJetpackEnabled) locomotion.SetJetpackEnabled(false);
            }
            if (reelRoutine != null) StopCoroutine(reelRoutine);
            reelRoutine = StartCoroutine(ReelRoutine(onArrived));
        }

        public void CancelReel()
        {
            if (reelRoutine != null)
            {
                StopCoroutine(reelRoutine);
                reelRoutine = null;
            }
            isReeling = false;
            ReelSpeedNow=0;
            audioAtmosphere?.StopTetherReelAudio();
        }

        private IEnumerator ReelRoutine(Action onArrived)
        {
            isReeling = true;
            Vector3 target = airlockReturnPoint != null
                ? airlockReturnPoint.position
                : (tetherOrigin != null ? tetherOrigin.position + Vector3.up * 0.4f : playerRig.position);

            bool guided=eye && OrbitTraverse.Current;
            Vector3 offset=guided?eye.position-playerRig.position:Vector3.zero;
            var start=playerRig.position+offset;
            var finish=target+offset;
            float length=guided?route.Fit(start,finish,.422f):Vector3.Distance(start,finish);
            float travelled=0;
            float speedCap=Mathf.Clamp(reelSpeed,.25f,1.8f);
            if(UnityEngine.XR.XRSettings.isDeviceActive) speedCap=Mathf.Min(speedCap,.85f);
            ReelSpeedNow=0;
            // Defer one frame, so a no-op reel can still be cancelled by reset.
            yield return null;
            while(travelled<length)
            {
                float dt=Mathf.Min(.04f,Time.deltaTime);
                if(dt<=0 || OrbitMenu.Blocked){ yield return null; continue; }
                float stopAt=Mathf.Sqrt(2*2.15f*(length-travelled));
                ReelSpeedNow=Mathf.Min(Mathf.Min(speedCap,stopAt),ReelSpeedNow+dt*1.72f);
                travelled=Mathf.Min(length,travelled+dt*ReelSpeedNow);
                Vector3 next=guided?route.At(travelled):Vector3.Lerp(start,finish,travelled/length);
                playerRig.position=next-offset;
                yield return null;
            }
            ReelSpeedNow=0;
            isReeling = false;
            reelRoutine = null;
            audioAtmosphere?.StopTetherReelAudio();
            ReelCompleted?.Invoke();
            onArrived?.Invoke();
        }

        private void EnsureLineRenderer()
        {
            if (lineRenderer == null) lineRenderer = GetComponent<LineRenderer>();
            if (lineRenderer == null) lineRenderer = gameObject.AddComponent<LineRenderer>();

            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = Mathf.Max(4, segmentCount);
            lineRenderer.startWidth = 0.026f;
            lineRenderer.endWidth = 0.022f;
            lineRenderer.numCapVertices = 4;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            if (lineRenderer.sharedMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                var mat = new Material(sh);
                mat.color = normalColor;
                lineRenderer.sharedMaterial = mat;
            }
        }

        void DrawLine(Vector3 start,Vector3 clip,bool main)
        {
            if(!lineRenderer) return;
            float dt=Mathf.Min(.05f,Time.deltaTime);
            if(!initialized || (clip-lastClip).sqrMagnitude>.16f) { slip=Vector3.zero; lastClip=clip; }
            initialized=true;
            var axis=(clip-start).normalized;
            if(dt>.0001f)
            {
                var speed=Vector3.ClampMagnitude((lastClip-clip)/dt,1.45f);
                slip=Vector3.Lerp(slip,Vector3.ProjectOnPlane(speed,axis),1-Mathf.Exp(-3.15f*dt));
            }
            lastClip=clip;
            // A floating bight trails a change of direction, with no preferred
            // downward acceleration. Collapse the loop at the limit and on reel-in.
            Vector3 radial=new Vector3(start.x,start.y,0).normalized;
            Vector3 bias=Vector3.ProjectOnPlane(radial*.28f+Vector3.left*.125f,axis);
            float free=Mathf.Clamp01((maxTetherLength-currentDistance)/3.2f);
            free*=Mathf.Clamp01(currentDistance/1.45f)*(isReeling?.19f:1);
            ActualLineLength=0;
            LineClearance=999f;
            MinVisorClearance=999f;
            for(int i=0;i<=OrbitShell.Last;i++)
            {
                float u=i/(float)OrbitShell.Last;
                Vector3 p=main?cord.path[i]:Vector3.Lerp(start,clip,u);
                if(i>0 && i<OrbitShell.Last)
                {
                    p+=(bias+slip*(.09f+.17f*u))*(free*4*u*(1-u));
                    if(eye)
                    {
                        // Keep the tether swept clear below/outboard of the faceplate so it never slices across the visor or console.
                        Vector3 fromEye=p-eye.position;
                        float dEye=fromEye.magnitude;
                        if(dEye<.30f)
                        {
                            Vector3 away=dEye>.001f?(fromEye/dEye-eye.forward*.35f-Vector3.up*.45f).normalized:(-eye.up+eye.right*.4f).normalized;
                            p=eye.position+away*.31f;
                        }
                    }
                    if(main) p=OrbitShell.Outside(p,.034f);
                }
                display[i]=p;
                if(eye && i<OrbitShell.Last) MinVisorClearance=Mathf.Min(MinVisorClearance,Vector3.Distance(p,eye.position));
                if(i>0) ActualLineLength+=Vector3.Distance(display[i-1],p);
                if (i>0 && i<OrbitShell.Last)
                    LineClearance=Mathf.Min(LineClearance,OrbitShell.Radius(p)-OrbitShell.Skin(p));
            }
            if(crew && crew.TetherHookTip)
            {
                crew.AimTetherHook(display[OrbitShell.Last-1]);
                display[OrbitShell.Last]=crew.TetherHookTip.position;
                HookEndpointError=Vector3.Distance(display[OrbitShell.Last],crew.TetherHookTip.position);
            }
            else HookEndpointError=Vector3.Distance(display[OrbitShell.Last],clip);
            if(lineRenderer.positionCount!=display.Length) lineRenderer.positionCount=display.Length;
            lineRenderer.SetPositions(display);
            Color col = isWarning ? warningColor : normalColor;
            lineRenderer.startColor = col;
            lineRenderer.endColor = col;
            // LineRenderer's vertex colors already drive the warning state. Never write to
            // sharedMaterial here: in the Editor that mutates and saves the project asset.
        }
    }
}
