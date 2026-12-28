using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 博物馆展陈级舱内/舱外灯光氛围协同控制器：
    /// - 舱内生活区暖白、核心科研大厅冷白、工位/宇航服展陈重点补光与穹顶地球冷蓝反光；
    /// - 在能源故障期间使用独立低压回路，能源修好后平滑推亮至博物馆全亮档；
    /// - 出舱进入 EVA 太空漫步（SpaceStation_Exterior 激活）时自动切换为舱外轨道地球反光补光，
    ///   且完全不触碰 StationMissionManager.cabinLights（4 盏主舱灯仍归状态机独享）。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationLightingAtmosphere : MonoBehaviour
    {
        [SerializeField] private GameObject spaceStationInterior;
        [SerializeField] private GameObject spaceStationExterior;
        [SerializeField] private GameObject interiorAccentGroup;
        [SerializeField] private GameObject exteriorAccentGroup;
        [SerializeField] private float alarmAccentMultiplier = 0.24f;
        [SerializeField] private float normalAccentMultiplier = 1.0f;

        private readonly List<Light> interiorLights = new List<Light>();
        private readonly List<float> interiorBaseIntensities = new List<float>();
        private SpaceStationVR.Dawn.OrbitObservatory observatory;
        private bool lastExteriorActive;

        public void Bind(GameObject interior, GameObject exterior, GameObject interiorAccents, GameObject exteriorAccents)
        {
            spaceStationInterior = interior;
            spaceStationExterior = exterior;
            interiorAccentGroup = interiorAccents;
            exteriorAccentGroup = exteriorAccents;
        }

        private void Awake()
        {
            if (spaceStationInterior == null) spaceStationInterior = GameObject.Find("SpaceStation_Interior");
            if (spaceStationExterior == null) spaceStationExterior = GameObject.Find("SpaceStation_Exterior");
            CacheInteriorLights();
        }

        private void Start()
        {
            ApplyLightState(forceGroupSync: true);
        }

        private void CacheInteriorLights()
        {
            interiorLights.Clear();
            interiorBaseIntensities.Clear();
            if (interiorAccentGroup == null) return;

            var lights = interiorAccentGroup.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                interiorLights.Add(lights[i]);
                interiorBaseIntensities.Add(lights[i].intensity);
            }
        }

        private void Update()
        {
            ApplyLightState(forceGroupSync: false);
        }

        private void ApplyLightState(bool forceGroupSync)
        {
            bool extActive = spaceStationExterior != null && spaceStationExterior.activeInHierarchy;
            if (forceGroupSync || extActive != lastExteriorActive)
            {
                lastExteriorActive = extActive;
                if (interiorAccentGroup != null) interiorAccentGroup.SetActive(!extActive);
                if (exteriorAccentGroup != null) exteriorAccentGroup.SetActive(extActive);
            }

            if (!extActive)
            {
                if (!observatory) observatory = FindObjectOfType<SpaceStationVR.Dawn.OrbitObservatory>();
                bool observatoryActive = observatory != null && observatory.isActiveAndEnabled;
                for (int i = 0; i < interiorLights.Count; i++)
                {
                    var l = interiorLights[i];
                    if (!l) continue;
                    if (observatoryActive && l.name == "Accent_Cupola_EarthBounce") continue;
                    var mission = StationMissionManager.Instance;
                    float level = mission ? mission.CabinPower(l.transform.position.z) : 1f;
                    float low = Mathf.Min(.24f, alarmAccentMultiplier);
                    l.intensity = interiorBaseIntensities[i] * Mathf.Lerp(low, normalAccentMultiplier, level);
                }
            }
        }
    }
}
