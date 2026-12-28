using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using SpaceStationVR.EVA.EditorTools;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class Round2Probe
    {
        const string Armed = "[R2] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;
        static Transform rig;
        static EVAAirlockSequence airlock;
        static EVASuitController suit;
        static StationMissionManager mission;

        static Round2Probe() { EditorApplication.playModeStateChanged += OnPlay; }

        public static void BatchRun()
        {
            EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Armed, true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlay(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Armed, false))
            {
                SessionState.SetBool(Armed, false);
                active = Run();
                started = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Pump;
                EditorApplication.update += Pump;
            }
        }

        static void Pump()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Pump; return; }
            if (EditorApplication.timeSinceStartup - started > 240) { Finish(1); return; }
            if (waitGame > 0) { if (Time.time < waitGame) return; waitGame = -1; }
            try
            {
                var cur = stack.Count > 0 ? stack.Peek() : active;
                if (cur == null || !cur.MoveNext())
                {
                    if (stack.Count > 0) { stack.Pop(); return; }
                    active = null; Finish(0); return;
                }
                if (cur.Current is IEnumerator n) { stack.Push(n); return; }
                if (cur.Current is float f) waitGame = Time.time + f;
            }
            catch (Exception e) { report.AppendLine("EXCEPTION " + e); active = null; stack.Clear(); Finish(1); }
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Pump;
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "round2_report.txt"), report.ToString());
            Debug.Log("[R2] " + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main;
            var rigGo = GameObject.Find("VR_Player_Rig");
            rig = rigGo ? rigGo.transform : null;
            var eva = GameObject.Find("EVA_SystemRoot");
            if (eva)
            {
                airlock = eva.GetComponent<EVAAirlockSequence>();
                suit = eva.GetComponent<EVASuitController>();
            }
            mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            report.AppendLine("CAM " + Fmt(cam.transform.position) + " rig=" + (rig ? Fmt(rig.position) : "null"));

            // ---- P1 candidates: terminal front/back, sleep cabin, medbay
            var term = GameObject.Find("Station_HoloTerminal");
            if (term)
            {
                var termTf = term.transform;
                report.AppendLine("TERM pos=" + Fmt(termTf.position) + " fwd=" + Fmt(termTf.forward) + " rot=" + termTf.eulerAngles.ToString("F1") + " active=" + term.activeInHierarchy);
                var rs = term.GetComponentsInChildren<Renderer>(true);
                report.AppendLine("TERM renderers=" + rs.Length);
                yield return ShotCam("r2_terminal_front", termTf.position + termTf.forward * 1.45f, termTf.position);
                yield return ShotCam("r2_terminal_back", termTf.position - termTf.forward * 1.45f, termTf.position);
                term.SetActive(false);
                yield return ShotCam("r2_terminal_back_off", termTf.position - termTf.forward * 1.45f, termTf.position);
                term.SetActive(true);
            }
            yield return ShotCam("r2_spawn_fwd", new Vector3(0f, -0.05f, 1.2f), new Vector3(0f, 0.5f, 6.0f));
            yield return ShotCam("r2_sleep", new Vector3(0f, -0.05f, 5.4f), new Vector3(1.5f, 0.1f, 5.5f));
            yield return ShotCam("r2_medbay", new Vector3(0f, -0.05f, 3.0f), new Vector3(1.5f, 0.2f, 3.0f));
            LogPanelsWithCyan();

            // ---- start mission through player UI
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            var startBtn = holo && holo.welcomePanel ? holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>() : null;
            if (startBtn) startBtn.onClick.Invoke();
            yield return .6f;
            var voice = FlightControlVoice.Instance;
            if (voice) voice.SetSubtitlesVisible(false);

            // ---- airlock baseline
            Vector3 airPos = new Vector3(0f, -0.19f, 9.35f);
            Vector3 airLook = new Vector3(0f, -0.15f, 7.45f);
            yield return ShotCam("r2_airlock_base", airPos, airLook);
            LogRays("AIR", airPos, airLook);
            yield return ToggleSet("lines", ToggleLines(false).Count, () => ToggleLines(true), airPos, airLook, "r2_airlock_no_lines");
            yield return ToggleSet("particles", ToggleParticles(false).Count, () => ToggleParticles(true), airPos, airLook, "r2_airlock_no_particles");
            yield return ToggleSet("handrails", ToggleHandrails(false).Count, () => ToggleHandrails(true), airPos, airLook, "r2_airlock_no_handrails");
            yield return ToggleSet("stage5", ToggleRoot("Stage5_DetailKit", false).Count, () => ToggleRoot("Stage5_DetailKit", true), airPos, airLook, "r2_airlock_no_stage5");
            yield return ToggleSet("ambient", ToggleRoot("Station_AmbientZeroGProps", false).Count, () => ToggleRoot("Station_AmbientZeroGProps", true), airPos, airLook, "r2_airlock_no_ambient");
            FindRed(airPos, airLook);

            // ---- console baseline (black band across status)
            Vector3 conPos = new Vector3(0f, -0.19f, 8.25f);
            Vector3 conLook = new Vector3(-1.22f, -0.45f, 7.55f);
            yield return ShotCam("r2_console_base", conPos, conLook);
            LogRays("CONSOLE", conPos, conLook);
            yield return ToggleSet("console_lines", ToggleLines(false).Count, () => ToggleLines(true), conPos, conLook, "r2_console_no_lines");
            yield return ToggleSet("console_particles", ToggleParticles(false).Count, () => ToggleParticles(true), conPos, conLook, "r2_console_no_particles");
            yield return ToggleSet("console_handrails", ToggleHandrails(false).Count, () => ToggleHandrails(true), conPos, conLook, "r2_console_no_handrails");
            yield return ToggleSet("console_stage5", ToggleRoot("Stage5_DetailKit", false).Count, () => ToggleRoot("Stage5_DetailKit", true), conPos, conLook, "r2_console_no_stage5");

            // ---- P2 after window open + probe self-test + plants
            mission.StartFullPatrol();
            yield return .4f;
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            yield return ShotCam("r2_bio_before_open", new Vector3(0.30f, -0.05f, -5.80f), new Vector3(0.50f, 0.20f, -6.55f));
            // go dome and dwell to open window
            rig.position = new Vector3(0f, -1.55f, -6.70f);
            yield return null;
            cam.transform.rotation = Quaternion.LookRotation((new Vector3(0f, 0.10f, -8.20f) - cam.transform.position).normalized, Vector3.up);
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 14f) { t += .15f; yield return .15f; }
            report.AppendLine("WINDOW open=" + mission.WindowFullyOpen);
            var ops = UnityEngine.Object.FindObjectOfType<StationOps>();
            if (ops)
            {
                var bio = ops.Find("BioLab");
                if (bio != null)
                {
                    bio.standby = true;
                    if (bio.extra != null && !bio.extra.done) ops.HandleExtraActivated(bio, "round2probe");
                    yield return .8f;
                    report.AppendLine("BIO standby=" + bio.standby + " extra=" + (bio.extra != null && bio.extra.done));
                }
            }
            var grow = GameObject.Find("VFX_BioGrowLight");
            if (grow) grow.SetActive(true);
            var box = GameObject.Find("Prop_SpacePlantBox");
            if (box) { box.transform.position = new Vector3(0.46f, 0.22f, -6.59f); box.transform.rotation = Quaternion.identity; }
            yield return .3f;
            yield return ShotCam("r2_bio_open_plant", new Vector3(0.30f, -0.05f, -5.80f), new Vector3(0.50f, 0.20f, -6.55f));
            yield return ShotCam("r2_bio_open_plant_close", new Vector3(0.36f, -0.02f, -6.02f), new Vector3(0.50f, 0.22f, -6.52f));
            LogPlant(box);

            report.AppendLine("DONE");
        }

        static IEnumerator ToggleSet(string tag, int count, Action restore, Vector3 pos, Vector3 look, string shot)
        {
            yield return null;
            yield return null;
            yield return ShotCam(shot, pos, look);
            report.AppendLine("TOGGLE " + tag + " count=" + count);
            restore?.Invoke();
            yield return null;
        }

        static List<GameObject> ToggleLines(bool on)
        {
            var list = new List<GameObject>();
            foreach (var lr in UnityEngine.Object.FindObjectsOfType<LineRenderer>(true))
            {
                if (!lr) continue;
                lr.enabled = on;
                list.Add(lr.gameObject);
            }
            return list;
        }

        static List<GameObject> ToggleParticles(bool on)
        {
            var list = new List<GameObject>();
            foreach (var pr in UnityEngine.Object.FindObjectsOfType<ParticleSystemRenderer>(true))
            {
                if (!pr) continue;
                pr.enabled = on;
                list.Add(pr.gameObject);
            }
            return list;
        }

        static List<GameObject> ToggleHandrails(bool on)
        {
            var list = new List<GameObject>();
            foreach (var h in UnityEngine.Object.FindObjectsOfType<StationInteriorHandrail>(true))
            {
                if (!h) continue;
                foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
                list.Add(h.gameObject);
            }
            foreach (var h in UnityEngine.Object.FindObjectsOfType<EVAHandrail>(true))
            {
                if (!h) continue;
                foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
                list.Add(h.gameObject);
            }
            return list;
        }

        static List<GameObject> ToggleRoot(string rootName, bool on)
        {
            var list = new List<GameObject>();
            var root = GameObject.Find(rootName);
            if (!root) return list;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = on;
                list.Add(r.gameObject);
            }
            return list;
        }

        static void LogRays(string tag, Vector3 pos, Vector3 look)
        {
            var rot = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
            var saved = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(pos, rot);
            float[] xs = { .10f, .20f, .30f, .42f, .52f, .62f, .72f, .82f, .92f };
            float[] ys = { .93f, .87f, .80f, .72f };
            foreach (var y in ys)
                foreach (var x in xs)
                {
                    var ray = cam.ViewportPointToRay(new Vector3(x, y, 0f));
                    var hits = new List<(float d, string s)>();
                    foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                        if (!r.bounds.IntersectRay(ray, out float d) || d < 0.2f || d > 12f) continue;
                        hits.Add((d, PathOf(r.transform) + " c=" + Fmt(r.bounds.center) + " s=" + r.bounds.size.ToString("F2") + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "-")));
                    }
                    if (hits.Count == 0) continue;
                    report.AppendLine("RAY " + tag + " " + x.ToString("F2") + "," + y.ToString("F2"));
                    foreach (var h in hits.OrderBy(h => h.d).Take(5)) report.AppendLine("  " + h.d.ToString("F2") + " " + h.s);
                }
            cam.transform.rotation = saved;
        }

        static void FindRed(Vector3 pos, Vector3 look)
        {
            var rot = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
            var tex = RenderTex(480, 270, pos, rot);
            var px = tex.GetPixels();
            int w = tex.width, h = tex.height;
            int count = 0;
            float sx = 0, sy = 0;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    var c = px[y * w + x];
                    if (c.r > .30f && c.r > c.g * 1.55f && c.r > c.b * 1.55f)
                    {
                        count++;
                        sx += x; sy += y;
                    }
                }
            report.AppendLine("RED pixels=" + count);
            if (count > 0)
            {
                float cx = sx / count / w, cy = sy / count / h;
                report.AppendLine("RED centroid=" + cx.ToString("F2") + "," + cy.ToString("F2"));
                cam.transform.SetPositionAndRotation(pos, rot);
                var ray = cam.ViewportPointToRay(new Vector3(cx, cy, 0f));
                foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!r.bounds.IntersectRay(ray, out float d) || d > 12f) continue;
                    report.AppendLine("  redrend " + d.ToString("F2") + " " + PathOf(r.transform) + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "-"));
                }
            }
            UnityEngine.Object.Destroy(tex);
        }

        static void LogPanelsWithCyan()
        {
            report.AppendLine("--- large dark panels near cyan ---");
            var cyan = new List<Renderer>();
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r.enabled || !r.sharedMaterial) continue;
                if (r.sharedMaterial.name.Contains("Glow_Cyan") && r.bounds.size.x > .25f)
                    cyan.Add(r);
            }
            report.AppendLine("cyan strips=" + cyan.Count);
            foreach (var c in cyan)
                report.AppendLine("  CYAN " + PathOf(c.transform) + " c=" + Fmt(c.bounds.center) + " s=" + c.bounds.size.ToString("F2"));
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r.enabled || !r.sharedMaterial) continue;
                var n = r.sharedMaterial.name;
                if (!(n.Contains("Dark") || n.Contains("Black") || n.Contains("Screen") || n.Contains("Glass"))) continue;
                var b = r.bounds;
                if (b.size.x < .8f || b.size.y < .6f) continue;
                if (cyan.Any(c => Vector3.Distance(c.bounds.center, b.center) < 1.6f))
                    report.AppendLine("  DARK " + PathOf(r.transform) + " c=" + Fmt(b.center) + " s=" + b.size.ToString("F2") + " mat=" + n);
            }
        }

        static void LogPlant(GameObject box)
        {
            if (!box) return;
            foreach (var r in box.GetComponentsInChildren<Renderer>(true))
                report.AppendLine("PLANT " + PathOf(r.transform) + " c=" + Fmt(r.bounds.center) + " s=" + r.bounds.size.ToString("F2") + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "-"));
            var seed = box.transform.Find("PlantBox_Seedlings");
            if (seed) report.AppendLine("SEED localScale=" + seed.localScale.ToString("F2") + " localPos=" + Fmt(seed.localPosition));
        }

        static Texture2D RenderTex(int w, int h, Vector3 pos, Quaternion rot)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            var prevRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            cam.transform.rotation = prevRot;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
            return tex;
        }

        static IEnumerator ShotCam(string name, Vector3 pos, Vector3 look)
        {
            if (!cam) yield break;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
            yield return null;
            yield return null;
            Save(name);
            report.AppendLine("SHOT " + name + " cam=" + Fmt(pos) + " look=" + Fmt(look));
        }

        static void Save(string name)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            rt.Release();
            UnityEngine.Object.Destroy(rt);
        }

        static string Fmt(Vector3 v) => "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            int guard = 0;
            while (t.parent != null && guard++ < 8) { t = t.parent; sb.Insert(0, t.name + "/"); }
            return sb.ToString();
        }
    }
}


