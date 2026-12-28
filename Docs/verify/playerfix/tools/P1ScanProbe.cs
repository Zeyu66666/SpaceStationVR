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

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class P1ScanProbe
    {
        const string Armed = "[P1S] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;

        static P1ScanProbe() { EditorApplication.playModeStateChanged += OnPlay; }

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
            if (EditorApplication.timeSinceStartup - started > 300) { Finish(1); return; }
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
            File.WriteAllText(Path.Combine(outDir, "p1scan_report.txt"), report.ToString());
            Debug.Log("[P1S] " + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "p1scan");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main != null ? Camera.main : UnityEngine.Object.FindObjectOfType<Camera>();
            report.AppendLine("CAM " + (cam ? cam.name + " " + cam.transform.position.ToString("F2") : "NULL"));
            var voice = UnityEngine.Object.FindObjectOfType<FlightControlVoice>();
            if (voice != null) voice.SetSubtitlesVisible(false);
            var term = GameObject.Find("Station_HoloTerminal");
            if (term) term.SetActive(false);

            // Hide particles that could obscure wall panels.
            foreach (var pr in UnityEngine.Object.FindObjectsOfType<ParticleSystemRenderer>(true))
                if (pr) pr.enabled = false;

            // Full station: 1m along the central axis, both side walls, both end directions, ceiling/floor.
            for (float z = -7.5f; z <= 10.01f; z += 1.0f)
            {
                string tag = z.ToString("0.0").Replace('-', 'm').Replace('.', '_');
                yield return Shot("L_" + tag, new Vector3(-0.35f, 0.10f, z), new Vector3(-1.75f, 0.10f, z), 75f);
                yield return Shot("R_" + tag, new Vector3(0.35f, 0.10f, z), new Vector3(1.75f, 0.10f, z), 75f);
                yield return Shot("F_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 0.10f, z - 3.0f), 75f);
                yield return Shot("B_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 0.10f, z + 3.0f), 75f);
                yield return Shot("U_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 1.60f, z), 75f);
                yield return Shot("D_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, -1.40f, z), 75f);
            }

            // End walls close.
            yield return Shot("END_FRONT", new Vector3(0f, 0.10f, -6.9f), new Vector3(0f, 0.30f, -8.15f), 75f);
            yield return Shot("END_REAR", new Vector3(0f, 0.10f, 9.6f), new Vector3(0f, 0.30f, 10.35f), 75f);

            // Ladder/airlock area, denser, both walls and up.
            for (float z = 6.6f; z <= 9.61f; z += 0.5f)
            {
                string tag = z.ToString("0.0").Replace('.', '_');
                yield return Shot("AL_L_" + tag, new Vector3(-0.35f, 0.10f, z), new Vector3(-1.75f, 0.25f, z), 75f);
                yield return Shot("AL_R_" + tag, new Vector3(0.35f, 0.10f, z), new Vector3(1.75f, 0.25f, z), 75f);
                yield return Shot("AL_U_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 1.70f, z), 75f);
                yield return Shot("AL_F_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 0.10f, z - 2.0f), 75f);
                yield return Shot("AL_B_" + tag, new Vector3(0f, 0.10f, z), new Vector3(0f, 0.10f, z + 2.0f), 75f);
            }

            // Side close-ups at eye level along the full corridor, 0.5m steps, looking at each wall.
            for (float z = -7.0f; z <= 10.01f; z += 0.5f)
            {
                string tag = z.ToString("0.0").Replace('-', 'm').Replace('.', '_');
                yield return Shot("CL_L_" + tag, new Vector3(-0.9f, 0.20f, z), new Vector3(-1.75f, 0.25f, z), 80f);
                yield return Shot("CL_R_" + tag, new Vector3(0.9f, 0.20f, z), new Vector3(1.75f, 0.25f, z), 80f);
            }

            LogPanels();
            LogExteriorIntrusion();
            report.AppendLine("DONE");
        }

        static IEnumerator Shot(string name, Vector3 pos, Vector3 look, float fov)
        {
            if (!cam) yield break;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
            yield return null; yield return null;
            const int w = 640, h = 360;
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
            UnityEngine.Object.Destroy(tex); rt.Release(); UnityEngine.Object.Destroy(rt);
        }

        static void LogPanels()
        {
            report.AppendLine("--- dark flat panels ---");
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r || !r.enabled || !r.sharedMaterial) continue;
                var m = r.sharedMaterial.name;
                if (!(m.Contains("Dark") || m.Contains("Screen") || m.Contains("Glass") || m.Contains("Black"))) continue;
                var b = r.bounds;
                if (b.size.x < .30f || b.size.y < .30f) continue;
                if (Mathf.Abs(b.center.x) > 2.01f || b.center.y < -2f || b.center.y > 2.3f) continue;
                report.AppendLine("PANEL " + PathOf(r.transform) + " c=" + Fmt(b.center) + " s=" + b.size.ToString("F2") + " mat=" + m);
            }
            report.AppendLine("--- cyan/white glow strips ---");
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r || !r.enabled || !r.sharedMaterial) continue;
                var m = r.sharedMaterial.name;
                if (!(m.Contains("Glow_Cyan") || m.Contains("Glow_White") || m.Contains("Light") || m.Contains("LED"))) continue;
                var b = r.bounds;
                if (b.size.x < .20f) continue;
                report.AppendLine("GLOW " + PathOf(r.transform) + " c=" + Fmt(b.center) + " s=" + b.size.ToString("F2") + " mat=" + m);
            }
        }

        static void LogExteriorIntrusion()
        {
            report.AppendLine("--- exterior/other roots intruding ---");
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r || !r.enabled) continue;
                var path = PathOf(r.transform);
                if (path.StartsWith("SpaceStation_Interior/")) continue;
                var b = r.bounds;
                if (b.center.x > -2.2f && b.center.x < 2.2f && b.center.y > -2.2f && b.center.y < 2.4f &&
                    b.center.z > -8.6f && b.center.z < 11.0f)
                    report.AppendLine("INTRUDE " + path + " c=" + Fmt(b.center) + " s=" + b.size.ToString("F2"));
            }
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

