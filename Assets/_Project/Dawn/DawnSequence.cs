using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceStationVR.Dawn
{
    // Install on scene load so rebuilding MainStation does not erase the berth.
    [DefaultExecutionOrder(900)]
    public sealed class DawnSequence : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Subscribe()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        static void Install(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "MainStation") return;
            var root = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "VR_Player_Rig");
#if UNITY_ANDROID && !UNITY_EDITOR
            if(root && !root.GetComponent<NeoControllerInput>()) root.AddComponent<NeoControllerInput>();
#endif
            if (root && !root.GetComponent<DawnSequence>()) root.AddComponent<DawnSequence>();
        }

        readonly List<SkinnedMeshRenderer> wings = new List<SkinnedMeshRenderer>();
        readonly List<SkinnedMeshRenderer> fingers = new List<SkinnedMeshRenderer>();
        readonly List<Behaviour> paused = new List<Behaviour>();
        EVAScreenFader fade;
        EVARoboticArmRide ride;
        Transform head, cargo;
        Light berthLight;
        CharacterController capsule;
        Vector3 savedPosition;
        Quaternion savedRotation;
        bool restoreCapsule;
        float elapsedOutside;
        public bool Opening { get; private set; }
        public float Release { get; private set; }
        public Transform BerthView => positioned ? head : null;
        public bool HandsVisible => !WaitingForStart && (!Opening || positioned && Release > .12f);

        void Awake()
        {
            var nodes = gameObject.scene.GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<Transform>(true))
                .GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            if (!nodes.TryGetValue("SpaceStation_Interior", out var inside)) return;
            nodes.TryGetValue("SpaceStation_Exterior", out var outside);
            // Reserve the sector between the two port radiators. The mast and dish
            // must stay out of both wing sweeps and the manipulator approach.
            if(nodes.TryGetValue("Ext_RelayAntenna",out var aerial))
            {
                aerial.RotateAround(new Vector3(0,.28f,0),Vector3.forward,-65f);
                aerial.position+=Vector3.forward*1.31f;
            }
            var model = Resources.Load<GameObject>("Dawn/DawnSet");
            var surface = Resources.Load<Material>("Dawn/DawnSurface");
            if (!model || !surface) return;
            var set = Instantiate(model);
            var room = new GameObject("Station_Dawn");
            room.transform.SetParent(inside,true);
            foreach (var r in set.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                Transform parent = room.transform;
                if (n.StartsWith("EVA_") || n.StartsWith("Arm_") || n.StartsWith("Ext_"))
                {
                    if (!outside) continue;
                    parent = outside;
                    string mount = n.StartsWith("Arm_") ? "Arm_EndEffector" :
                        n == "EVA_MLI_Detail" ? "EVA_ExtInspect_Thermal" :
                        n.StartsWith("EVA_GripBand_") ? "EVA_Handrail_" + n.Substring(n.Length - 2) : null;
                    if (mount != null && nodes.TryGetValue(mount, out var anchor)) parent = anchor;
                }
                r.transform.SetParent(parent,true);
                r.sharedMaterial = surface;
                if (n == "Ext_Cargo_42") cargo = r.transform;
                if (r is SkinnedMeshRenderer sk && sk.sharedMesh.blendShapeCount > 0)
                {
                    if (n.StartsWith("Station_Berth_")) wings.Add(sk);
                    if (n.StartsWith("Arm_Jaw_")) fingers.Add(sk);
                }
            }
            Destroy(set);
            if (wings.Count < 2) return;
            foreach (var pair in nodes)
                if (pair.Key == "SleepCabin1_Pillow" || pair.Key == "SleepCabin1_SleepBag" ||
                    pair.Key.StartsWith("SleepCabin1_Strap_") || ReplacedStorage(pair.Key))
                    if (pair.Value.TryGetComponent<Renderer>(out var r)) r.enabled = false;
            var camera = GetComponentInChildren<Camera>();
            if (!camera || !nodes.TryGetValue("EVA_SystemRoot", out var eva)) return;
            gameObject.AddComponent<OrionEquipment>().Install(nodes);
            if (nodes.TryGetValue("Station_HoloTerminal",out var terminal))
                terminal.gameObject.AddComponent<PatrolRoute>().Install(nodes);
            ride = eva.GetComponent<EVARoboticArmRide>();
            fade = eva.GetComponent<EVAScreenFader>();
            if (!fade) return;
            head = camera.transform;
            WaitingForStart = true;
            // The home screen owns the first rendered frame. Only the berth
            // transition should black out the view.
            fade.SetFadeImmediate(0);
        }

        static bool ReplacedStorage(string name)
        {
            if (!name.StartsWith("CTB_Bag_") && !name.StartsWith("CTB_Tag_") &&
                !name.StartsWith("CTB_Strap_")) return false;
            return name.EndsWith("_3_1") || name.EndsWith("_3_2") || name.EndsWith("_2_2");
        }

        void Pause(Behaviour b)
        {
            if (!b || !b.enabled) return;
            paused.Add(b);
            b.enabled = false;
        }

        public bool WaitingForStart { get; private set; }
        public bool CanSkip => positioned && Opening;

        IEnumerator Start()
        {
            // A scene with the presentation disabled must still leave the black fade.
            yield return null;
            if (WaitingForStart && !FindObjectOfType<Stage5.Stage5UIPolish>()) PlayOpening();
        }

        public void PlayOpening()
        {
            if (!WaitingForStart || !fade) return;
            fade.SetFadeImmediate(1);
            WaitingForStart=false;
            Opening=true;
            Release=0f;
            StartCoroutine(OpenBerth());
        }

        public void SkipOpening()
        {
            if (!WaitingForStart && !Opening) return;
            WaitingForStart=false;
            StopAllCoroutines();
            Restore();
            foreach (var wing in wings) if (wing) wing.SetBlendShapeWeight(0,100);
            Release=1f;
            if(fade) fade.SetFadeImmediate(0);
            Opening=false;
            FlightControlVoice.CancelCurrentIf("wake_00");
        }

        IEnumerator OpenBerth()
        {
            // Let the XR origin or desktop driver set its eye height before placement.
            yield return null;
            savedPosition = transform.position;
            savedRotation = transform.rotation;
            Pause(FindObjectOfType<StationMicroGravityPlayer>());
            Pause(FindObjectOfType<EVADesktopPreviewController>());
            foreach (var provider in GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.LocomotionProvider>())
                Pause(provider);
            capsule = GetComponent<CharacterController>();
            restoreCapsule = capsule && capsule.enabled;
            if (restoreCapsule) capsule.enabled = false;
            positioned = true;
            transform.rotation = Quaternion.Euler(0, -90, 0);
            transform.position += new Vector3(1.317f, .423f, 5.544f) - head.position;
            berthLight = new GameObject("Station_Berth_ReadingLight").AddComponent<Light>();
            berthLight.transform.position = new Vector3(1.314f, .594f, 5.48f);
            berthLight.range = .74f;
            berthLight.intensity = .078f;
            berthLight.color = new Color(1f,.86f,.72f);
            berthLight.shadows = LightShadows.None;
            yield return null;
            yield return fade.FadeTo(0f, .92f);
            yield return new WaitForSecondsRealtime(.72f);
            float start = Time.unscaledTime;
            while (Release < 1f)
            {
                Release = Mathf.Clamp01((Time.unscaledTime - start) / 1.85f);
                foreach (var wing in wings)
                    wing.SetBlendShapeWeight(0, Mathf.SmoothStep(0,100,Release));
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.52f);
            yield return fade.FadeTo(1f, .38f);
            Restore();
            yield return null;
            yield return fade.FadeTo(0f, .7f);
            Opening = false;
        }

        bool positioned;
        void Restore()
        {
            if (!positioned) return;
            positioned = false;
            if (berthLight) Destroy(berthLight.gameObject);
            transform.SetPositionAndRotation(savedPosition,savedRotation);
            if (restoreCapsule && capsule) capsule.enabled = true;
            foreach (var component in paused) if (component) component.enabled = true;
            paused.Clear();
        }

        void OnDisable()
        {
            if (Opening || WaitingForStart) SkipOpening();
        }

        void Update()
        {
            if (!cargo || !cargo.gameObject.activeInHierarchy) return;
            elapsedOutside += Time.deltaTime;
            var pos = cargo.position;
            pos.z = Mathf.SmoothStep(19f,12.3f,elapsedOutside/30f);
            cargo.position = pos;
            // Leave Ext_Cargo_42 on its independent approach. The transfer rig owns
            // the three existing jaws while an equipment case is in transit.
            if(ride && ride.Freight && ride.Freight.Busy) return;
            foreach (var jaw in fingers)
                jaw.SetBlendShapeWeight(0, Mathf.MoveTowards(jaw.GetBlendShapeWeight(0),
                    ride && ride.IsRiding ? 100f : 0f, 72f * Time.deltaTime));
        }
    }
}



