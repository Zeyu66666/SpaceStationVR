using System.Collections;
using System.Collections.Generic;
using StarPatrol.UI;
using SpaceStationVR.EVA;
using SpaceStationVR.Interaction;
using TMPro;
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
        TMP_Text sideBody;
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
            if (!mission || !mission.IsMissionRunning) return;
            if (pucks.Count > 0 && pucks[0] && pucks[0].enabled) PulsePucks();

            if (mission.WindowOpenedThisRun)
            {
                if (domeBeacon && domeBeacon.activeSelf) domeBeacon.SetActive(false);
                if (openPlate && openPlate.activeSelf) SetOpenPlate(false);
                return;
            }
            if (!WaitingForWindow) return;

            // Beacon above the window keeps breathing while we wait.
            if (domeBeacon && domeBeacon.activeSelf)
            {
                var bob = windowFrame ? windowFrame.position + Vector3.up * .55f : transform.position;
                domeBeacon.transform.position = bob + Vector3.up * (Mathf.Sin(Time.time * 2.2f) * .035f);
                domeBeacon.transform.Rotate(Vector3.up, 80f * Time.deltaTime, Space.World);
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
            if (sideScreen) sideScreen.gameObject.SetActive(true);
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
                var block = new MaterialPropertyBlock();
                pucks[i].GetPropertyBlock(block);
                block.SetColor("_BaseColor", Color.Lerp(new Color(.08f, .18f, .24f), new Color(.42f, .95f, 1f), glow));
                block.SetColor("_EmissionColor", new Color(.35f, .9f, 1f) * (1f + 2.2f * glow));
                pucks[i].SetPropertyBlock(block);
            }
        }

        // ---------------------------------------------------------------- visuals
        void BuildDomeBeacon()
        {
            domeBeacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            domeBeacon.name = "Dawn_DomeBeacon";
            Destroy(domeBeacon.GetComponent<Collider>());
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.color = new Color(1f, .72f, .28f);
            material.SetColor("_BaseColor", material.color);
            domeBeacon.GetComponent<MeshRenderer>().sharedMaterial = material;
            domeBeacon.transform.localScale = new Vector3(.05f, .08f, .05f);
            domeBeacon.transform.rotation = Quaternion.Euler(0f, 45f, 45f);
            var anchor = windowFrame ? windowFrame.position + Vector3.up * .55f : new Vector3(0f, .8f, -7.9f);
            domeBeacon.transform.position = anchor;
            domeBeacon.SetActive(false);
        }

        void BuildOpenPlate()
        {
            var frame = windowFrame ? windowFrame.position : new Vector3(0f, .25f, -8.02f);
            var position = frame + new Vector3(-1.15f, -.08f, .55f);
            openPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            openPlate.name = "Dawn_WindowOpenPlate";
            Destroy(openPlate.GetComponent<Collider>());
            openPlate.transform.position = position;
            openPlate.transform.rotation = Quaternion.Euler(0f, 202f, 0f);
            openPlate.transform.localScale = new Vector3(.16f, .1f, .02f);
            openPlate.GetComponent<MeshRenderer>().sharedMaterial = Mat("Mat_Hazard_Amber");
            openPlate.AddComponent<BoxCollider>().size = Vector3.one;
            var simple = openPlate.AddComponent<XRSimpleInteractable>();
            ReachGate.EnsureOn(simple);
            simple.selectEntered.AddListener(OnPlateSelected);
            simple.activated.AddListener(OnPlateActivated);
            var labelAnchor = position + new Vector3(0f, .13f, .02f);
            openLabel = DawnFonts.WorldCanvas(transform, labelAnchor, Quaternion.Euler(0f, 180f, 0f), 360f, 90f).gameObject;
            openLabel.name = "Dawn_OpenPlateLabel";
            openLabel.transform.localScale = Vector3.one * .0022f;
            var labelBg = new GameObject("Bg", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            labelBg.transform.SetParent(openLabel.transform, false);
            var rect = (RectTransform)labelBg.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            labelBg.color = new Color(.03f, .06f, .08f, .78f);
            labelBg.raycastTarget = false;
            var label = DawnFonts.Label(openLabel.transform, "Text", 330f, 70f, 44f);
            label.text = "开窗";
            label.color = new Color(1f, .88f, .6f);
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
            var frame = windowFrame ? windowFrame.position : new Vector3(0f, .25f, -8.02f);
            var anchor = frame + new Vector3(1.02f, .02f, .6f);
            var rotation = Quaternion.Euler(0f, 158f, 0f);
            sideScreen = DawnFonts.WorldCanvas(transform, anchor, rotation, 460f, 300f);
            sideScreen.name = "Dawn_SolarWingScreen";
            sideScreen.transform.localScale = Vector3.one * .0017f;
            var bg = new GameObject("Bg", typeof(RectTransform)).AddComponent<Image>();
            bg.transform.SetParent(sideScreen.transform, false);
            var rect = (RectTransform)bg.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            bg.color = new Color(.01f, .04f, .06f, .9f);
            bg.raycastTarget = false;

            sideTitle = DawnFonts.Label(sideScreen.transform, "Title", 430f, 56f, 30f);
            sideTitle.rectTransform.anchoredPosition = new Vector2(0f, 112f);
            sideTitle.text = "太阳翼根部 · A 路待复核";

            var rootBlock = UIRect(sideScreen.transform, "Root", new Vector2(210f, -78f), new Vector2(90f, 54f), new Color(.3f, .33f, .36f, 1f));
            var wing = UIRect(sideScreen.transform, "Wing", new Vector2(60f, -78f), new Vector2(210f, 42f), new Color(.16f, .22f, .3f, 1f));
            for (int i = 0; i < 4; i++)
                UIRect(sideScreen.transform, "Cell" + i, new Vector2(-12f - i * 48f, -78f), new Vector2(40f, 34f), new Color(.28f, .42f, .58f, 1f));
            UIRect(sideScreen.transform, "MarkA", new Vector2(196f, -44f), new Vector2(30f, 26f), new Color(.2f, .85f, .55f, 1f));
            UIRect(sideScreen.transform, "MarkB", new Vector2(196f, -110f), new Vector2(30f, 26f), new Color(.35f, .4f, .45f, 1f));
            var labelA = DawnFonts.Label(sideScreen.transform, "LabelA", 40f, 30f, 22f);
            labelA.rectTransform.anchoredPosition = new Vector2(196f, -44f);
            labelA.text = "A";
            var labelB = DawnFonts.Label(sideScreen.transform, "LabelB", 40f, 30f, 22f);
            labelB.rectTransform.anchoredPosition = new Vector2(196f, -110f);
            labelB.text = "B";
            labelB.color = new Color(.6f, .64f, .68f);
            sideBody = DawnFonts.Label(sideScreen.transform, "Body", 430f, 48f, 21f);
            sideBody.rectTransform.anchoredPosition = new Vector2(0f, -128f);
            sideBody.text = "外部摄像 04 · 出舱后到根部核对 A/B 铭牌";
            sideBody.color = new Color(.72f, .82f, .9f);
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
                go.transform.position = new Vector3(0f, .92f, z);
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                go.transform.localScale = new Vector3(.075f, .006f, .075f);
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

        static Image UIRect(Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            go.transform.SetParent(parent, false);
            go.rectTransform.anchoredPosition = position;
            go.rectTransform.sizeDelta = size;
            go.color = color;
            go.raycastTarget = false;
            return go;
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
