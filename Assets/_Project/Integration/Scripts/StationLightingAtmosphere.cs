using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 博物馆展陈级舱内/舱外灯光氛围协同控制器：
    /// - 舱内生活区暖白、核心科研大厅冷白、工位/宇航服展陈重点补光与穹顶地球冷蓝反光；
    /// - 在能源故障期间保持柔和压暗（不抢警报红光主戏），能源修好后平滑推亮至博物馆全亮档；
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
        [SerializeField] private float alarmAccentMultiplier = 0.42f;
        [SerializeField] private float normalAccentMultiplier = 1.0f;

        private readonly List<Light> interiorLights = new List<Light>();
        private readonly List<float> interiorBaseIntensities = new List<float>();
        private float currentMultiplier = 1f;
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
            bool powerFixed = StationMissionManager.Instance == null || StationMissionManager.Instance.IsPowerFixed;
            currentMultiplier = powerFixed ? normalAccentMultiplier : alarmAccentMultiplier;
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
            var mission = StationMissionManager.Instance;
            float targetMult = (mission == null || mission.IsPowerFixed) ? normalAccentMultiplier : alarmAccentMultiplier;
            currentMultiplier = Mathf.MoveTowards(currentMultiplier, targetMult, Time.deltaTime * 1.8f);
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
                for (int i = 0; i < interiorLights.Count; i++)
                {
                    var l = interiorLights[i];
                    if (l != null) l.intensity = interiorBaseIntensities[i] * currentMultiplier;
                }
            }
        }
    }
}
