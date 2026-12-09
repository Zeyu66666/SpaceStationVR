using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceStationVR.MemberD
{
    /// <summary>
    /// 3D 空间音效管理器（成员 D / Prompt D-2）。
    /// 设计原则：所有公开方法都做了空引用保护 —— 还没导入 MP3/WAV 时不会抛异常，
    /// 只在 Console 里提示一次“该音效槽位为空”。导入音频后把 Clip 拖进 Inspector 即可生效。
    /// 成员 C 的 StationMissionManager 的事件可以直接绑 HandleXxx 系列方法。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationAudioManager : MonoBehaviour
    {
        public static StationAudioManager Instance { get; private set; }

        [Header("音频片段（留空 = 静音，不会报错）")]
        [Tooltip("警报循环音：开局红光警报播放")]
        public AudioClip alertLoop;

        [Tooltip("配件吸附咔哒声")]
        public AudioClip socketSnap;

        [Tooltip("按钮按下声")]
        public AudioClip buttonClick;

        [Tooltip("系统重启启动音")]
        public AudioClip systemOnline;

        [Tooltip("舷窗机械开启声")]
        public AudioClip shutterOpen;

        [Tooltip("太空舒缓背景音乐")]
        public AudioClip spaceBGM;

        [Header("音源（留空会在运行时自动创建）")]
        public AudioSource bgmSource;
        public AudioSource alertSource;
        public AudioSource uiSource;

        [Header("3D 空间化参数（按 Pico Neo 3 舱内尺度）")]
        [Range(0f, 1f)] public float spatialBlend = 1f;
        public float minDistance = 1.5f;
        public float maxDistance = 25f;
        public AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic;

        [Header("音量")]
        [Range(0f, 1f)] public float bgmVolume = 0.35f;
        [Range(0f, 1f)] public float alertVolume = 0.5f;
        [Range(0f, 1f)] public float sfxVolume = 0.8f;

        readonly HashSet<string> _warnedSlots = new HashSet<string>();

        /// <summary>
        /// 一次性 3D 定位音效用到的临时音源。整局重置时必须一并停掉并销毁，
        /// 否则上一局的吸附声/开窗声会在新一轮里继续播放。
        /// </summary>
        readonly List<AudioSource> _tempSources = new List<AudioSource>();

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[StationAudioManager] 场景里存在多个音效管理器，保留第一个，本个自动销毁。", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureSources();
            ApplySourceSettings();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>按需补齐音源，方便只放一个空物体就接入。</summary>
        public void EnsureSources()
        {
            if (bgmSource == null) bgmSource = CreateChildSource("AudioSource_BGM");
            if (alertSource == null) alertSource = CreateChildSource("AudioSource_Alert");
            if (uiSource == null) uiSource = CreateChildSource("AudioSource_UI");
        }

        AudioSource CreateChildSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            return src;
        }

        void ApplySourceSettings()
        {
            if (bgmSource != null)
            {
                bgmSource.loop = true;
                bgmSource.spatialBlend = 0f;
                bgmSource.volume = bgmVolume;
            }

            if (alertSource != null)
            {
                alertSource.loop = true;
                alertSource.spatialBlend = 0f;
                alertSource.volume = alertVolume;
            }

            if (uiSource != null)
            {
                uiSource.loop = false;
                uiSource.spatialBlend = 0f;
                uiSource.volume = sfxVolume;
            }
        }

        // ---------------------------------------------------------------- 基础播放

        public void PlayAlertLoop()
        {
            if (alertSource == null) EnsureSources();
            if (!CheckClip(alertLoop, nameof(alertLoop)) || alertSource == null) return;

            if (alertSource.clip != alertLoop) alertSource.clip = alertLoop;
            alertSource.volume = alertVolume;
            alertSource.loop = true;
            if (!alertSource.isPlaying) alertSource.Play();
        }

        public void StopAlertLoop()
        {
            if (alertSource != null && alertSource.isPlaying) alertSource.Stop();
        }

        public void PlaySpaceBGM()
        {
            if (bgmSource == null) EnsureSources();
            if (!CheckClip(spaceBGM, nameof(spaceBGM)) || bgmSource == null) return;

            if (bgmSource.clip != spaceBGM) bgmSource.clip = spaceBGM;
            bgmSource.volume = bgmVolume;
            bgmSource.loop = true;
            if (!bgmSource.isPlaying) bgmSource.Play();
        }

        public void StopSpaceBGM()
        {
            if (bgmSource != null && bgmSource.isPlaying) bgmSource.Stop();
        }

        /// <summary>按钮按下声（2D，玩家耳边）。</summary>
        public void PlayButtonClick() => PlayUi(buttonClick, nameof(buttonClick));

        /// <summary>系统重启启动音（2D）。</summary>
        public void PlaySystemOnline() => PlayUi(systemOnline, nameof(systemOnline));

        /// <summary>舷窗机械开启声（2D）。</summary>
        public void PlayShutterOpen() => PlayUi(shutterOpen, nameof(shutterOpen));

        /// <summary>配件吸附咔哒声，不带位置时按 2D 播放（兼容 UnityEvent 无参绑定）。</summary>
        public void PlaySocketSnap() => PlayUi(socketSnap, nameof(socketSnap));

        /// <summary>配件吸附咔哒声，按世界坐标做 3D 定位（推荐在插槽位置调用）。</summary>
        public void PlaySocketSnapAt(Vector3 worldPosition) => PlayAt(socketSnap, worldPosition, nameof(socketSnap));

        /// <summary>在指定锚点播一次 3D 音效，供成员 B 的插槽事件调用。</summary>
        public void PlaySocketSnapAtTransform(Transform anchor)
        {
            if (anchor == null) { PlaySocketSnap(); return; }
            PlaySocketSnapAt(anchor.position);
        }

        /// <summary>在指定位置播一次 3D 音效（通用接口）。</summary>
        public void PlayAtPosition(AudioClip clip, Vector3 worldPosition) => PlayAt(clip, worldPosition, clip != null ? clip.name : "clip");

        /// <summary>全部静音并复位到“警报模式”（整局重置用）。</summary>
        public void StopAll()
        {
            StopAlertLoop();
            StopSpaceBGM();
            if (uiSource != null) uiSource.Stop();
            StopAndClearTempSources();
        }

        /// <summary>
        /// 停掉并销毁所有一次性定位音源。整局重置时调用，
        /// 防止上一局播到一半的吸附声 / 开窗声跨局残留。
        /// </summary>
        public void StopAndClearTempSources()
        {
            for (int i = _tempSources.Count - 1; i >= 0; i--)
            {
                var src = _tempSources[i];
                if (src != null)
                {
                    src.Stop();
                    Destroy(src.gameObject);
                }
            }

            _tempSources.Clear();
        }

        // ------------------------------------------------- 给成员 C 的 UnityEvent 入口

        /// <summary>开局 / 重置后：警报循环开启。</summary>
        public void HandleAlertOn() => PlayAlertLoop();

        /// <summary>能源系统修好：警报停、播放启动音。</summary>
        public void HandlePowerFixed()
        {
            StopAlertLoop();
            PlaySystemOnline();
        }

        /// <summary>环控生保修好：播放启动音。</summary>
        public void HandleLifeFixed() => PlaySystemOnline();

        /// <summary>微重力实验舱修好：播放启动音。</summary>
        public void HandleBioFixed() => PlaySystemOnline();

        /// <summary>三个系统全部修好：舷窗开启声 + 背景音乐。</summary>
        public void HandleAllFixed()
        {
            StopAlertLoop();
            PlayShutterOpen();
            PlaySpaceBGM();
        }

        /// <summary>整局重置：全部停掉，回到警报模式。</summary>
        public void HandleMissionReset()
        {
            StopAll();
            PlayAlertLoop();
        }

        // ---------------------------------------------------------------- 内部实现

        void PlayUi(AudioClip clip, string slot)
        {
            if (uiSource == null) EnsureSources();
            if (!CheckClip(clip, slot) || uiSource == null) return;
            uiSource.PlayOneShot(clip, sfxVolume);
        }

        void PlayAt(AudioClip clip, Vector3 worldPosition, string slot)
        {
            if (!CheckClip(clip, slot)) return;

            var go = new GameObject("AudioOneShot_" + slot);
            go.transform.position = worldPosition;

            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = rolloffMode;
            src.dopplerLevel = 0f;
            src.volume = sfxVolume;
            src.Play();

            // 登记为临时音源：播完自动释放；整局重置时由 StopAndClearTempSources 统一清掉
            _tempSources.Add(src);
            StartCoroutine(ReleaseTempSource(src, clip.length + 0.2f));
        }

        IEnumerator ReleaseTempSource(AudioSource src, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (src == null) yield break;

            _tempSources.Remove(src);
            Destroy(src.gameObject);
        }

        bool CheckClip(AudioClip clip, string slot)
        {
            if (clip != null) return true;

            if (_warnedSlots.Add(slot))
            {
                Debug.LogWarning($"[StationAudioManager] 音效槽位「{slot}」还没有指定 AudioClip，本次调用已跳过（不影响运行）。请把 wav/mp3 拖到 Inspector 对应槽位。", this);
            }

            return false;
        }
    }
}
