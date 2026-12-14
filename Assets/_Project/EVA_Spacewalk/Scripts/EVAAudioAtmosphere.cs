using System.Collections.Generic;
using SpaceStationVR.Interaction;
using SpaceStationVR.MemberD;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// EVA 五感声学与触觉控制器：
    /// 1. 泄压时将舱内环境/警报音平滑衰减至 0 dB 真空绝对静音；
    /// 2. 戴盔后启用头盔内部微弱呼吸与循环风机声；
    /// 3. 真空中手触金属扶手/外壳时，播放低频骨传导闷响 + Pico 手柄震动；
    /// 4. 复压返舱后恢复舱内常压声场。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAAudioAtmosphere : MonoBehaviour
    {
        [Header("EVA 音效（为空时自动程序化兜底合成，确保零静音报错）")]
        [SerializeField] private AudioClip suitLatchClip;
        [SerializeField] private AudioClip helmetLockClip;
        [SerializeField] private AudioClip visorClickClip;
        [SerializeField] private AudioClip depressurizeClip;
        [SerializeField] private AudioClip repressurizeClip;
        [SerializeField] private AudioClip helmetBreathLoopClip;
        [SerializeField] private AudioClip boneConductionTapClip;
        [SerializeField] private AudioClip jetpackPuffClip;

        [Header("音量参数")]
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.72f;
        [Range(0f, 1f)] [SerializeField] private float helmetBreathVolume = 0.24f;
        [Range(0f, 1f)] [SerializeField] private float boneConductionVolume = 0.65f;

        private AudioSource oneShotSource;
        private AudioSource breathLoopSource;
        private AudioSource boneSource;
        private Coroutine breathFade;

        private readonly Dictionary<AudioSource, float> cachedExternalVolumes = new Dictionary<AudioSource, float>();
        private float currentPressureFactor = 1f;
        private bool isHelmetAudioActive;
        private float lastJetpackSoundTime = -10f;

        public float CurrentPressureFactor => currentPressureFactor;
        public bool IsVacuumSilent => currentPressureFactor <= 0.01f;
        public bool IsHelmetAudioActive => isHelmetAudioActive;

        public void BindClips(
            AudioClip suitLatch,
            AudioClip helmetLock,
            AudioClip visorClick,
            AudioClip depressurize,
            AudioClip repressurize,
            AudioClip helmetBreathLoop,
            AudioClip boneConductionTap,
            AudioClip jetpackPuff)
        {
            suitLatchClip = suitLatch;
            helmetLockClip = helmetLock;
            visorClickClip = visorClick;
            depressurizeClip = depressurize;
            repressurizeClip = repressurize;
            helmetBreathLoopClip = helmetBreathLoop;
            boneConductionTapClip = boneConductionTap;
            jetpackPuffClip = jetpackPuff;
        }

        private void Awake()
        {
            EnsureAudioSources();
            EnsureFallbackClips();
        }

        private void EnsureAudioSources()
        {
            if (oneShotSource == null)
            {
                oneShotSource = CreateChildSource("Audio_EVA_OneShot", loop: false, spatial: 0f);
            }
            if (breathLoopSource == null)
            {
                breathLoopSource = CreateChildSource("Audio_EVA_HelmetBreath", loop: true, spatial: 0f);
            }
            if (boneSource == null)
            {
                boneSource = CreateChildSource("Audio_EVA_BoneConduction", loop: false, spatial: 0f);
            }
        }

        private AudioSource CreateChildSource(string childName, bool loop, float spatial)
        {
            var tf = transform.Find(childName);
            GameObject go = tf != null ? tf.gameObject : new GameObject(childName);
            if (tf == null) go.transform.SetParent(transform, false);

            var src = go.GetComponent<AudioSource>();
            if (src == null) src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = spatial;
            return src;
        }

        /// <summary>
        /// 按气压比例（1 = 101.3 kPa 常压，0 = 0.0 kPa 绝对真空）衰减所有外部舱内音源音量。
        /// </summary>
        public void SetCabinPressureFactor(float normalized01)
        {
            currentPressureFactor = Mathf.Clamp01(normalized01);
            CacheExternalSourcesIfNeeded();

            var toRemove = new List<AudioSource>();
            foreach (var kv in cachedExternalVolumes)
            {
                if (kv.Key == null)
                {
                    toRemove.Add(kv.Key);
                    continue;
                }
                kv.Key.volume = kv.Value * currentPressureFactor;
            }
            for (int i = 0; i < toRemove.Count; i++) cachedExternalVolumes.Remove(toRemove[i]);
        }

        /// <summary>戴盔后激活头盔内部呼吸循环声（在真空中依然清晰可听，营造反差感）。</summary>
        public void SetHelmetInternalAudio(bool active)
        {
            EnsureAudioSources();
            EnsureFallbackClips();
            isHelmetAudioActive = active;

            if (active)
            {
                if (helmetBreathLoopClip != null)
                {
                    breathLoopSource.clip = helmetBreathLoopClip;
                    if (!breathLoopSource.isPlaying)
                    {
                        breathLoopSource.volume = 0f;
                        breathLoopSource.Play();
                    }
                    FadeBreath(helmetBreathVolume, .55f, false);
                }
            }
            else
            {
                FadeBreath(0f, .35f, true);
            }
        }

        void FadeBreath(float target, float seconds, bool stopWhenDone)
        {
            if (!isActiveAndEnabled)
            {
                breathLoopSource.volume = target;
                if (stopWhenDone) breathLoopSource.Stop();
                return;
            }
            if (breathFade != null) StopCoroutine(breathFade);
            breathFade = StartCoroutine(FadeBreathRoutine(target, seconds, stopWhenDone));
        }

        System.Collections.IEnumerator FadeBreathRoutine(float target, float seconds, bool stopWhenDone)
        {
            float start = breathLoopSource.volume;
            float t = 0f;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                breathLoopSource.volume = Mathf.Lerp(start, target, Mathf.Clamp01(t / seconds));
                yield return null;
            }
            breathLoopSource.volume = target;
            if (stopWhenDone) breathLoopSource.Stop();
            breathFade = null;
        }

        public void PlaySuitLatch() => Play2D(suitLatchClip, sfxVolume);
        public void PlayHelmetLock() => Play2D(helmetLockClip, sfxVolume);
        public void PlayVisorClick() => Play2D(visorClickClip, sfxVolume * 0.75f);
        public void PlayDepressurize() => Play2D(depressurizeClip, sfxVolume * 0.85f);
        public void PlayRepressurize() => Play2D(repressurizeClip, sfxVolume * 0.85f);

        /// <summary>真空中抓握/触碰金属扶手：低频骨传导闷响 + 手柄短促触觉震动。</summary>
        public void PlayBoneConductionTap(IXRInteractor hand = null, float hapticAmp = 0.42f, float hapticDur = 0.12f)
        {
            EnsureAudioSources();
            EnsureFallbackClips();
            if (boneConductionTapClip != null)
            {
                boneSource.pitch = Random.Range(0.92f, 1.08f);
                boneSource.PlayOneShot(boneConductionTapClip, boneConductionVolume);
            }
            HapticUtil.Pulse(hand, hapticAmp, hapticDur);
        }

        /// <summary>MMU 冷气喷射脉冲音与轻触觉（限频防止每帧叠音）。</summary>
        public void PlayJetpackPulse()
        {
            if (Time.unscaledTime - lastJetpackSoundTime < 0.28f) return;
            lastJetpackSoundTime = Time.unscaledTime;
            Play2D(jetpackPuffClip, sfxVolume * 0.45f);
            HapticUtil.PulseAll(0.18f, 0.08f);
        }

        public void RestoreAllCabinAudio()
        {
            SetCabinPressureFactor(1f);
            cachedExternalVolumes.Clear();
        }

        private void Play2D(AudioClip clip, float volume)
        {
            EnsureAudioSources();
            EnsureFallbackClips();
            if (clip != null && oneShotSource != null)
            {
                oneShotSource.PlayOneShot(clip, volume);
            }
        }

        private void CacheExternalSourcesIfNeeded()
        {
            var allSources = FindObjectsOfType<AudioSource>(true);
            for (int i = 0; i < allSources.Length; i++)
            {
                var src = allSources[i];
                if (src == null) continue;
                if (src == oneShotSource || src == breathLoopSource || src == boneSource) continue;
                if (src.transform.IsChildOf(transform)) continue;
                if (!cachedExternalVolumes.ContainsKey(src))
                {
                    cachedExternalVolumes[src] = src.volume;
                }
            }

            // 兼容主场景成员 D 的 StationAudioManager
            var audioMgr = FindObjectOfType<StationAudioManager>();
            if (audioMgr != null)
            {
                foreach (var src in audioMgr.GetComponentsInChildren<AudioSource>(true))
                {
                    if (src != null && !cachedExternalVolumes.ContainsKey(src))
                    {
                        cachedExternalVolumes[src] = src.volume;
                    }
                }
            }
        }

        private void EnsureFallbackClips()
        {
            if (suitLatchClip == null) suitLatchClip = BuildClickClip("EVA_Synth_SuitLatch", 0.16f, 420f, 180f);
            if (helmetLockClip == null) helmetLockClip = BuildClickClip("EVA_Synth_HelmetLock", 0.22f, 680f, 240f);
            if (visorClickClip == null) visorClickClip = BuildClickClip("EVA_Synth_VisorClick", 0.10f, 920f, 520f);
            if (depressurizeClip == null) depressurizeClip = BuildAirflowClip("EVA_Synth_Depressurize", 3.2f, fadeOut: true);
            if (repressurizeClip == null) repressurizeClip = BuildAirflowClip("EVA_Synth_Repressurize", 2.8f, fadeOut: false);
            if (helmetBreathLoopClip == null) helmetBreathLoopClip = BuildBreathLoopClip("EVA_Synth_BreathLoop", 4.0f);
            if (boneConductionTapClip == null) boneConductionTapClip = BuildBoneThumpClip("EVA_Synth_BoneThump", 0.18f);
            if (jetpackPuffClip == null) jetpackPuffClip = BuildAirflowClip("EVA_Synth_JetpackPuff", 0.24f, fadeOut: true);
        }

        private static AudioClip BuildClickClip(string name, float duration, float fStart, float fEnd)
        {
            const int sr = 22050;
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += 2f * Mathf.PI * freq / sr;
                float env = Mathf.Exp(-t * 10f);
                data[i] = Mathf.Sin(phase) * env * 0.55f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBoneThumpClip(string name, float duration)
        {
            const int sr = 22050;
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float freq = Mathf.Lerp(115f, 48f, t);
                phase += 2f * Mathf.PI * freq / sr;
                float env = Mathf.Sin(Mathf.Min(1f, t * 14f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 11f);
                data[i] = Mathf.Sin(phase) * env * 0.85f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildAirflowClip(string name, float duration, bool fadeOut)
        {
            const int sr = 22050;
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            float lp = 0f;
            uint seed = 1337u;
            for (int i = 0; i < n; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = lp * 0.86f + white * 0.14f;
                float t = (float)i / n;
                float env = fadeOut ? Mathf.Pow(1f - t, 1.5f) : Mathf.Sin(t * Mathf.PI * 0.5f) * (1f - t * 0.25f);
                data[i] = lp * env * 0.65f;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBreathLoopClip(string name, float duration)
        {
            const int sr = 22050;
            int n = Mathf.Max(1, Mathf.RoundToInt(sr * duration));
            var data = new float[n];
            float lp = 0f;
            uint seed = 4242u;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 8) / 16777216f) * 2f - 1f;
                lp = lp * 0.94f + white * 0.06f;
                // 呼吸包络 + 极轻微循环风机 60Hz 底噪
                float breathWave = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                float fan = Mathf.Sin(2f * Mathf.PI * 62f * i / sr) * 0.04f;
                data[i] = lp * (0.12f + 0.32f * breathWave * breathWave) + fan;
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
