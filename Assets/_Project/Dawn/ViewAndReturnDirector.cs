using System.Collections;
using System.Collections.Generic;
using StarPatrol.UI;
using SpaceStationVR.EVA;
using SpaceStationVR.Interaction;
using TMPro;
using static SpaceStationVR.Dawn.OrbitView;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn
{
    // Window contract: full patrol waits for the player at the dome (or an explicit open press);
    // short patrol opens automatically. Reveal (voice, side screen, return path) starts only after
    // the shutters have actually finished opening, and only once per run.
    [DefaultExecutionOrder(978)]
    public sealed class ViewAndReturnDirector : MonoBehaviour
    {
        StationMissionManager mission;
        EVAAirlockSequence airlock;
        EVAInspectController inspection;
        HoloUIManager holo;
        Transform eye;
        Transform windowFrame;
        Canvas sideScreen;
        TMP_Text sideTitle;
        TMP_Text sideBody,sideBudget;
        MaterialPropertyBlock pulse;
        readonly List<Renderer> pucks = new List<Renderer>();
        readonly List<float> puckPhase = new List<float>();
        GameObject domeBeacon;
        GameObject openPlate;
        GameObject openLabel;
        float plateBlockedUntil;
        Coroutine revealRoutine;
        Coroutine domeRoutine;
        float domeDwell;
        bool windowSeen;
        bool evaReported;
        bool returned;
        bool completeAnnounced;
        bool subtitlesSuppressed;
        float outsideSince = -1f;

        public bool WindowAnnounced => windowSeen;
        public bool DomeGuidanceVisible => domeBeacon && domeBeacon.activeSelf;
        public bool OpenPlateVisible => openPlate && openPlate.activeSelf;
        public bool PucksVisible => pucks.Count > 0 && pucks[0] && pucks[0].enabled;
        public bool SideScreenVisible => sideScreen && sideScreen.gameObject.activeSelf;
        public string SideTitleText => sideTitle ? sideTitle.text : "";
        public Transform OpenPlateTransform => openPlate ? openPlate.transform : null;
        public bool OpenPlateLabelVisible => openLabel && openLabel.activeSelf;
        public Transform OpenPlateLabelTransform => openLabel ? openLabel.transform : null;
        public bool OpenPlateLabelFacesPlayer(Vector3 eyePos)
        {
            if (!openLabel) return false;
            var toEye = (eyePos - openLabel.transform.position).normalized;
            return Vector3.Dot(openLabel.transform.forward, toEye) < -0.35f;
        }
        public bool WaitingForWindow => mission && mission.FullPatrol && mission.IsAllFixed && !mission.WindowOpenedThisRun && mission.IsMissionRunning;

        public void Install(StationMissionManager manager, EVAAirlockSequence airlockSequence, EVAInspectController inspect,
            HoloUIManager ui, Transform eyeTransform)
        {
            pulse=new MaterialPropertyBlock();
            mission = manager;
            airlock = airlockSequence;
            inspection = inspect;
            holo = ui;
            eye = eyeTransform;
            windowFrame = FindNamed("Window_Frame_Ring");
            BuildSideScreen();
            BuildPucks();
            BuildDomeBeacon();
            BuildOpenPlate();
            mission.OnAllFixedEvent.AddListener(HandleAllFixed);
            mission.OnWindowOpenedEvent.AddListener(HandleWindowOpened);
            mission.OnMissionResetEvent.AddListener(HandleReset);
            if (airlock)
            {
                airlock.AirlockStateChanged += HandleAirlock;
                outsideSince = airlock.IsOutside ? Time.time : -1f;
            }
            if (inspection) inspection.InspectionStateChanged += HandleInspection;
            SetPucks(false);
            if (domeBeacon) domeBeacon.SetActive(false);
            SetOpenPlate(false);
        }

        void OnDestroy()
        {
            if (mission)
            {
                mission.OnAllFixedEvent.RemoveListener(HandleAllFixed);
                mission.OnWindowOpenedEvent.RemoveListener(HandleWindowOpened);
                mission.OnMissionResetEvent.RemoveListener(HandleReset);
            }
            if (airlock) airlock.AirlockStateChanged -= HandleAirlock;
            if (inspection) inspection.InspectionStateChanged -= HandleInspection;
        }

        void HandleReset()
        {
            if (revealRoutine != null) StopCoroutine(revealRoutine);
            if (domeRoutine != null) StopCoroutine(domeRoutine);
            revealRoutine = domeRoutine = null;
            windowSeen = false;
            evaReported = false;
            returned = false;
            completeAnnounced = false;
            domeDwell = 0f;
            outsideSince = -1f;
            SetSubtitlesVisible(true);
            if (sideScreen) sideScreen.gameObject.SetActive(false);
            SetPucks(false);
            if (domeBeacon) domeBeacon.SetActive(false);
            SetOpenPlate(false);
            if (holo && holo.hudPanel && !holo.hudPanel.activeSelf && mission.IsMissionRunning) holo.hudPanel.SetActive(true);
        }

        // ---------------------------------------------------------------- full patrol: wait for the dome
        void HandleAllFixed()
        {
            if (!mission.FullPatrol)
            {
                // Short patrol: the manager opens the window immediately; reveal is handled on the open event.
                return;
            }
            if (domeRoutine != null) StopCoroutine(domeRoutine);
            domeRoutine = StartCoroutine(DomeGuide());
        }

        IEnumerator DomeGuide()
        {
            yield return new WaitForSeconds(.8f);
            if (mission.WindowOpenedThisRun) yield break;
            if (domeBeacon) domeBeacon.SetActive(true);
            SetOpenPlate(true);
            domeRoutine = null;
        }

        void Update()
        {
            if (!mission || !mission.IsMissionRunning)
            {
                if(sideScreen && sideScreen.gameObject.activeSelf) sideScreen.gameObject.SetActive(false);
                if(PucksVisible) SetPucks(false);
                return;
            }
            if (pucks.Count > 0 && pucks[0] && pucks[0].enabled) PulsePucks();

            if (mission.WindowOpenedThisRun)
            {
                if (domeBeacon && domeBeacon.activeSelf) domeBeacon.SetActive(false);
                if (openPlate && openPlate.activeSelf) SetOpenPlate(false);
                return;
            }
            if (!WaitingForWindow) return;

            if(domeBeacon && domeBeacon.activeSelf)
            {
                float size=.014f+Mathf.Sin(Time.time*3.2f)*.002f;
                domeBeacon.transform.localScale=new Vector3(size,size,.009f);
            }

            // Full patrol: reaching the dome and facing the window opens it after a short dwell.
            if (!mission.FullPatrol || !eye || !windowFrame) return;
            var focus = windowFrame.position + new Vector3(0f, -.05f, 0f);
            var to = focus - eye.position;
            float distance = to.magnitude;
            bool looking = distance > .3f && Vector3.Dot(eye.forward, to / distance) > .62f;
            if (distance < 1.35f && looking)
            {
                domeDwell += Time.deltaTime;
                if (domeDwell > .55f && mission.TryOpenWindow())
                {
                    domeDwell = 0f;
                    SetOpenPlate(false);
                }
            }
            else
            {
                domeDwell = 0f;
            }
        }

        // ---------------------------------------------------------------- reveal after the shutters are open
        void HandleWindowOpened()
        {
            if (revealRoutine != null) StopCoroutine(revealRoutine);
            revealRoutine = StartCoroutine(Reveal());
        }

        IEnumerator Reveal()
        {
            windowSeen = true;
            if (domeBeacon) domeBeacon.SetActive(false);
            SetOpenPlate(false);

            if (!mission.FullPatrol)
            {
                // Short patrol: no EVA voice, no side screen, no return path.
                if (!completeAnnounced)
                {
                    completeAnnounced = true;
                }
                revealRoutine = null;
                yield break;
            }

            // Quiet viewing starts when the window is fully open.
            SetSubtitlesVisible(false);
            if (holo && holo.hudPanel) holo.hudPanel.SetActive(false);
            yield return new WaitForSeconds(3.2f);
            if(sideScreen)
            {
                var s=mission.Shift;
                sideBudget.text=$"负载 {s.Consumption} W   +   回充 {OrbitShift.ChargeReserve} W";
                sideBody.text=$"调至 {s.MinimumSolarWatts} W 以上，读 A 路。\n检查散热百叶，锁好舱盖。";
                sideScreen.gameObject.SetActive(true);
            }
            FlightControlVoice.Say("window_01", true);
            yield return new WaitForSeconds(3.4f);
            SetSubtitlesVisible(true);
            if (holo && holo.hudPanel && mission.IsMissionRunning) holo.hudPanel.SetActive(true);
            SetPucks(true);
            revealRoutine = null;
        }

        void SetSubtitlesVisible(bool visible)
        {
            subtitlesSuppressed = !visible;
            if (FlightControlVoice.Instance) FlightControlVoice.Instance.SetSubtitlesVisible(visible);
        }

        void HandleAirlock(EVAAirlockState state)
        {
            if (state == EVAAirlockState.OutsideEVA)
            {
                outsideSince = Time.time;
                SetPucks(false);
            }
            else if (state == EVAAirlockState.PressurizedIndoors && outsideSince > 0f)
            {
                outsideSince = -1f;
                if (!returned)
                {
                    returned = true;
                    if (mission.FullPatrol) FlightControlVoice.Say("return_00", true);
                }
                SetPucks(false);
            }
        }

        void HandleInspection()
        {
            if (!mission.FullPatrol || evaReported) return;
            if (inspection == null || inspection.CompletedCount < 3) return;
            evaReported = true;
        }

        void PulsePucks()
        {
            for (int i = 0; i < pucks.Count; i++)
            {
                if (!pucks[i]) continue;
                float k = Mathf.Repeat(Time.time * .55f - puckPhase[i], 1f);
                float glow = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(k - .5f) * 2f);
                var block=pulse;
                pucks[i].GetPropertyBlock(block);
                block.SetColor("_BaseColor", Color.Lerp(new Color(.08f, .18f, .24f), new Color(.42f, .95f, 1f), glow));
                block.SetColor("_EmissionColor", new Color(.35f, .9f, 1f) * (1f + 2.2f * glow));
                pucks[i].SetPropertyBlock(block);
            }
        }

        // ---------------------------------------------------------------- visuals
        void BuildDomeBeacon()
        {
            domeBeacon=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            domeBeacon.name="Dawn_DomeBeacon";
            Destroy(domeBeacon.GetComponent<Collider>());
            var material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor",Gold);
            domeBeacon.GetComponent<MeshRenderer>().sharedMaterial=material;
            domeBeacon.transform.SetParent(transform,true);
            domeBeacon.transform.localScale=Vector3.one*.016f;
            domeBeacon.transform.position=new Vector3(-1.256f,.249f,-7.411f);
            domeBeacon.SetActive(false);
        }

        void BuildOpenPlate()
        {
            var position=new Vector3(-1.18f,.251f,-7.505f);
            var heading=Quaternion.Euler(0,207,0);
            openPlate=new GameObject("Dawn_WindowOpenPlate");
            openPlate.transform.SetParent(transform,true);
            openPlate.transform.SetPositionAndRotation(position,heading);
            var box=openPlate.AddComponent<BoxCollider>();
            box.size=new Vector3(.315f,.139f,.065f);
            var simple = openPlate.AddComponent<XRSimpleInteractable>();
            ReachGate.EnsureOn(simple);
            simple.selectEntered.AddListener(OnPlateSelected);
            simple.activated.AddListener(OnPlateActivated);
            openLabel=DawnFonts.WorldCanvas(transform,position-heading*Vector3.forward*.036f,heading,325,135).gameObject;
            openLabel.name="Dawn_OpenPlateLabel";
            FlightPanel.Panel(openLabel.transform,"Case",0,0,335,146,FlightPanel.Case,1.57f);
            FlightPanel.Panel(openLabel.transform,"Key",0,0,288,100,FlightPanel.Active,1.52f);
            FlightPanel.Icon(openLabel.transform,FlightPanel.Symbol.Open,-94,0,48,Ink);
            Text(openLabel.transform,"Text","打开舷窗",26,0,191,78,36,Ink,TextAlignmentOptions.Center);
            FlightKey.Connect(openPlate.transform,openLabel.transform,275,100);
            domeBeacon.transform.position=position+heading*new Vector3(-.154f,.0f,-.043f);
            SetOpenPlate(false);
        }

        void SetOpenPlate(bool visible)
        {
            if (openPlate) openPlate.SetActive(visible);
            if (openLabel) openLabel.SetActive(visible);
        }

        void OnPlateActivated(ActivateEventArgs args)
        {
            var col = openPlate ? openPlate.GetComponent<Collider>() : null;
            if (args.interactorObject != null && col != null)
            {
                bool ok = args.interactorObject is XRRayInteractor ray
                    ? PhysicalReach.RayCanReach(ray.transform, col) && !PhysicalReach.BlockedByWall(ray.transform, col)
                    : PhysicalReach.HandCanReach(args.interactorObject.transform, col);
                if (!ok)
                {
                    return;
                }
            }
            TryOpenFromPlate();
        }

        void OnPlateSelected(SelectEnterEventArgs args)
        {
            var col = openPlate ? openPlate.GetComponent<Collider>() : null;
            if (col != null && args.interactorObject is XRRayInteractor &&
                !PhysicalReach.RayCanReach(args.interactorObject.transform, col))
            {
                plateBlockedUntil = Time.time + .3f;
                return;
            }
            TryOpenFromPlate();
        }

        void TryOpenFromPlate()
        {
            if (Time.time < plateBlockedUntil) return;
            if (!mission || !mission.CanOpenWindow) return;
            if (mission.TryOpenWindow())
            {
                SetOpenPlate(false);
            }
            else
            {
            }
        }

        void BuildSideScreen()
        {
            // Bolt the readout to the port jamb. The optical axis stays clear for photography.
            var anchor=new Vector3(1.617f,.315f,-7.431f);
            var rotation=Quaternion.Euler(0f,130f,0);
            sideScreen=DawnFonts.WorldCanvas(transform,anchor,rotation,522,324);
            sideScreen.name="Dawn_SolarWingScreen";
            var t=sideScreen.transform;
            t.localScale=Vector3.one*.00127f;
            FlightPanel.Panel(t,"Mount",0,0,522,324,FlightPanel.Case,1.3f);
            FlightPanel.Icon(t,FlightPanel.Symbol.Sun,-193,98,46,Gold);
            sideTitle=Text(t,"Title","太阳翼 A 路待复核",34,98,368,53,32,Paper);
            Box(t,"Line",0,60,431,2,Tile);
            sideBudget=Text(t,"Budget","",0,25,441,57,29,Ice,TextAlignmentOptions.Center);
            sideBody=Text(t,"Body","",0,-67,441,110,26,Paper,TextAlignmentOptions.Center);
            sideBody.lineSpacing=10;
            sideScreen.gameObject.SetActive(false);
        }

        void BuildPucks()
        {
            for (int i = 0; i < 7; i++)
            {
                float z = Mathf.Lerp(-7.1f, 7.1f, i / 6f);
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "Dawn_ReturnPuck_" + i;
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform.parent, true);
                go.transform.position = new Vector3(z>2.25f?.838f:1.197f,-1.514f,z);
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = new Vector3(.038f, .004f, .206f);
                var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.color = new Color(.08f, .18f, .24f);
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.enabled = true;
                pucks.Add(renderer);
                puckPhase.Add(i / 6f);
            }
            SetPucks(false);
        }

        void SetPucks(bool visible)
        {
            foreach (var puck in pucks) if (puck) puck.enabled = visible;
        }

        Transform PlaceLabel(Vector3 worldPosition)
        {
            var canvas = DawnFonts.WorldCanvas(transform, worldPosition, Quaternion.identity, 300f, 60f);
            canvas.transform.localScale = Vector3.one * .0016f;
            var to = eye ? eye.position - worldPosition : Vector3.forward;
            to.y = 0f;
            if (to.sqrMagnitude < .001f) to = Vector3.back;
            canvas.transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
            return canvas.transform;
        }

        Material Mat(string name)
        {
            foreach (var renderer in FindObjectsOfType<Renderer>(true))
                if (renderer.sharedMaterial && renderer.sharedMaterial.name == name) return renderer.sharedMaterial;
            var created = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            created.color = new Color(.9f, .55f, .15f);
            return created;
        }

        static Transform FindNamed(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
