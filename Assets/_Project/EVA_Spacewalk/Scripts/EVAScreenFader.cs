using System.Collections;
using UnityEngine;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// VR Single-Pass 兼容的黑屏过渡与防晕动边缘晕影（Tunneling Vignette）。
    /// 挂在主相机前方 0.14m 处，仅在淡入淡出或喷气/跃迁时启用渲染，平时零额外绘制开销。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAScreenFader : MonoBehaviour
    {
        private static readonly int FadeAlphaId = Shader.PropertyToID("_FadeAlpha");
        private static readonly int VignetteStrengthId = Shader.PropertyToID("_VignetteStrength");
        private static readonly int VignetteRadiusId = Shader.PropertyToID("_VignetteRadius");
        private static readonly int HelmetVisorId = Shader.PropertyToID("_HelmetVisor");
        private static readonly int GoldTintId = Shader.PropertyToID("_GoldTint");

        [SerializeField] private Camera targetCamera;
        [SerializeField] private Material overlayMaterial;
        [SerializeField] private float quadDistance = 0.14f;
        [SerializeField] private float quadScale = 0.42f;

        private MeshRenderer overlayRenderer;
        private Material runtimeMat;
        private float currentFade;
        private float currentVignette;
        private float targetVignette;
        private float currentHelmet;
        private float targetHelmet;
        private float currentGold;
        private float targetGold;

        public float CurrentFade => currentFade;
        public float CurrentVignette => currentVignette;

        public void Bind(Camera cam, Material mat)
        {
            targetCamera = cam;
            overlayMaterial = mat;
        }

        private void Awake()
        {
            EnsureOverlayQuad();
        }

        private void OnDestroy()
        {
            if (runtimeMat != null)
            {
                Destroy(runtimeMat);
            }
        }

        private void Update()
        {
            bool dirty = false;
            if (Mathf.Abs(currentVignette - targetVignette) > 0.001f)
            {
                currentVignette = Mathf.MoveTowards(currentVignette, targetVignette, Time.unscaledDeltaTime * 3.5f);
                dirty = true;
            }
            if (Mathf.Abs(currentHelmet - targetHelmet) > 0.001f)
            {
                currentHelmet = Mathf.MoveTowards(currentHelmet, targetHelmet, Time.unscaledDeltaTime * 3.0f);
                dirty = true;
            }
            if (Mathf.Abs(currentGold - targetGold) > 0.001f)
            {
                currentGold = Mathf.MoveTowards(currentGold, targetGold, Time.unscaledDeltaTime * 4.5f);
                dirty = true;
            }
            if (dirty) ApplyMaterialState();
            FitOverlayQuadToFrustum();
        }

        private void FitOverlayQuadToFrustum()
        {
            if (overlayRenderer == null || !overlayRenderer.enabled) return;
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;
            // Match quad bounds to the visible camera frustum so the curved helmet visor rim sits cleanly at screen corners
            float h = 2f * quadDistance * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f) * 1.04f;
            float w = h * Mathf.Max(1.0f, cam.aspect);
            var t = overlayRenderer.transform;
            if (Mathf.Abs(t.localScale.x - w) > 0.002f || Mathf.Abs(t.localScale.y - h) > 0.002f)
                t.localScale = new Vector3(w, h, 1f);
        }

        public void SetHelmetVisor(bool helmetOn, bool goldFilter)
        {
            // Keep screen completely clean (1216 realistic photographic view) with zero extra overlay quad overdraw.
            targetHelmet = 0f;
            targetGold = 0f;
            currentHelmet = 0f;
            currentGold = 0f;
            ApplyMaterialState();
        }

        public void SetFadeImmediate(float alpha)
        {
            EnsureOverlayQuad();
            currentFade = Mathf.Clamp01(alpha);
            ApplyMaterialState();
        }

        public void SetVignetteTarget(float strength)
        {
            EnsureOverlayQuad();
            targetVignette = Mathf.Clamp01(strength);
            if (targetVignette > 0.001f && overlayRenderer != null && !overlayRenderer.enabled)
            {
                overlayRenderer.enabled = true;
            }
        }

        public IEnumerator FadeTo(float targetAlpha, float duration)
        {
            EnsureOverlayQuad();
            float start = currentFade;
            targetAlpha = Mathf.Clamp01(targetAlpha);
            if (duration <= 0.001f)
            {
                currentFade = targetAlpha;
                ApplyMaterialState();
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (SpaceStationVR.Dawn.OrbitMenu.Current && SpaceStationVR.Dawn.OrbitMenu.Current.Paused)
                {
                    yield return null;
                    continue;
                }
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                currentFade = Mathf.Lerp(start, targetAlpha, t * t * (3f - 2f * t));
                ApplyMaterialState();
                yield return null;
            }

            currentFade = targetAlpha;
            ApplyMaterialState();
        }

        public IEnumerator DipToBlack(float halfDuration, System.Action onBlack)
        {
            yield return FadeTo(1f, halfDuration);
            onBlack?.Invoke();
            yield return null;
            yield return FadeTo(0f, halfDuration);
        }

        private void EnsureOverlayQuad()
        {
            if (overlayRenderer != null && runtimeMat != null) return;

            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            Transform existing = targetCamera.transform.Find("EVA_OverlayQuad");
            GameObject quadGo;
            if (existing != null)
            {
                quadGo = existing.gameObject;
            }
            else
            {
                quadGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quadGo.name = "EVA_OverlayQuad";
                var col = quadGo.GetComponent<Collider>();
                if (col != null) Destroy(col);
                quadGo.transform.SetParent(targetCamera.transform, false);
            }

            quadGo.transform.localPosition = new Vector3(0f, 0f, quadDistance);
            quadGo.transform.localRotation = Quaternion.identity;
            quadGo.transform.localScale = new Vector3(quadScale * 1.8f, quadScale * 1.2f, 1f);

            overlayRenderer = quadGo.GetComponent<MeshRenderer>();
            overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            overlayRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            if (overlayMaterial != null)
            {
                runtimeMat = new Material(overlayMaterial);
            }
            else
            {
                Shader sh = Shader.Find("StarInspector/EVAOverlayVignette");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
                runtimeMat = new Material(sh);
            }

            overlayRenderer.sharedMaterial = runtimeMat;
            ApplyMaterialState();
        }

        private void ApplyMaterialState()
        {
            if (runtimeMat == null || overlayRenderer == null) return;
            runtimeMat.SetFloat(FadeAlphaId, currentFade);
            runtimeMat.SetFloat(VignetteStrengthId, currentVignette);
            runtimeMat.SetFloat(VignetteRadiusId, 0.44f);
            if (runtimeMat.HasProperty(HelmetVisorId)) runtimeMat.SetFloat(HelmetVisorId, currentHelmet);
            if (runtimeMat.HasProperty(GoldTintId)) runtimeMat.SetFloat(GoldTintId, currentGold);
            overlayRenderer.enabled = (currentFade > 0.002f || currentVignette > 0.002f || currentHelmet > 0.002f || currentGold > 0.002f);
        }
    }
}
