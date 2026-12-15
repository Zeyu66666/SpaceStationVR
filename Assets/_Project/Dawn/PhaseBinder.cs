using System.Collections;
using System.Linq;
using StarPatrol.UI;
using SpaceStationVR.EVA;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceStationVR.Dawn
{
    // Boots the Dawn layer on the real MainStation scene: voice, per-station device logic, power cascade,
    // guidance, window/return direction. Everything is installed at runtime so the scene asset stays untouched.
    [DefaultExecutionOrder(940)]
    public sealed class PhaseBinder : MonoBehaviour
    {
        public static PhaseBinder Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "MainStation") return;
            var rig = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "VR_Player_Rig");
            if (!rig) return;
            var host = new GameObject("Dawn_PhaseDirector");
            host.AddComponent<PhaseBinder>();
        }

        StationMissionManager mission;
        DawnSequence dawn;
        FlightControlVoice voice;
        StationOps ops;
        GuidanceDirector guidance;
        ViewAndReturnDirector view;
        CabinPowerCascade cascade;
        bool ready;
        bool wakeSaid;
        bool missionWasRunning;

        public bool Ready => ready;
        public StationOps Ops => ops;
        public GuidanceDirector Guidance => guidance;
        public ViewAndReturnDirector View => view;
        public CabinPowerCascade Cascade => cascade;
        public FlightControlVoice Voice => voice;

        void Awake()
        {
            Instance = this;
            voice = gameObject.AddComponent<FlightControlVoice>();
        }

        void Start()
        {
            StartCoroutine(Boot());
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (mission) mission.OnMissionResetEvent.RemoveListener(HandleReset);
        }

        IEnumerator Boot()
        {
            yield return null;
            mission = StationMissionManager.Instance;
            if (!mission)
            {
                Debug.LogWarning("[Dawn] 未找到 StationMissionManager，三阶段增强未装配。");
                yield break;
            }
            var camera = Camera.main;
            if (!camera)
            {
                Debug.LogWarning("[Dawn] 未找到主相机，三阶段增强未装配。");
                yield break;
            }
            // Full patrol waits for the player at the dome; short patrol still auto-opens.
            mission.openWindowOnAllFixed = false;
            dawn = FindObjectOfType<DawnSequence>();
            var evaRoot = FindNamed("EVA_SystemRoot");
            var airlock = evaRoot ? evaRoot.GetComponent<EVAAirlockSequence>() : null;
            var inspect = evaRoot ? evaRoot.GetComponent<EVAInspectController>() : null;
            var holo = FindObjectOfType<HoloUIManager>();
            if(dawn && airlock) gameObject.AddComponent<OrbitTraverse>().Install(dawn.transform,camera.transform);

            ops = gameObject.AddComponent<StationOps>();
            if (!ops.Install(mission, camera.transform))
            {
                Debug.LogWarning("[Dawn] StationOps 装配不完整，站点增强降级。");
            }
            if (ops.Stations.Count == 3)
            {
                gameObject.AddComponent<OrbitHardware>().Install(ops, mission);
                gameObject.AddComponent<OrbitHabitat>().Install();
                gameObject.AddComponent<OrbitObservatory>().Install(ops, mission);
            }
            gameObject.AddComponent<OrbitRecorder>().Install(mission,airlock,camera);
            cascade = gameObject.AddComponent<CabinPowerCascade>();
            cascade.Install(mission, transform);
            guidance = gameObject.AddComponent<GuidanceDirector>();
            guidance.Install(ops, mission, camera.transform);
            view = gameObject.AddComponent<ViewAndReturnDirector>();
            view.Install(mission, airlock, inspect, holo, camera.transform);
            var stage4 = gameObject.AddComponent<SpaceStationVR.EVA.EVAStage4Controller>();
            stage4.Install();
            mission.OnMissionResetEvent.AddListener(HandleReset);
            ready = true;
            Debug.Log("[Dawn] 三阶段增强已装配：语音/站点操作/复电序列/分层指引/观景返航。");
        }

        void HandleReset()
        {
            if (voice) voice.ResetVoice();
            missionWasRunning = false;
        }

        void Update()
        {
            if (!ready || !mission) return;
            if (!wakeSaid && dawn)
            {
                // DawnSequence already fades in; speak once the berth starts to open.
                if (dawn.Opening && dawn.Release > .02f)
                {
                    wakeSaid = true;
                    FlightControlVoice.Say("wake_00");
                }
            }
            if (mission.IsMissionRunning && !missionWasRunning) missionWasRunning = true;
            if (!mission.IsMissionRunning) missionWasRunning = false;
        }

        static GameObject FindNamed(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t.gameObject;
            return null;
        }
    }
}
