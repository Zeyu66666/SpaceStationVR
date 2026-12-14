using System.Collections;
using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // Breaker closes -> the corridor repowers cabin by cabin, with relay clicks and a vent fan spooling up.
    // Runs after StationMissionManager already turned the lights white, so it only rewrites intensity.
    [DefaultExecutionOrder(970)]
    public sealed class CabinPowerCascade : MonoBehaviour
    {
        public static CabinPowerCascade Instance { get; private set; }

        sealed class Section
        {
            public readonly List<Light> lights = new List<Light>();
            public readonly List<float> baseline = new List<float>();
            public readonly List<float> original = new List<float>();
            public Vector3 anchor;
            public int index;
        }

        StationMissionManager mission;
        readonly List<Section> sections = new List<Section>();
        AudioSource fan;
        Coroutine running;
        Transform rig;

        public bool Running { get; private set; }
        public bool Done { get; private set; }
        public int LitSections { get; private set; }
        public int SectionCount => sections.Count;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (fan) Destroy(fan.gameObject);
        }

        public bool Install(StationMissionManager manager, Transform playerRig)
        {
            mission = manager;
            rig = playerRig;
            if (!mission || mission.cabinLights == null || mission.cabinLights.Count == 0)
            {
                Debug.LogWarning("[Dawn] 复电序列：没有可用的舱灯。");
                return false;
            }
            var ordered = new List<Light>();
            foreach (var light in mission.cabinLights)
                if (light) ordered.Add(light);
            ordered.Sort((a, b) => b.transform.position.z.CompareTo(a.transform.position.z));
            for (int i = 0; i < ordered.Count; i++)
            {
                int sectionIndex = Mathf.Min(2, i * 3 / Mathf.Max(1, ordered.Count));
                while (sections.Count <= sectionIndex) sections.Add(new Section { index = sections.Count });
                sections[sectionIndex].lights.Add(ordered[i]);
                sections[sectionIndex].original.Add(ordered[i].intensity);
                sections[sectionIndex].baseline.Add(Mathf.Max(mission.normalIntensity, ordered[i].intensity));
                sections[sectionIndex].anchor += ordered[i].transform.position;
            }
            foreach (var section in sections)
                if (section.lights.Count > 0) section.anchor /= section.lights.Count;
            var power = FindNamed("Station_Power");
            float powerZ = power ? power.position.z : 0f;
            int nearest = 0;
            for (int i = 1; i < sections.Count; i++)
                if (Mathf.Abs(sections[i].anchor.z - powerZ) < Mathf.Abs(sections[nearest].anchor.z - powerZ)) nearest = i;
            var powerSection = sections[nearest];
            sections.Sort((a, b) =>
            {
                if (a == powerSection) return -1;
                if (b == powerSection) return 1;
                return a.anchor.z.CompareTo(b.anchor.z);
            });
            for (int i = 0; i < sections.Count; i++) sections[i].index = i;
            mission.OnPowerFixedEvent.AddListener(HandlePowerFixed);
            mission.OnMissionResetEvent.AddListener(HandleReset);
            fan = DawnAudio.Loop("fan_loop", transform, .0f);
            Done = false;
            LitSections = 0;
            return true;
        }

        void HandlePowerFixed()
        {
            if (running != null) StopCoroutine(running);
            running = StartCoroutine(Repower());
        }

        void HandleReset()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            Running = false;
            Done = false;
            LitSections = 0;
            if (fan) fan.volume = 0f;
            foreach (var section in sections)
                for (int i = 0; i < section.lights.Count; i++)
                    if (section.lights[i]) section.lights[i].intensity = section.original[i];
        }

        IEnumerator Repower()
        {
            Running = true;
            Done = false;
            LitSections = 0;
            foreach (var section in sections)
                foreach (var light in section.lights)
                    if (light) light.intensity = Mathf.Max(.03f, light.intensity * .05f);
            DawnAudio.PlayAt("relay", sections.Count > 0 ? sections[sections.Count - 1].anchor : transform.position, .6f);
            yield return new WaitForSeconds(.28f);

            for (int s = 0; s < sections.Count; s++)
            {
                var section = sections[s];
                DawnAudio.PlayAt("relay", section.anchor, .7f);
                DawnAudio.PlayAt("spool", section.anchor, .35f, 1f + s * .06f);
                float t = 0f;
                while (t < .34f)
                {
                    t += Time.deltaTime;
                    float k = Mathf.SmoothStep(0f, 1f, t / .34f);
                    for (int i = 0; i < section.lights.Count; i++)
                        if (section.lights[i]) section.lights[i].intensity = Mathf.Lerp(.03f, section.baseline[i], k);
                    yield return null;
                }
                LitSections++;
                SaySection(section.index);
                yield return new WaitForSeconds(.22f);
            }

            Running = false;
            Done = true;
            if (fan)
            {
                float t = 0f;
                while (t < 1.4f)
                {
                    t += Time.deltaTime;
                    fan.volume = Mathf.Lerp(0f, .16f, t / 1.4f);
                    yield return null;
                }
                fan.volume = .16f;
            }
            running = null;
        }

        void SaySection(int index)
        {
            string[] lines = { "power_04", "power_05", "power_06" };
        }

        static Transform FindNamed(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        public void ForceCompleteForTests()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            foreach (var section in sections)
                for (int i = 0; i < section.lights.Count; i++)
                    if (section.lights[i]) section.lights[i].intensity = section.baseline[i];
            if (fan) fan.volume = .16f;
            LitSections = sections.Count;
            Running = false;
            Done = true;
        }
    }
}
