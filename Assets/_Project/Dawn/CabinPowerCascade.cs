using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // One scaled clock for contactors, segmented strips, task lamps and the ventilation ramp.
    [DefaultExecutionOrder(970)]
    public sealed class CabinPowerCascade : MonoBehaviour
    {
        public static CabinPowerCascade Instance { get; private set; }
        static readonly int Wave = Shader.PropertyToID("_CabinWave");
        static readonly float[] Starts = { .12f, .66f, 1.16f };
        static readonly float[] Ends = { .64f, 1.15f, 1.98f };
        readonly Vector3[] anchors = new Vector3[3];
        readonly List<(Renderer strip, Material original, Material low)> strips =
            new List<(Renderer, Material, Material)>();
        readonly List<(Light lamp, float intensity)> tasks = new List<(Light, float)>();
        readonly Dictionary<Material, Material> emergency = new Dictionary<Material, Material>();
        static readonly int LampSupply = Shader.PropertyToID("_LampSupply");
        readonly List<Renderer> ceiling = new List<Renderer>();
        MaterialPropertyBlock block;
        Light sun;
        float daylight;
        StationMissionManager mission;
        AudioSource fan;
        float clock;
        int contactors;
        bool advisoryPending;

        public bool Running { get; private set; }
        public bool Done { get; private set; }
        public int LitSections { get; private set; }
        public int SectionCount { get; private set; }
        public int StripCount => strips.Count;
        public int CeilingCount => ceiling.Count;
        public float FanSpeed { get; private set; }
        public float Elapsed => clock;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (mission)
            {
                mission.OnPowerFixedEvent.RemoveListener(HandlePowerFixed);
                mission.OnMissionResetEvent.RemoveListener(HandleReset);
            }
            if (Instance == this) Instance = null;
            SwitchStrips(false);
            if (sun) sun.intensity = daylight;
            foreach (var mat in emergency.Values) Destroy(mat);
            if (fan) Destroy(fan.gameObject);
        }

        public bool Install(StationMissionManager manager, Transform playerRig)
        {
            if (mission || !manager || manager.cabinLights == null || manager.cabinLights.Count == 0) return false;
            mission = manager;
            block = new MaterialPropertyBlock();
            sun = RenderSettings.sun;
            if (sun) daylight = sun.intensity;
            SectionCount = Starts.Length;
            var counts = new int[SectionCount];
            foreach (var lamp in mission.cabinLights)
            {
                if (!lamp) continue;
                int i = StationMissionManager.CabinSection(lamp.transform.position.z);
                anchors[i] += lamp.transform.position;
                counts[i]++;
            }
            for (int i = 0; i < SectionCount; i++)
                if (counts[i] > 0) anchors[i] /= counts[i];

            var interior = GameObject.Find("SpaceStation_Interior");
            if (interior)
            {
                var shader = Resources.Load<Shader>("Orbit/CabinStrip");
                foreach (var r in interior.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string n = r.name;
                    if (n == "Orbit_ReturnStrip") ceiling.Add(r);
                    if (!(n.StartsWith("Cabin_LightStrip") || n.StartsWith("Hab_LightStrip") ||
                        n.StartsWith("Node_LightStrip") || n.StartsWith("PortalGlow_") ||
                        n.StartsWith("Cupola_SideGlow_") || n.StartsWith("Deck_LEDSmall_"))) continue;
                    var old = r.sharedMaterial;
                    if (!old || !shader || !shader.isSupported) continue;
                    if (!emergency.TryGetValue(old, out var low))
                    {
                        low = new Material(shader) { name = "Emergency " + old.name, enableInstancing = true };
                        low.SetColor("_Emitter", old.HasProperty("_EmissionColor") ? old.GetColor("_EmissionColor") : Color.white);
                        emergency.Add(old, low);
                    }
                    strips.Add((r, old, low));
                }
                foreach (var l in interior.GetComponentsInChildren<Light>(true))
                    if (l.name == "Bounced task light") tasks.Add((l, l.intensity));
            }
            mission.OnPowerFixedEvent.AddListener(HandlePowerFixed);
            mission.OnMissionResetEvent.AddListener(HandleReset);
            fan = DawnAudio.Loop("fan_loop", playerRig ? playerRig : transform, 0);
            HandleReset();
            return true;
        }

        void SwitchStrips(bool emergencyMode)
        {
            if (!emergencyMode)
                foreach (var r in ceiling) if (r) r.SetPropertyBlock(null);
            foreach (var item in strips)
                if (item.strip) item.strip.sharedMaterial = emergencyMode ? item.low : item.original;
        }

        void SetTaskLights()
        {
            // P-01 opens on the eclipse leg. Cut stray directional light through the thin
            // cabin shell only while the shutters are closed. Restore the original key exactly.
            if (sun) sun.intensity = Mathf.Lerp(.12f * daylight, daylight, mission.CabinPower(0));
            foreach (var r in ceiling)
            {
                float z = r.transform.position.z;
                float d = Mathf.Abs(z - .35f);
                float start = z > 2.25f ? 1.16f + (d-1.44f)*.077f : .12f + d*.093f;
                float k = Mathf.SmoothStep(.036f, 1f, Mathf.InverseLerp(start, start + .105f, clock));
                block.SetFloat(LampSupply, k);
                r.SetPropertyBlock(block);
            }
            foreach (var t in tasks)
                if (t.lamp) t.lamp.intensity = t.intensity * mission.AccentPower(t.lamp.transform.position.z);
        }

        void HandleReset()
        {
            clock = FanSpeed = 0;
            LitSections = contactors = 0;
            Running = Done = advisoryPending = false;
            if (fan) fan.volume = 0;
            Shader.SetGlobalFloat(Wave, 0);
            SwitchStrips(true);
            SetTaskLights();
        }

        void HandlePowerFixed()
        {
            if (Running || Done) return;
            Running = true;
            mission.SetCabinBus(0, 0, 0);
            DawnAudio.PlayAt("relay", anchors[0], .52f);
            var voice = FlightControlVoice.Instance;
            if (voice && !voice.HasLine("power_03"))
                FlightControlVoice.Say("power_03", true);
            advisoryPending = mission.FullPatrol;
        }

        float Level(int section) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Starts[section], Ends[section], clock));

        void Update()
        {
            if ((!Running && !advisoryPending && (!Done || FanSpeed >= 1)) || Time.deltaTime <= 0) return;
            clock += Time.deltaTime;
            if (Running)
            {
                while (contactors < SectionCount && clock >= Starts[contactors])
                {
                    var position = anchors[contactors];
                    DawnAudio.PlayAt("relay", position, .65f);
                    DawnAudio.PlayAt("spool", position, .31f, 1f + contactors * .06f);
                    contactors++;
                }
                Shader.SetGlobalFloat(Wave, clock);
                mission.SetCabinBus(Level(0), Level(1), Level(2));
                SetTaskLights();
                while (LitSections < SectionCount && clock >= Ends[LitSections]) LitSections++;
                if (LitSections == SectionCount)
                {
                    Running = false;
                    Done = true;
                    // Release material and lighting ownership before the later EVA pressure cycle.
                    SwitchStrips(false);
                }
            }
            if (FanSpeed < 1)
            {
                FanSpeed = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, 2.9f, clock));
                if (fan) fan.volume = .16f * FanSpeed;
            }
            if (advisoryPending && clock > 5.95f)
            {
                // One location-specific call, only in dead air. Never queue three reports behind teaching.
                advisoryPending = false;
                var voice = FlightControlVoice.Instance;
                var ops = StationOps.Instance;
                if (!voice || voice.Busy || !mission.IsMissionRunning || mission.IsAllFixed ||
                    (ops && (ops.IsStandby("LifeSupport") || ops.IsStandby("BioLab")))) return;
                var eye = Camera.main;
                if (!eye) return;
                float z = eye.transform.position.z;
                FlightControlVoice.Say(z > 2.25f ? "power_06" : z < -1f ? "power_05" : "power_04");
            }
        }

        public void ForceCompleteForTests()
        {
            if (!mission || !mission.IsPowerFixed) return;
            clock = 3;
            LitSections = contactors = SectionCount;
            FanSpeed = 1;
            Running = advisoryPending = false;
            Done = true;
            mission.SetCabinBus(1, 1, 1);
            SetTaskLights();
            SwitchStrips(false);
            if (fan) fan.volume = .16f;
        }
    }
}
