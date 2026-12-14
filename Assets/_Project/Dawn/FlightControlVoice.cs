using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceStationVR.Dawn
{
    // Beijing flight-control voice + subtitle layer. Clips are pre-generated WAVs in Resources/FlightControl;
    // the subtitle still appears when a clip is missing, so a silent build is never a dead end.
    [DefaultExecutionOrder(985)]
    public sealed class FlightControlVoice : MonoBehaviour
    {
        sealed class Line
        {
            public string id;
            public string role;
            public string text;
            public AudioClip clip;
        }

        public static FlightControlVoice Instance { get; private set; }

        readonly Dictionary<string, string> roles = new Dictionary<string, string>();
        readonly Dictionary<string, string> texts = new Dictionary<string, string>();
        readonly Queue<Line> queue = new Queue<Line>(4);
        readonly List<string> history = new List<string>();
        AudioSource source;
        TMP_Text subtitle;
        Canvas canvas;
        ImageRef background;
        Coroutine playing;
        float hideAt;
        bool warnedMissing;
        bool cut;

        public bool Busy { get; private set; }
        public string CurrentId { get; private set; } = "";
        public string LastSubtitle { get; private set; } = "";
        public IReadOnlyList<string> History => history;
        public bool Muted { get; set; }
        public bool SubtitlesEnabled { get; private set; } = true;
        public int ClipCount { get; private set; }

        bool subtitlesEnabled() => SubtitlesEnabled && Instance != null;

        public int CountInHistory(string id)
        {
            int count = 0;
            foreach (var line in history) if (line == id) count++;
            return count;
        }

        public bool HasLine(string id)
        {
            if (CurrentId == id) return true;
            foreach (var line in history) if (line == id) return true;
            foreach (var line in queue) if (line.id == id) return true;
            return false;
        }

        struct ImageRef
        {
            public UnityEngine.UI.Image image;
        }

        void Awake()
        {
            Instance = this;
            BuildSubtitle();
            LoadManifest();
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = .9f;
            HideSubtitle();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void LoadManifest()
        {
            var asset = Resources.Load<TextAsset>("FlightControl/manifest");
            if (!asset)
            {
                Debug.LogWarning("[Dawn] 未找到 FlightControl/manifest，语音只显示字幕。");
                return;
            }
            foreach (var raw in asset.text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var parts = line.Split('|');
                if (parts.Length < 3) continue;
                roles[parts[0]] = parts[1];
                texts[parts[0]] = parts[2];
            }
            foreach (var path in Resources.LoadAll<AudioClip>("FlightControl"))
                if (path) ClipCount++;
        }

        void BuildSubtitle()
        {
            var camera = Camera.main ? Camera.main.transform : transform;
            canvas = DawnFonts.WorldCanvas(camera, camera.position + camera.forward * .62f, camera.rotation, 520f, 78f);
            canvas.name = "Dawn_Subtitle";
            canvas.transform.localPosition = SubtitleLocal;
            canvas.transform.localRotation = Quaternion.identity;
            canvas.sortingOrder = 40;
            var bg = new GameObject("Bg", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            bg.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)bg.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            bg.color = new Color(.01f, .03f, .05f, .34f);
            bg.raycastTarget = false;
            background = new ImageRef { image = bg };
            subtitle = DawnFonts.Label(canvas.transform, "Text", 500f, 64f, 25f);
            subtitle.alignment = TextAlignmentOptions.Bottom;
            subtitle.lineSpacing = 6f;
        }

        static readonly Vector3 SubtitleLocal = new Vector3(0f, .205f, .62f);
        Button[] cachedButtons;
        float nextButtonScan;

        void LateUpdate()
        {
            if (!canvas) return;
            var camera = Camera.main;
            if (!camera) return;
            if (canvas.transform.parent != camera.transform)
            {
                canvas.transform.SetParent(camera.transform, false);
                canvas.transform.localPosition = SubtitleLocal;
                canvas.transform.localRotation = Quaternion.identity;
            }
            if (!SubtitlesEnabled) { HideSubtitle(); return; }
            if (subtitle && Busy && !Muted && Time.time > hideAt) HideSubtitle();
        }

        public static bool Say(string id, bool interrupt = false)
        {
            var voice = Instance;
            if (!voice) return false;
            if (interrupt) voice.Clear();
            if (!voice.texts.TryGetValue(id, out var text))
            {
                Debug.LogWarning("[Dawn] 未定义的飞控语音：" + id);
                return false;
            }
            if (voice.queue.Count >= 8)
            {
                Debug.LogWarning("[Dawn] 飞控语音队列已满，丢弃最新一条：" + id);
                return false;
            }
            voice.queue.Enqueue(new Line
            {
                id = id,
                role = voice.roles.TryGetValue(id, out var role) ? role : "北京飞控",
                text = text,
                clip = Resources.Load<AudioClip>("FlightControl/" + id)
            });
            if (voice.playing == null) voice.playing = voice.StartCoroutine(voice.PlayLoop());
            return true;
        }

        public void SetSubtitlesVisible(bool visible)
        {
            SubtitlesEnabled = visible;
            if (!visible) HideSubtitle();
        }

        /// <summary>从待播队列里移除已经过期的提示（例如零件已装入后的“去取件”）。</summary>
        public static void DropQueued(string id)
        {
            var voice = Instance;
            if (!voice || voice.queue.Count == 0) return;
            var keep = new List<Line>();
            while (voice.queue.Count > 0)
            {
                var line = voice.queue.Dequeue();
                if (line.id != id) keep.Add(line);
            }
            foreach (var line in keep) voice.queue.Enqueue(line);
        }

        /// <summary>当前正在播的提示若已过期，立即停止，避免催促已完成的操作。</summary>
        public static void CancelCurrentIf(string id)
        {
            var voice = Instance;
            if (!voice || voice.CurrentId != id) return;
            if (voice.source) voice.source.Stop();
            voice.cut = true;
        }

        public bool HasQueued(string id)
        {
            foreach (var line in queue) if (line.id == id) return true;
            return false;
        }

        public void Clear()
        {
            queue.Clear();
            if (playing != null) StopCoroutine(playing);
            playing = null;
            if (source) source.Stop();
            Busy = false;
            CurrentId = "";
            cut = false;
            HideSubtitle();
        }

        public void ResetVoice()
        {
            Clear();
            history.Clear();
        }

        IEnumerator PlayLoop()
        {
            while (queue.Count > 0)
            {
                var line = queue.Dequeue();
                Busy = true;
                CurrentId = line.id;
                history.Add(line.id);
                var body = line.role + " · " + line.text;
                Show(body, 0f);
                float length = 2.2f;
                if (line.clip && !Muted)
                {
                    source.clip = line.clip;
                    source.Play();
                    length = line.clip.length;
                }
                else if (!line.clip && !warnedMissing)
                {
                    warnedMissing = true;
                    Debug.LogWarning("[Dawn] 语音片段缺失，仅显示字幕：" + line.id);
                }
                float until = Time.time + length + .08f;
                while (Time.time < until && !cut) yield return null;
                cut = false;
                Busy = false;
                CurrentId = "";
                HideSubtitle();
                yield return new WaitForSeconds(.18f);
            }
            playing = null;
        }

        void Show(string body, float seconds)
        {
            LastSubtitle = body;
            if (!subtitlesEnabled()) return;
            if (!subtitle) return;
            subtitle.text = body;
            subtitle.gameObject.SetActive(true);
            if (background.image) background.image.enabled = true;
            hideAt = seconds <= 0f ? float.MaxValue : Time.time + seconds;
            if (seconds > 0f) StartCoroutine(HideAfter(seconds));
        }

        IEnumerator HideAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (!Busy) HideSubtitle();
        }

        void HideSubtitle()
        {
            if (subtitle) subtitle.gameObject.SetActive(false);
            if (background.image) background.image.enabled = false;
        }
    }
}





