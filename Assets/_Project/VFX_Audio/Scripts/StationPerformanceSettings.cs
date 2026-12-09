using UnityEngine;
using UnityEngine.XR;

namespace SpaceStationVR.MemberD
{
    /// <summary>
    /// Pico Neo 3 运行时性能基线（成员 D / Prompt D-3 第 3 条）。
    /// 目标：72 Hz 档位下稳定 72 FPS。挂在测试/正式场景任意常驻物体上即可，
    /// 只影响运行时的 QualitySettings 副本，不会改动仓库里的 QualitySettings.asset，
    /// 因此不会和成员 B/C 的工程配置打架。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationPerformanceSettings : MonoBehaviour
    {
        [Header("帧率")]
        [Tooltip("Pico Neo 3 72Hz 档位：目标帧率 72")]
        public int targetFrameRate = 72;

        [Tooltip("VR 下必须关闭垂直同步，否则会出现画面撕裂/半帧抖动")]
        public bool disableVSync = true;

        [Header("渲染开销")]
        [Tooltip("阴影距离：舱内 15~20 米足够，默认 50 米太贵")]
        public float shadowDistance = 18f;

        [Tooltip("实时像素光数量上限（补光点光源等）")]
        public int pixelLightCount = 1;

        [Tooltip("眼睛纹理分辨率缩放，1 = 原生")]
        [Range(0.5f, 1.5f)] public float eyeTextureResolutionScale = 1f;

        [Tooltip("开启遮挡网格，VR 里省 GPU 的常规操作")]
        public bool useOcclusionMesh = true;

        [Header("其它")]
        public bool neverSleep = true;
        public bool applyOnAwake = true;

        void Awake()
        {
            if (applyOnAwake) Apply();
        }

        /// <summary>应用全部性能设置（可重复调用，幂等）。</summary>
        public void Apply()
        {
            Application.targetFrameRate = targetFrameRate;

            if (disableVSync) QualitySettings.vSyncCount = 0;
            QualitySettings.shadowDistance = shadowDistance;
            QualitySettings.pixelLightCount = pixelLightCount;

            if (XRSettings.enabled)
            {
                XRSettings.eyeTextureResolutionScale = eyeTextureResolutionScale;
                XRSettings.useOcclusionMesh = useOcclusionMesh;
            }

            if (neverSleep) Screen.sleepTimeout = SleepTimeout.NeverSleep;

            LogDeviceInfo();
        }

        /// <summary>把当前 XR/画质状态打到控制台，方便把真机数据抄进测试报告。</summary>
        public void LogDeviceInfo()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[StationPerformanceSettings] 性能基线已应用：");
            sb.AppendLine($"  targetFrameRate = {Application.targetFrameRate}");
            sb.AppendLine($"  vSyncCount = {QualitySettings.vSyncCount}, 当前质量档 = {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            sb.AppendLine($"  shadowDistance = {QualitySettings.shadowDistance}, pixelLightCount = {QualitySettings.pixelLightCount}");
            sb.AppendLine($"  colorSpace = {QualitySettings.activeColorSpace}");
            sb.AppendLine($"  XRSettings.enabled = {XRSettings.enabled}, isDeviceActive = {XRSettings.isDeviceActive}");
            sb.AppendLine($"  loadedDeviceName = '{XRSettings.loadedDeviceName}'");
            sb.AppendLine($"  eyeTexture = {XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight}, scale = {XRSettings.eyeTextureResolutionScale}");
            sb.AppendLine($"  stereoRenderingMode = {XRSettings.stereoRenderingMode}");

            if (XRSettings.isDeviceActive)
            {
                var displays = new System.Collections.Generic.List<XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(displays);
                foreach (var d in displays)
                {
                    if (d == null) continue;
                    string hz = d.TryGetDisplayRefreshRate(out float refreshRate) ? $"{refreshRate:0.##} Hz" : "未知";
                    sb.AppendLine($"  XRDisplaySubsystem: running={d.running}, 刷新率={hz}");
                }
            }

            Debug.Log(sb.ToString(), this);
        }
    }
}
