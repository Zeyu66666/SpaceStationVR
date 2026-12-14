using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 博物馆展陈级画质自适应配置器（自动区分 PCVR 旗舰画质与 Standalone 一体机）：
    /// - PC / Editor / PCVR 连接头显：不限制帧数上限（targetFrameRate = -1）、8 像素光、60m 软阴影、
    ///   RenderScale = 1.25 超采样、16x 强制各向异性过滤、零 Mip 降级；
    /// - Android 一体机（Pico Standalone）：自动回落安全 72Hz 档位，不修改成员 D 源码。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public class StationQualityProfile : MonoBehaviour
    {
        [Header("PCVR 旗舰画质参数（PC / Editor）")]
        [Tooltip("-1 表示不限制帧数上限（按 PC / 头显最大性能输出）")]
        [SerializeField] private int pcTargetFrameRate = -1;
        [SerializeField] private int pcPixelLightCount = 8;
        [SerializeField] private float pcShadowDistance = 60f;
        [Range(1.0f, 1.5f)] [SerializeField] private float pcRenderScale = 1.25f;
        [Range(1.0f, 1.5f)] [SerializeField] private float pcEyeResolutionScale = 1.25f;

        [Header("Standalone 一体机兜底参数（Android）")]
        [SerializeField] private int standaloneTargetFrameRate = 72;
        [SerializeField] private int standalonePixelLightCount = 2;
        [SerializeField] private float standaloneShadowDistance = 24f;
        [Range(0.75f, 1.2f)] [SerializeField] private float standaloneRenderScale = 1.0f;
        [Range(0.75f, 1.2f)] [SerializeField] private float standaloneEyeResolutionScale = 1.0f;

        private bool isPcProfile;

        public bool IsPcFlagshipProfile => isPcProfile;

        private void Awake()
        {
            ApplyProfile();
        }

        private void Start()
        {
            // 在 StationPerformanceSettings.Awake 之后再次加固，确保 PCVR 高画质不被旧 72FPS 低配覆盖
            ApplyProfile();
        }

        public void ApplyProfile()
        {
            isPcProfile = Application.platform != RuntimePlatform.Android;

            QualitySettings.vSyncCount = 0;
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.realtimeReflectionProbes = true;

            if (isPcProfile)
            {
                Application.targetFrameRate = pcTargetFrameRate;
                QualitySettings.pixelLightCount = pcPixelLightCount;
                QualitySettings.shadowDistance = pcShadowDistance;
                QualitySettings.lodBias = 2.0f;

                if (XRSettings.enabled)
                {
                    XRSettings.eyeTextureResolutionScale = pcEyeResolutionScale;
                }

                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                {
                    urp.renderScale = pcRenderScale;
                    urp.shadowDistance = pcShadowDistance;
                }
            }
            else
            {
                Application.targetFrameRate = standaloneTargetFrameRate;
                QualitySettings.pixelLightCount = standalonePixelLightCount;
                QualitySettings.shadowDistance = standaloneShadowDistance;

                if (XRSettings.enabled)
                {
                    XRSettings.eyeTextureResolutionScale = standaloneEyeResolutionScale;
                }

                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                {
                    urp.renderScale = standaloneRenderScale;
                    urp.shadowDistance = standaloneShadowDistance;
                }
            }

            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }
    }
}
