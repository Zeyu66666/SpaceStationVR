using UnityEngine;

namespace SpaceStationVR.MemberD
{
    /// <summary>
    /// 特效开关控制器（成员 D / Prompt D-1）。
    /// 挂在每个 VFX_* Prefab 的根节点上，统一管理该特效的粒子系统与补光点光源。
    /// 成员 C 的 StationMissionManager 暴露的 UnityEvent 直接绑 <see cref="OnSystemFixed"/> /
    /// <see cref="OnMissionReset"/> 即可，无需写代码。
    /// </summary>
    [DisallowMultipleComponent]
    public class VfxStateController : MonoBehaviour
    {
        [Header("初始状态")]
        [Tooltip("勾选 = 开局就播放（例如能源区的故障火花）；不勾选 = 开局关闭（例如气泡/补光）")]
        [SerializeField] bool playOnEnable;

        [Header("受控对象（留空会自动收集子节点）")]
        [SerializeField] ParticleSystem[] particleSystems;
        [SerializeField] Light glowLight;
        [SerializeField] AudioSource oneShotSource;

        [Tooltip("激活时的一次性音效（例如补光启动的电流声），可以不填")]
        [SerializeField] AudioClip activateClip;

        [Tooltip("激活时是否把光源强度调到该值（<=0 表示沿用 Prefab 里的值）")]
        [SerializeField] float lightIntensityOnActivate = -1f;

        bool _active;
        float _authoredLightIntensity;

        public bool IsActive => _active;

        void Awake()
        {
            if (particleSystems == null || particleSystems.Length == 0)
            {
                particleSystems = GetComponentsInChildren<ParticleSystem>(true);
            }

            if (oneShotSource == null) oneShotSource = GetComponent<AudioSource>();

            if (glowLight != null) _authoredLightIntensity = glowLight.intensity;
        }

        void Start()
        {
            if (playOnEnable) Activate();
            else Deactivate();
        }

        /// <summary>打开特效（粒子开始发射、补光点亮）。</summary>
        public void Activate()
        {
            _active = true;

            if (particleSystems != null)
            {
                foreach (var ps in particleSystems)
                {
                    if (ps == null) continue;
                    ps.gameObject.SetActive(true);
                    if (!ps.isPlaying) ps.Play(true);
                }
            }

            if (glowLight != null)
            {
                glowLight.enabled = true;
                if (lightIntensityOnActivate > 0f) glowLight.intensity = lightIntensityOnActivate;
                else if (_authoredLightIntensity > 0f) glowLight.intensity = _authoredLightIntensity;
            }

            if (oneShotSource != null && activateClip != null)
            {
                oneShotSource.PlayOneShot(activateClip);
            }
        }

        /// <summary>关闭特效（立刻清空已存在粒子，Pico 上更省 GPU）。</summary>
        public void Deactivate()
        {
            _active = false;

            if (particleSystems != null)
            {
                foreach (var ps in particleSystems)
                {
                    if (ps == null) continue;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            if (glowLight != null) glowLight.enabled = false;
        }

        /// <summary>切换开关，方便测试时按键调用。</summary>
        public void Toggle()
        {
            if (_active) Deactivate();
            else Activate();
        }

        /// <summary>入口给成员 C 的 OnXxxFixedEvent 绑定：某系统修好 → 特效启动。
        /// 适用于「修好才亮」的生保气泡与植物补光。
        /// ⚠ 能源火花是「修好 = 熄灭」，请绑 <see cref="Deactivate"/>，不要绑这个方法。</summary>
        public void OnSystemFixed() => Activate();

        /// <summary>入口给成员 C 的 OnMissionResetEvent 绑定：整局重置 → 特效复位。</summary>
        public void OnMissionReset()
        {
            if (playOnEnable) Activate();
            else Deactivate();
        }
    }
}
