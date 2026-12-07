using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace StarPatrol.UI
{
    /// <summary>
    /// 全局任务状态机（成员 C）。三系统修复状态 / 红光警报→冷白光 / 计时 / 只开一次舷窗 / S·A 评级 / 整局重置。
    /// 解耦：不引用成员 B、D 的类型；重置时按「约定方法名」反射调用，谁实现了就调用谁，没实现就跳过。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationMissionManager : MonoBehaviour
    {
        public enum StationKind { Power = 0, LifeSupport = 1, BioLab = 2 }

        [Header("灯光：开局红光警报 → 全修复后冷白")]
        public List<Light> cabinLights = new List<Light>();
        public Color alarmColor = new Color(0.45f, 0.03f, 0.03f);
        public Color normalColor = new Color(0.86f, 0.92f, 1f);
        public float normalIntensity = 2.2f;
        [Tooltip("0 = 关闭警报闪烁")]
        [Range(0f, 1f)] public float alarmFlickerAmount = 0.35f;
        public float alarmFlickerSpeed = 5.5f;

        [Header("舷窗遮光板：沿本地竖直轴收拢，保留初始高度 18%")]
        [Range(0.05f, 0.5f)] public float shutterClosedHeightRatio = 0.18f;
        public float shutterDuration = 2.2f;
        public AnimationCurve shutterEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("评级：总耗时 < 120 秒评 S，其余 A")]
        public float sRankSeconds = 120f;

        [Header("面板")]
        public List<GameObject> sciencePanels = new List<GameObject>();
        public GameObject resultPanel;
        public TMPro.TMP_Text resultSummaryText;

        [Header("额外复位目标：任何组件只要实现 ResetForNewRound() 拖进来即可")]
        public List<MonoBehaviour> customResetTargets = new List<MonoBehaviour>();

        [Header("调试")]
        public bool autoStartOnPlay = false;

        [Header("事件：供成员 D / UI 绑定")]
        public UnityEvent OnPowerFixedEvent = new UnityEvent();
        public UnityEvent OnLifeFixedEvent = new UnityEvent();
        public UnityEvent OnBioFixedEvent = new UnityEvent();
        public UnityEvent OnAllFixedEvent = new UnityEvent();
        public UnityEvent OnMissionResetEvent = new UnityEvent();

        public bool IsPowerFixed => fixedStates[0];
        public bool IsLifeFixed => fixedStates[1];
        public bool IsBioFixed => fixedStates[2];
        public bool IsAllFixed => IsPowerFixed && IsLifeFixed && IsBioFixed;
        public bool IsMissionRunning { get; private set; }
        public bool IsMissionComplete { get; private set; }
        public float ElapsedSeconds => elapsed;
        public float TotalTime { get; private set; }
        public int FixedCount => (IsPowerFixed ? 1 : 0) + (IsLifeFixed ? 1 : 0) + (IsBioFixed ? 1 : 0);
        public string Grade => TotalTime <= sRankSeconds ? "S" : "A";

        readonly bool[] fixedStates = new bool[3];
        readonly List<LightSetup> lightSetups = new List<LightSetup>();
        readonly Transform[] shutterNodes = new Transform[2];
        readonly Vector3[] origPos = new Vector3[2];
        readonly Vector3[] origScale = new Vector3[2];
        bool shutterCached;
        float elapsed;
        bool resultShown;
        bool suppressEvents;
        Coroutine shutterRoutine;

        struct LightSetup
        {
            public Light light;
            public float baseIntensity;
            public float flickerSpeed;
        }

        void Awake()
        {
            CaptureLights();
            ResetLights();
            RestoreShutters();
            HideEventPanels();
            if (autoStartOnPlay) StartCoroutine(StartMissionNextFrame());
        }

        IEnumerator StartMissionNextFrame()
        {
            yield return null;
            StartMission();
        }

        // ------------------------------------------------------------ 对外接口
        public void StartMission()
        {
            if (IsMissionRunning) return;
            IsMissionRunning = true;
            IsMissionComplete = false;
            resultShown = false;
            elapsed = 0f;
            TotalTime = 0f;
            for (int i = 0; i < fixedStates.Length; i++) fixedStates[i] = false;
            ResetLights();
            RestoreShutters();
            HideEventPanels();
            Debug.Log("[C] 巡检开始：红光警报模式");
        }

        public void CompletePowerRepair() => CompleteRepair((int)StationKind.Power);
        public void CompleteLifeRepair() => CompleteRepair((int)StationKind.LifeSupport);
        public void CompleteBioRepair() => CompleteRepair((int)StationKind.BioLab);

        /// <summary>整局重置：停协程 → 屏蔽事件 → 释放选择/复位三站与道具 → 灯光/舷窗/面板/计时复位</summary>
        public void RestartMission()
        {
            if (shutterRoutine != null) { StopCoroutine(shutterRoutine); shutterRoutine = null; }
            suppressEvents = true;

            IsMissionRunning = false;
            IsMissionComplete = false;
            resultShown = false;
            elapsed = 0f;
            TotalTime = 0f;
            for (int i = 0; i < fixedStates.Length; i++) fixedStates[i] = false;

            InvokeByConvention(CVars.ReleaseSelectionMethod);
            InvokeByConvention(CVars.ResetStationMethod);
            InvokeByConvention(CVars.ResetPropMethod);

            for (int i = 0; i < customResetTargets.Count; i++)
            {
                var mb = customResetTargets[i];
                if (mb != null) mb.SendMessage(CVars.ResetTargetMethod, SendMessageOptions.DontRequireReceiver);
            }

            ResetLights();
            RestoreShutters();
            HideEventPanels();
            OnMissionResetEvent?.Invoke();
            suppressEvents = false;
            Debug.Log("[C] 整局已重置（事件已屏蔽，避免复位期间误触发完成）");
        }

        /// <summary>把遮光板节点交给状态机管理（场景生成器 / 组长合图时调用一次）</summary>
        public void SetShutters(Transform top, Transform bottom)
        {
            shutterNodes[0] = top;
            shutterNodes[1] = bottom;
            CacheShutterTransforms();
        }

        // ------------------------------------------------------------ 内部逻辑
        void CompleteRepair(int index)
        {
            if (suppressEvents || !IsMissionRunning)
            {
                Debug.LogWarning("[C] 未开赛或复位进行中，修复事件 " + index + " 被忽略");
                return;
            }
            if (fixedStates[index])
            {
                Debug.LogWarning("[C] 系统 " + index + " 本轮已修复，重复事件被忽略");
                return;
            }
            fixedStates[index] = true;

            switch ((StationKind)index)
            {
                case StationKind.Power:
                    if (!IsAllFixed) SetLightsNormal();
                    OnPowerFixedEvent?.Invoke();
                    break;
                case StationKind.LifeSupport: OnLifeFixedEvent?.Invoke(); break;
                case StationKind.BioLab: OnBioFixedEvent?.Invoke(); break;
            }
            Debug.Log("[C] 修复完成：" + index + "，进度 " + FixedCount + "/3");

            if (IsAllFixed && !IsMissionComplete)
            {
                IsMissionComplete = true;
                TotalTime = elapsed;
                OnAllFixedEvent?.Invoke();
                if (shutterRoutine == null) shutterRoutine = StartCoroutine(OpenWindowRoutine());
            }
        }

        void Update()
        {
            if (IsMissionRunning && !IsMissionComplete) elapsed += Time.deltaTime;

            for (int i = 0; i < lightSetups.Count; i++)
            {
                var s = lightSetups[i];
                if (s.light == null || s.flickerSpeed <= 0f) continue;
                float f = 0.75f + 0.25f * Mathf.Sin(Time.time * s.flickerSpeed);
                s.light.intensity = s.baseIntensity * Mathf.Lerp(1f, f, alarmFlickerAmount);
                lightSetups[i] = s;
            }
        }

        void CaptureLights()
        {
            if (cabinLights != null && cabinLights.Count > 0)
            {
                for (int i = 0; i < cabinLights.Count; i++)
                {
                    var l = cabinLights[i];
                    if (l == null) continue;
                    lightSetups.Add(new LightSetup { light = l, baseIntensity = Mathf.Max(0.01f, l.intensity) });
                }
            }
            else
            {
                foreach (var l in FindObjectsOfType<Light>())
                {
                    if (l == null || l.type == LightType.Directional) continue;
                    lightSetups.Add(new LightSetup { light = l, baseIntensity = Mathf.Max(0.01f, l.intensity) });
                }
            }
        }

        void ResetLights()
        {
            for (int i = 0; i < lightSetups.Count; i++)
            {
                var s = lightSetups[i];
                if (s.light == null) continue;
                s.light.color = alarmColor;
                s.light.intensity = s.baseIntensity;
                s.flickerSpeed = alarmFlickerAmount > 0f ? alarmFlickerSpeed : 0f;
                lightSetups[i] = s;
            }
        }

        void SetLightsNormal()
        {
            for (int i = 0; i < lightSetups.Count; i++)
            {
                var s = lightSetups[i];
                if (s.light == null) continue;
                s.light.color = normalColor;
                s.light.intensity = Mathf.Max(normalIntensity, s.baseIntensity);
                s.flickerSpeed = 0f;
                lightSetups[i] = s;
            }
        }

        void CacheShutterTransforms()
        {
            for (int i = 0; i < 2; i++)
            {
                if (shutterNodes[i] == null) continue;
                origPos[i] = shutterNodes[i].localPosition;
                origScale[i] = shutterNodes[i].localScale;
            }
            shutterCached = shutterNodes[0] != null || shutterNodes[1] != null;
        }

        void RestoreShutters()
        {
            if (!shutterCached) return;
            for (int i = 0; i < 2; i++)
            {
                if (shutterNodes[i] == null) continue;
                shutterNodes[i].localPosition = origPos[i];
                shutterNodes[i].localScale = origScale[i];
            }
        }

        IEnumerator OpenWindowRoutine()
        {
            yield return new WaitForSeconds(0.6f);

            float t = 0f;
            while (t < shutterDuration)
            {
                t += Time.deltaTime;
                float k = shutterEase.Evaluate(Mathf.Clamp01(t / shutterDuration));
                for (int i = 0; i < 2; i++)
                {
                    var n = shutterNodes[i];
                    if (n == null) continue;
                    Vector3 axis = i == 0 ? Vector3.up : Vector3.down;
                    Vector3 end = origPos[i] + axis * (origScale[i].y * 0.5f);
                    n.localPosition = Vector3.Lerp(origPos[i], end, k);
                    n.localScale = Vector3.Lerp(origScale[i],
                        new Vector3(origScale[i].x, origScale[i].y * shutterClosedHeightRatio, origScale[i].z), k);
                }
                yield return null;
            }
            ShowResult();
            shutterRoutine = null;
        }

        void ShowResult()
        {
            if (resultShown) return;
            resultShown = true;
            if (resultPanel != null) resultPanel.SetActive(true);
            if (resultSummaryText != null)
                resultSummaryText.text = string.Format("总耗时 {0:F1} 秒\n评级 {1}\n徽章：星穹巡检官 · 一级", TotalTime, Grade);
            Debug.Log("[C] 巡检完成，总耗时 " + TotalTime.ToString("F1") + " 秒，评级 " + Grade);
        }

        void HideEventPanels()
        {
            if (resultPanel != null) resultPanel.SetActive(false);
            for (int i = 0; i < sciencePanels.Count; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
        }

        void InvokeByConvention(string methodName)
        {
            foreach (var mb in FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null || mb == this) continue;
                var m = mb.GetType().GetMethod(methodName,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null, System.Type.EmptyTypes, null);
                if (m == null || m.ReturnType != typeof(void)) continue;
                try { m.Invoke(mb, null); }
                catch (System.Exception e) { Debug.LogWarning("[C] 调用 " + mb.GetType().Name + "." + methodName + " 失败：" + e.Message); }
            }
        }
    }

    /// <summary>与成员 B / D 约定的方法名，集中在此改名即可</summary>
    public static class CVars
    {
        public const string ReleaseSelectionMethod = "ReleaseSelection";
        public const string ResetStationMethod = "ResetStation";
        public const string ResetPropMethod = "ResetToSpawn";
        public const string ResetTargetMethod = "ResetForNewRound";
    }
}
