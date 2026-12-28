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
        [SerializeField] private int standalonePixelLightCount = 8;

        private bool isPcProfile;

        public bool IsPcFlagshipProfile => isPcProfile;

        private void Awake()
        {
            ApplyProfile();
#if UNITY_ANDROID && !UNITY_EDITOR
            StartCoroutine(ConfirmNeoProfile());
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private System.Collections.IEnumerator ConfirmNeoProfile()
        {
            yield return new WaitForSecondsRealtime(2);
            bool ffr=Unity.XR.PXR.PXR_FoveationRendering.SetFoveationLevel(Unity.XR.PXR.FoveationLevel.Med,false);
            var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Debug.Log($"[NeoPerf] pipeline={pipeline?.name} scale={pipeline?.renderScale} samples={pipeline?.msaaSampleCount} eye={XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight} ffr={ffr} refresh={Unity.XR.PXR.PXR_System.GetSystemDisplayFrequency()}");
        }
#endif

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
            QualitySettings.anisotropicFiltering = isPcProfile?AnisotropicFiltering.ForceEnable:AnisotropicFiltering.Enable;
            QualitySettings.realtimeReflectionProbes = isPcProfile;

            if (isPcProfile)
            {
                Application.targetFrameRate = pcTargetFrameRate;
                QualitySettings.pixelLightCount = pcPixelLightCount;
                QualitySettings.shadowDistance = pcShadowDistance;
                QualitySettings.lodBias = 2.0f;

                bool xrActive = XRSettings.enabled && XRSettings.isDeviceActive;
                if (xrActive)
                {
                    // Avoid double supersampling (eyeScale * renderScale = 2.44x pixel fill)
                    XRSettings.eyeTextureResolutionScale = pcEyeResolutionScale;
                }

                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                {
                    urp.renderScale = xrActive ? 1.0f : pcRenderScale;
                    urp.shadowDistance = pcShadowDistance;
                }
            }
            else
            {
                Application.targetFrameRate = standaloneTargetFrameRate;
                QualitySettings.pixelLightCount = standalonePixelLightCount;
                QualitySettings.shadowDistance = 0;
                QualitySettings.lodBias = .75f;
                // URP drives the XR swapchain scale from the Neo3 quality asset.
                // Avoid a second eye texture reallocation during XR startup.
                foreach(var cam in FindObjectsOfType<Camera>(true))
                {
                    cam.allowHDR=false;
                    cam.allowMSAA=false;
                    if(!cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)) continue;
                    data.renderPostProcessing=false;
                    data.renderShadows=false;
                    data.requiresColorOption=CameraOverrideOption.Off;
                    data.requiresDepthOption=CameraOverrideOption.Off;
                }
            }

            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

    }
}
