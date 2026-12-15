using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SpaceStationVR.Stage5.EditorTools
{
    [InitializeOnLoad]
    public static class Stage5QuickShots
    {
        const string ArmedKey = "[S5Q] Armed";
        const string ModeKey = "[S5Q] Mode";
        const float TimeoutSeconds = 180f;

        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static int waitFrames;
        static float waitUntil;
        static double started;
        static StringBuilder log;
        static string mode;

        public static void RunBefore() => Arm("before");
        public static void RunAfter() => Arm("after");
        public static void RunUiFix() => Arm("uifix");

        static void Arm(string m)
        {
            if (!Application.isBatchMode) return;
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string flag = Path.Combine(root, "Library", "stage5_suppress.flag");
            if (m == "before") File.WriteAllText(flag, "before");
            else if (File.Exists(flag)) File.Delete(flag);
            SessionState.SetString(ModeKey, m);
            SessionState.SetBool(ArmedKey, true);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            EditorApplication.playModeStateChanged -= OnState;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.isPlaying = true;
        }

        static Stage5QuickShots()
        {
            if (!SessionState.GetBool(ArmedKey, false)) return;
            EditorApplication.playModeStateChanged -= OnState;
            EditorApplication.playModeStateChanged += OnState;
        }

        static void OnState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            if (!SessionState.GetBool(ArmedKey, false)) return;
            mode = SessionState.GetString(ModeKey, "after");
            log = new StringBuilder();
            started = EditorApplication.timeSinceStartup;
            active = mode == "uifix" ? UiFixRun() : Run();
            stack.Clear();
            EditorApplication.update -= Pump;
            EditorApplication.update += Pump;
        }

        static void Pump()
        {
            if (EditorApplication.timeSinceStartup - started > TimeoutSeconds)
            {
                Finish(false, "timeout");
                return;
            }
            if (waitFrames > 0) { waitFrames--; return; }
            if (waitUntil > 0f && Time.time < waitUntil) return;
            waitUntil = 0f;
            if (active == null) return;
            IEnumerator cur = stack.Count > 0 ? stack.Peek() : active;
            if (cur == null) return;
            bool next;
            try { next = cur.MoveNext(); }
            catch (Exception ex) { Finish(false, ex.ToString()); return; }
            if (!next)
            {
                if (stack.Count > 0) { stack.Pop(); return; }
                Finish(true, "done");
                return;
            }
            object c = cur.Current;
            if (c is IEnumerator nested) stack.Push(nested);
            else if (c is int f) waitFrames = Mathf.Max(0, f - 1);
            else if (c is float s) waitUntil = Time.time + s;
        }

        static IEnumerator UiFixRun()
        {
            int fails = 0;
            var report = new StringBuilder();
            void Check(bool ok, string label)
            {
                if (!ok) fails++;
                report.AppendLine((ok ? "PASS  " : "FAIL  ") + label);
                log.AppendLine((ok ? "PASS  " : "FAIL  ") + label);
            }

            yield return .8f;
            var cam = Camera.main;
            var rigGo = GameObject.Find("VR_Player_Rig");
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>(true);
            var mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>(true);
            if (!cam || !rigGo || !holo || !mission)
            {
                Finish(false, "missing refs");
                yield break;
            }
            var gate = holo.welcomePanel.GetComponent<CanvasGroup>();
            Check(gate && gate.alpha == 0 && !gate.blocksRaycasts && !gate.interactable, "开场欢迎板不可见且不拦截射线");
            string captureDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Docs/verify/opening"));
            Directory.CreateDirectory(captureDir);
            var dawn = UnityEngine.Object.FindObjectOfType<DawnSequence>();
            bool sampledHands = false;
            bool sampledVoice = false, overlap = false;
            float deadline = Time.time + 15f;
            while (gate && Time.time < deadline)
            {
                bool waking = FlightControlVoice.Instance && FlightControlVoice.Instance.CurrentId == "wake_00";
                if (waking && !sampledVoice)
                {
                    sampledVoice = true;
                    CaptureFrame(captureDir, cam, "wake", 1280, 720);
                }
                if (dawn && dawn.BerthView && dawn.Release >= .95f && !sampledHands)
                {
                    sampledHands = true;
                    CaptureFrame(captureDir, cam, "gloves", 1280, 720);
                }
                if (gate.alpha > 0f || gate.blocksRaycasts)
                {
                    overlap = waking;
                    break;
                }
                yield return null;
            }
            Check(sampledVoice && !overlap, "晨班播报与欢迎板分开显示");
            yield return WaitWelcome(holo, true);
            Check(gate && gate.alpha == 1 && gate.interactable && gate.blocksRaycasts, "定位后显示并开放交互");
            yield return .1f;
            CaptureFrame(captureDir, cam, "welcome_720", 1280, 720);
            CaptureFrame(captureDir, cam, "welcome_1080", 1920, 1080);
            var board = holo.transform;
            float dist = Vector3.Distance(cam.transform.position, board.position);
            Check(dist > 1.3f && dist < 1.5f, "开局欢迎板距离在 1.3–1.5 m（实测 " + dist.ToString("F2") + "）");
            Check(Vector3.Dot(cam.transform.forward, (board.position - cam.transform.position).normalized) > .8f,
                "开局欢迎板位于稳定前向视野");
            Vector3 p0 = board.position;
            var rig = rigGo.transform;
            rig.Rotate(0f, 15f, 0f, Space.World);
            yield return .3f;
            Check(Vector3.Distance(p0, board.position) < .01f, "转头后欢迎板世界位置固定，不再跟头");

            var shortBtn = holo.welcomePanel.transform.Find("Btn_ShortPatrol")?.GetComponent<Button>();
            Check(shortBtn != null, "找到舱内演示按钮");
            if (shortBtn)
            {
                bool hit = RayButton(shortBtn, out Vector2 screen, out GameObject hitGo);
                Check(hit, "转头后真实 UI 射线命中舱内演示（screen=" + screen.x.ToString("F0") + "," + screen.y.ToString("F0") + "）");
                Check(screen.x > 0 && screen.y > 0 && screen.x < Screen.width && screen.y < Screen.height, "侧向按钮屏幕点仍在视口内");
                if (hit) Click(hitGo, screen);
                yield return .35f;
                Check(mission.IsMissionRunning && !mission.FullPatrol && holo.hudPanel.activeSelf && !holo.welcomePanel.activeSelf,
                    "舱内演示按钮启动短版流程");
            }

            // A true scene reset, not a second fake welcome activation.
            SceneManager.LoadScene("MainStation");
            yield return .7f;
            yield return WaitWelcome(null, true);
            cam = Camera.main;
            holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>(true);
            mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>(true);
            if (!cam || !holo || !mission)
            {
                Finish(false, "missing refs after reset");
                yield break;
            }
            float resetDist = Vector3.Distance(cam.transform.position, holo.transform.position);
            Check(resetDist > 1.3f && resetDist < 1.5f, "重置后欢迎板重新定位在 1.3–1.5 m（实测 " + resetDist.ToString("F2") + "）");
            var fullBtn = holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>();
            Check(fullBtn != null, "找到完整巡检按钮");
            if (fullBtn)
            {
                bool hit = RayButton(fullBtn, out Vector2 screen, out GameObject hitGo);
                Check(hit, "真实 UI 射线命中完整巡检");
                if (hit) Click(hitGo, screen);
                yield return .4f;
                Check(mission.IsMissionRunning && mission.FullPatrol && holo.hudPanel.activeSelf && !holo.welcomePanel.activeSelf,
                    "完整巡检按钮启动长版流程");
            }

            if (holo.resultPanel)
            {
                holo.resultPanel.SetActive(true);
                yield return .35f;
                var assay = holo.resultPanel.transform.Find("Btn_Assay")?.GetComponent<Button>();
                Check(assay != null, "找到交班再次巡检按钮");
                if (assay)
                {
                    bool hit = RayButton(assay, out Vector2 screen, out GameObject hitGo);
                    Check(hit, "真实 UI 射线命中再次巡检");
                    if (hit) Click(hitGo, screen);
                    yield return .4f;
                    Check(!holo.resultPanel.activeSelf && mission.IsMissionRunning && holo.hudPanel.activeSelf,
                        "再次巡检可点击并重新开始");
                }
            }

            string dir = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                "Docs", "stage5", "evidence", "ui_fix");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ui_fix_report.txt"), report.ToString());
            Finish(fails == 0, report.ToString());
        }

        static IEnumerator WaitWelcome(HoloUIManager known, bool waitForPlacement)
        {
            float deadline = Time.time + 16f;
            while (Time.time < deadline)
            {
                var h = known != null ? known : UnityEngine.Object.FindObjectOfType<HoloUIManager>(true);
                var cam = Camera.main;
                if (h && h.welcomePanel && h.welcomePanel.activeSelf && cam)
                {
                    float d = Vector3.Distance(cam.transform.position, h.transform.position);
                    var gate = h.welcomePanel.GetComponent<CanvasGroup>();
                    if (!waitForPlacement || (d > 1.25f && d < 1.55f && gate && gate.interactable)) yield break;
                }
                yield return new WaitForSeconds(.1f);
            }
        }

        static bool RayButton(Button button, out Vector2 screen, out GameObject hitGo)
        {
            screen = default;
            hitGo = null;
            var es = EventSystem.current;
            var cam = Camera.main;
            if (!button || !es || !cam) return false;
            var rt = button.GetComponent<RectTransform>();
            Vector3 world = rt != null ? rt.TransformPoint(rt.rect.center) : button.transform.position;
            screen = RectTransformUtility.WorldToScreenPoint(cam, world);
            var ped = new PointerEventData(es) { position = screen, button = PointerEventData.InputButton.Left, clickCount = 1 };
            var results = new List<RaycastResult>();
            es.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                var go = results[i].gameObject;
                if (!go) continue;
                var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
                if (handler == button.gameObject)
                {
                    hitGo = go;
                    return true;
                }
            }
            return false;
        }

        static void Click(GameObject hitGo, Vector2 screen)
        {
            var es = EventSystem.current;
            if (!hitGo || !es) return;
            var ped = new PointerEventData(es) { position = screen, button = PointerEventData.InputButton.Left, clickCount = 1, eligibleForClick = true };
            var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hitGo);
            if (handler) ExecuteEvents.Execute(handler, ped, ExecuteEvents.pointerClickHandler);
        }

        static IEnumerator Run()
        {
            yield return .8f;
            var cam = Camera.main;
            var rigGo = GameObject.Find("VR_Player_Rig");
            var mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>(true);
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>(true);
            var suit = UnityEngine.Object.FindObjectOfType<EVASuitController>(true);
            var desktop = UnityEngine.Object.FindObjectOfType<EVADesktopPreviewController>(true);
            if (!cam || !rigGo || !mission || !holo || !suit || !desktop)
            {
                Finish(false, "missing refs");
                yield break;
            }
            var rig = rigGo.transform;
            var cc = rigGo.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            var micro = UnityEngine.Object.FindObjectOfType<StationMicroGravityPlayer>(true);
            if (micro) micro.enabled = false;
            string dir = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Docs", "stage5", "evidence", "pairs", mode);
            Directory.CreateDirectory(dir);
            holo.welcomePanel?.SetActive(false);
            holo.hudPanel?.SetActive(false);
            holo.resultPanel?.SetActive(false);

            yield return Shot(dir, cam, rig, "v1_sleep", new Vector3(.15f, .08f, 4.86f), new Vector3(1.48f, .02f, 5.56f), 58f);
            yield return Shot(dir, cam, rig, "v2_power", new Vector3(.08f, -.17f, .37f), new Vector3(1.42f, -.22f, .37f), 68f);
            mission.ApplyShutterProgress(1f);
            yield return null;
            yield return Shot(dir, cam, rig, "v3_cupola", new Vector3(0f, .20f, -6.70f), new Vector3(0f, -.05f, -9f), 55f);
            mission.RestoreShutters();
            yield return null;
            yield return Shot(dir, cam, rig, "v4_airlock", new Vector3(0f, -.05f, 7.02f), new Vector3(0f, -.30f, 8.52f), 68f);
            yield return SolarShot(dir, cam, rig);
            yield return Welcome(dir, cam, rig, holo);
            yield return Hud(dir, cam, rig, holo);
            yield return Wrist(dir, cam, rig, suit, desktop);
            yield return AudioProbe(dir, cam);
            DumpStats(dir);
            File.WriteAllText(Path.Combine(dir, "shots_log.txt"), log.ToString());
        }

        static IEnumerator SolarShot(string dir, Camera cam, Transform rig)
        {
            var interior = GameObject.Find("SpaceStation_Interior");
            var exterior = GameObject.Find("SpaceStation_Exterior");
            if (interior) interior.SetActive(false);
            if (exterior) exterior.SetActive(true);
            var accents = Find("Exterior_Accents");
            if (accents) accents.gameObject.SetActive(true);
            var group = Find("Stage4_SolarGroup");
            var bracket = Find("Stage4_SolarBracket");
            Vector3 target = bracket && bracket.GetComponentInChildren<Renderer>(true)
                ? bracket.GetComponentInChildren<Renderer>(true).bounds.center : (group ? group.position : Vector3.zero);
            Vector3 eye = target + (group ? group.forward : Vector3.forward) * 1.05f
                + (group ? group.right * .12f + group.up * .05f : Vector3.zero);
            yield return Shot(dir, cam, rig, "v5_solar", eye, target, 48f);
            if (accents) accents.gameObject.SetActive(false);
            if (exterior) exterior.SetActive(false);
            if (interior) interior.SetActive(true);
        }

        static IEnumerator Welcome(string dir, Camera cam, Transform rig, HoloUIManager holo)
        {
            AimOnly(cam, rig, new Vector3(0f, -.17f, 2.16f), new Vector3(0f, -.02f, -.25f), 57f);
            yield return null;
            holo.welcomePanel?.SetActive(true);
            holo.hudPanel?.SetActive(false);
            holo.resultPanel?.SetActive(false);
            float t = 0f;
            while (t < 2f && Vector3.Distance(cam.transform.position, holo.transform.position) > 1.6f)
            {
                t += .05f;
                yield return new WaitForSeconds(.05f);
            }
            yield return .15f;
            yield return Shot(dir, cam, rig, "ui_welcome", new Vector3(0f, -.17f, 2.16f), new Vector3(0f, -.02f, -.25f), 57f);
        }

        static void AimOnly(Camera cam, Transform rig, Vector3 eye, Vector3 look, float fov)
        {
            Vector3 delta = eye - cam.transform.position;
            rig.position += delta;
            Vector3 d = look - eye;
            if (d.sqrMagnitude < .001f) d = Vector3.forward;
            rig.rotation = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
            cam.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, 0f, 0f);
            cam.fieldOfView = fov;
            Physics.SyncTransforms();
        }

        static IEnumerator Hud(string dir, Camera cam, Transform rig, HoloUIManager holo)
        {
            holo.OnClickFullPatrol();
            yield return .3f;
            yield return Shot(dir, cam, rig, "ui_hud", new Vector3(0f, -.17f, 2.16f), new Vector3(0f, -.02f, -.25f), 55f);
        }

        static IEnumerator Wrist(string dir, Camera cam, Transform rig, EVASuitController suit, EVADesktopPreviewController desktop)
        {
            var voice = UnityEngine.Object.FindObjectOfType<FlightControlVoice>(true);
            if (voice) voice.Clear();
            var subtitle = cam.transform.Find("Dawn_Subtitle");
            if (subtitle) subtitle.gameObject.SetActive(false);
            var interior = GameObject.Find("SpaceStation_Interior");
            var exterior = GameObject.Find("SpaceStation_Exterior");
            if (interior) interior.SetActive(false);
            if (exterior) exterior.SetActive(true);
            suit.EquipAllImmediate();
            yield return .3f;
            desktop.SetWristRaised(true);
            yield return .35f;
            yield return Shot(dir, cam, rig, "ui_wrist", new Vector3(0f, .75f, 9.4f), new Vector3(.05f, .35f, 7.9f), 54f);
            desktop.SetWristRaised(false);
            if (exterior) exterior.SetActive(false);
            if (interior) interior.SetActive(true);
        }

        static IEnumerator AudioProbe(string dir, Camera cam)
        {
            var voice = UnityEngine.Object.FindObjectOfType<FlightControlVoice>(true);
            if (!voice) yield break;
            voice.Clear();
            var subRoot = cam.transform.Find("Dawn_Subtitle");
            if (subRoot) subRoot.gameObject.SetActive(true);
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"clips\": [");
            var ids = new[] { "wake_00", "window_01", "return_00" };
            for (int n = 0; n < ids.Length; n++)
            {
                string id = ids[n];
                var clip = Resources.Load<AudioClip>("FlightControl/" + id);
                float t0 = Time.time;
                FlightControlVoice.Say(id, true);
                float start = -1f, subOn = -1f, subOff = -1f;
                bool seen = false;
                float deadline = t0 + 12f;
                while (Time.time < deadline)
                {
                    if (voice.CurrentId == id && !seen) { start = Time.time; seen = true; }
                    var sub = cam.transform.Find("Dawn_Subtitle");
                    bool on = sub && sub.gameObject.activeSelf;
                    if (seen && on && subOn < 0f) subOn = Time.time;
                    if (seen && !on && subOn > 0f) { subOff = Time.time; break; }
                    if (seen && !voice.Busy && Time.time - start > .2f) { if (subOff < 0f) subOff = Time.time; break; }
                    yield return null;
                }
                if (n > 0) sb.AppendLine(",");
                float expected = clip ? clip.length : -1f;
                float measured = subOn > 0f && subOff > subOn ? subOff - subOn : -1f;
                sb.AppendLine("    {\"id\":\"" + id + "\",\"clip_seconds\":" + expected.ToString("F3") +
                    ",\"subtitle_seconds\":" + measured.ToString("F3") +
                    ",\"delta_seconds\":" + (measured > 0 && expected > 0 ? (measured - expected).ToString("F3") : "null") +
                    ",\"current_id_ok\":" + (seen ? "true" : "false") + "}");
                log.AppendLine($"AUDIO {id} clip={expected:F3} subtitle={measured:F3} seen={seen}");
                yield return .25f;
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"scene\": \"MainStation\",");
            sb.AppendLine("  \"note\": \"Explicit three-line inspection; no extra auto voice lines were queued.\"");
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(dir, "audio_events.json"), sb.ToString());
        }

        static void DumpStats(string dir)
        {
            int renderers = 0, tris = 0, lights = 0, canvases = 0, uniqueMeshes = 0;
            var seen = new HashSet<Mesh>();
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r || !r.gameObject.activeInHierarchy) continue;
                renderers++;
                Mesh mesh = r is MeshRenderer mr && mr.GetComponent<MeshFilter>() ? mr.GetComponent<MeshFilter>().sharedMesh
                    : r is SkinnedMeshRenderer smr ? smr.sharedMesh : null;
                if (mesh && seen.Add(mesh)) { uniqueMeshes++; tris += mesh.triangles.Length / 3; }
            }
            foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>(true)) if (l && l.gameObject.activeInHierarchy) lights++;
            foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>(true)) if (c && c.gameObject.activeInHierarchy) canvases++;
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"capture_mode\": \"" + mode + "\",");
            sb.AppendLine("  \"viewport\": \"1280x720 offscreen desktop proxy; not a headset measurement\",");
            sb.AppendLine("  \"renderers\": " + renderers + ",");
            sb.AppendLine("  \"unique_meshes\": " + uniqueMeshes + ",");
            sb.AppendLine("  \"unique_triangles\": " + tris + ",");
            sb.AppendLine("  \"lights\": " + lights + ",");
            sb.AppendLine("  \"canvases\": " + canvases + ",");
            sb.AppendLine("  \"texture_memory_bytes\": " + Texture.currentTextureMemory + ",");
            sb.AppendLine("  \"graphics_driver_memory_bytes\": " + Profiler.GetAllocatedMemoryForGraphicsDriver() + ",");
            sb.AppendLine("  \"total_allocated_bytes\": " + Profiler.GetTotalAllocatedMemoryLong() + ",");
            sb.AppendLine("  \"graphics_device\": \"" + SystemInfo.graphicsDeviceName + "\",");
            sb.AppendLine("  \"graphics_memory_mb\": " + SystemInfo.graphicsMemorySize);
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(dir, "performance.json"), sb.ToString());
            log.AppendLine($"STATS renderers={renderers} tris={tris} lights={lights} canvases={canvases} texMB={Texture.currentTextureMemory / 1048576f:F1}");
        }

        static IEnumerator Shot(string dir, Camera cam, Transform rig, string name, Vector3 eye, Vector3 look, float fov)
        {
            Vector3 delta = eye - cam.transform.position;
            rig.position += delta;
            Vector3 d = look - eye;
            if (d.sqrMagnitude < .001f) d = Vector3.forward;
            rig.rotation = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
            cam.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, 0f, 0f);
            cam.fieldOfView = fov;
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            CaptureFrame(dir, cam, name, 1280, 720);
        }

        static void CaptureFrame(string dir, Camera cam, string name, int w, int h)
        {
            var previousActive = RenderTexture.active;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var prev = cam.targetTexture;
            try
            {

                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                log.AppendLine("SHOT " + name + " eye=" + cam.transform.position.ToString("F2") + " forward=" + cam.transform.forward.ToString("F2"));
            }
            finally
            {
                cam.targetTexture = prev;
                RenderTexture.active = previousActive;
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        static Transform Find(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static void Finish(bool ok, string msg)
        {
            EditorApplication.update -= Pump;
            active = null;
            SessionState.SetBool(ArmedKey, false);
            EditorApplication.playModeStateChanged -= OnState;
            if (log != null) Debug.Log("[S5Q] " + msg + "\n" + log);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string flag = Path.Combine(root, "Library", "stage5_suppress.flag");
            if (File.Exists(flag)) File.Delete(flag);
            Debug.Log("[S5Q] " + (ok ? "PASS" : "FAIL"));
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
