using System.Collections;
using System.IO;
using SpaceStationVR.MemberD;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceStationVR.Stage5
{
    public sealed class Stage5Bootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "MainStation") return;
            string flag = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "stage5_suppress.flag"));
            if (File.Exists(flag)) return;
            if (FindObjectOfType<Stage5Bootstrap>()) return;
            var go = new GameObject("Stage5_Presentation");
            go.AddComponent<Stage5Bootstrap>();
        }

        void Start()
        {
            gameObject.AddComponent<Stage5ArtDirector>();
            gameObject.AddComponent<Stage5UIPolish>();
            gameObject.AddComponent<Stage5EarthPolish>();
            gameObject.AddComponent<Stage5AudioPolish>();
        }
    }

    public sealed class Stage5EarthPolish : MonoBehaviour
    {
        IEnumerator Start()
        {
            yield return new WaitForSeconds(.45f);
            var observatory=FindObjectOfType<SpaceStationVR.Dawn.OrbitObservatory>();
            if (observatory && observatory.enabled && observatory.HasHorizon) yield break;
            var earthMat = Resources.Load<Material>("Stage5/S5_Earth_4K");
            var atmoMat = Resources.Load<Material>("Stage5/S5_EarthAtmosphere");
            if (!earthMat) yield break;
            var day = earthMat.GetTexture("_BaseMap") as Texture2D;
            var night = earthMat.GetTexture("_NightMap") as Texture2D;
            var clouds = earthMat.GetTexture("_CloudMap") as Texture2D;
            if (day && night && clouds)
                Debug.Log($"[Stage5] Earth maps day={day.width}x{day.height}/{day.format} night={night.width}x{night.height} clouds={clouds.width}x{clouds.height}");
            foreach (var r in FindObjectsOfType<Renderer>(true))
            {
                if (r == null) continue;
                if (r.name == "Exterior_Earth")
                {
                    r.sharedMaterial = earthMat;
                }
                else if (r.name.Contains("Exterior_Earth_Atmosphere") && atmoMat)
                {
                    r.sharedMaterial = atmoMat;
                }
            }
            foreach (var rot in FindObjectsOfType<global::SpaceStationVR.MemberD.EarthRotator>(true))
            {
                rot.degreesPerSecond = .75f;
                rot.axisTilt = 23.4f;
            }
        }
    }

    public sealed class Stage5AudioPolish : MonoBehaviour
    {
        AudioSource cabinHum;
        float targetHum = .10f;
        float lastPower = -1f;

        IEnumerator Start()
        {
            yield return new WaitForSeconds(.35f);
            foreach (var src in FindObjectsOfType<AudioSource>(true))
            {
                if (src && src.name == "AudioSource_CabinECLSSHum")
                {
                    cabinHum = src;
                    break;
                }
            }
            if (cabinHum)
            {
                cabinHum.volume = .09f;
                cabinHum.spatialBlend = .28f;
                cabinHum.minDistance = 2f;
                cabinHum.maxDistance = 20f;
            }
            var mgr = FindObjectOfType<StationAudioManager>();
            if (mgr)
            {
                mgr.bgmVolume = .16f;
                mgr.alertVolume = .34f;
            }
        }

        void Update()
        {
            if (!cabinHum) return;
            var mission = StarPatrol.UI.StationMissionManager.Instance;
            float p = mission && mission.IsPowerFixed ? (mission.IsAllFixed ? .18f : .15f) : .09f;
            if (!Mathf.Approximately(lastPower, p))
            {
                lastPower = p;
                targetHum = p;
            }
            cabinHum.volume = Mathf.MoveTowards(cabinHum.volume, targetHum, Time.deltaTime * .055f);
        }
    }
}
