using System;
using System.Collections;
using UnityEngine;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 舱外物理安全系绳（防飞失）：
    /// - 用 16 段悬链线 LineRenderer 连接气闸锚点 EVA_Tether_Origin 与腰间 Tether_PlayerAttach；
    /// - 距离 > 10m 变红告警；> 14m 触发弹性拉回限位；
    /// - 提供 ReelBackToAirlock() 一键平缓收绳返回天顶气闸口。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVASafetyTether : MonoBehaviour
    {
        [Header("绑定引用")]
        [SerializeField] private Transform tetherOrigin;
        [SerializeField] private Transform playerAttach;
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform airlockReturnPoint;
        [SerializeField] private LineRenderer lineRenderer;

        [Header("安全距离阈值（米）")]
        [SerializeField] private float warningDistance = 10.0f;
        [SerializeField] private float maxTetherLength = 14.0f;
        [SerializeField] private float reelSpeed = 1.8f;
        [SerializeField] private int segmentCount = 16;

        [Header("颜色")]
        [SerializeField] private Color normalColor = new Color(0.96f, 0.76f, 0.22f, 1f);
        [SerializeField] private Color warningColor = new Color(1.0f, 0.22f, 0.18f, 1f);

        private bool isTetherActive;
        private bool isWarning;
        private bool isClamped;
        private bool isReeling;
        private float currentDistance;
        private Coroutine reelRoutine;

        public bool IsTetherActive => isTetherActive;
        public bool IsWarning => isWarning;
        public bool IsClamped => isClamped;
        public bool IsReeling => isReeling;
        public float CurrentDistance => currentDistance;
        public float WarningDistance => warningDistance;
        public float MaxTetherLength => maxTetherLength;

        public event Action<bool> WarningStateChanged;
        public event Action ReelCompleted;

        public void Bind(Transform origin, Transform attach, Transform rig, Transform returnPoint, LineRenderer lr)
        {
            tetherOrigin = origin;
            playerAttach = attach;
            playerRig = rig;
            airlockReturnPoint = returnPoint;
            lineRenderer = lr;
        }

        private void Awake()
        {
            EnsureLineRenderer();
            SetTetherActive(false);
        }

        public void SetTetherActive(bool active)
        {
            isTetherActive = active;
            isWarning = false;
            isClamped = false;
            if (!active && reelRoutine != null)
            {
                StopCoroutine(reelRoutine);
                reelRoutine = null;
                isReeling = false;
            }

            EnsureLineRenderer();
            if (lineRenderer != null)
            {
                lineRenderer.enabled = active;
            }
        }

        private void LateUpdate()
        {
            if (!isTetherActive || tetherOrigin == null || playerRig == null) return;

            Vector3 start = tetherOrigin.position;
            Vector3 attachPos = playerAttach != null ? playerAttach.position : (playerRig.position + Vector3.up * 1.0f);
            Vector3 delta = attachPos - start;
            currentDistance = delta.magnitude;

            bool nextWarning = currentDistance > warningDistance;
            if (nextWarning != isWarning)
            {
                isWarning = nextWarning;
                WarningStateChanged?.Invoke(isWarning);
            }

            // 超过最大绳长 14m 触发柔性弹性拉停，防止飞失深空
            if (!isReeling && currentDistance > maxTetherLength && delta.sqrMagnitude > 1e-4f)
            {
                isClamped = true;
                Vector3 clampedAttach = start + delta.normalized * maxTetherLength;
                Vector3 correction = clampedAttach - attachPos;
                playerRig.position += correction;
                attachPos = clampedAttach;
                currentDistance = maxTetherLength;
            }
            else
            {
                isClamped = false;
            }

            UpdateCatenaryVisual(start, attachPos);
        }

        public void ReelBackToAirlock(Action onArrived = null)
        {
            if (!isTetherActive || playerRig == null) return;
            if (reelRoutine != null) StopCoroutine(reelRoutine);
            reelRoutine = StartCoroutine(ReelRoutine(onArrived));
        }

        public void CancelReel()
        {
            if (reelRoutine != null)
            {
                StopCoroutine(reelRoutine);
                reelRoutine = null;
            }
            isReeling = false;
        }

        private IEnumerator ReelRoutine(Action onArrived)
        {
            isReeling = true;
            Vector3 target = airlockReturnPoint != null
                ? airlockReturnPoint.position
                : (tetherOrigin != null ? tetherOrigin.position + Vector3.up * 0.4f : playerRig.position);

            while (Vector3.Distance(playerRig.position, target) > 0.08f)
            {
                playerRig.position = Vector3.MoveTowards(playerRig.position, target, reelSpeed * Time.deltaTime);
                yield return null;
            }

            playerRig.position = target;
            isReeling = false;
            reelRoutine = null;
            ReelCompleted?.Invoke();
            onArrived?.Invoke();
        }

        private void EnsureLineRenderer()
        {
            if (lineRenderer == null) lineRenderer = GetComponent<LineRenderer>();
            if (lineRenderer == null) lineRenderer = gameObject.AddComponent<LineRenderer>();

            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = Mathf.Max(4, segmentCount);
            lineRenderer.startWidth = 0.026f;
            lineRenderer.endWidth = 0.022f;
            lineRenderer.numCapVertices = 4;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            if (lineRenderer.sharedMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                var mat = new Material(sh);
                mat.color = normalColor;
                lineRenderer.sharedMaterial = mat;
            }
        }

        private void UpdateCatenaryVisual(Vector3 start, Vector3 end)
        {
            if (lineRenderer == null) return;
            int count = Mathf.Max(4, segmentCount);
            if (lineRenderer.positionCount != count) lineRenderer.positionCount = count;

            float slack = Mathf.Clamp01(1f - currentDistance / maxTetherLength);
            float sag = 0.45f * slack;
            Vector3 sagAxis = (Vector3.down * 0.7f + Vector3.right * 0.3f).normalized;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                float parabola = 4f * t * (1f - t);
                p += sagAxis * (sag * parabola);
                lineRenderer.SetPosition(i, p);
            }

            Color col = isWarning ? warningColor : normalColor;
            lineRenderer.startColor = col;
            lineRenderer.endColor = col;
            if (lineRenderer.sharedMaterial != null && lineRenderer.sharedMaterial.HasProperty("_BaseColor"))
            {
                lineRenderer.sharedMaterial.SetColor("_BaseColor", col);
            }
        }
    }
}
