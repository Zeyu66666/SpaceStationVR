using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using SpaceStationVR.EVA.EditorTools;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class P1FindProbe
    {
        const string Armed = "[P1F] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;

        static P1FindProbe() { EditorApplication.playModeStateChanged += OnPlay; }
        public static void BatchRun()
        {
            EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Armed, true); EditorApplication.isPlaying = true;
        }
        static void OnPlay(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Armed, false))
            {
                SessionState.SetBool(Armed, false); active = Run();
                started = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Pump; EditorApplication.update += Pump;
            }
        }
        static void Pump()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Pump; return; }
            if (EditorApplication.timeSinceStartup - started > 120) { Finish(1); return; }
            if (waitGame > 0) { if (Time.time < waitGame) return; waitGame = -1; }
            try
            {
                var cur = stack.Count > 0 ? stack.Peek() : active;
                if (cur == null || !cur.MoveNext()) { if (stack.Count > 0) { stack.Pop(); return; } active = null; Finish(0); return; }
                if (cur.Current is IEnumerator n) { stack.Push(n); return; }
                if (cur.Current is float f) waitGame = Time.time + f;
            }
            catch (Exception e) { report.AppendLine("EXCEPTION " + e); active = null; stack.Clear(); Finish(1); }
        }
        static void Finish(int code)
        {
            EditorApplication.update -= Pump; Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "p1find_report.txt"), report.ToString());
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }
        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main;
            var voice = UnityEngine.Object.FindObjectOfType<FlightControlVoice>();
            if (voice) voice.SetSubtitlesVisible(false);
            var term = GameObject.Find("Station_HoloTerminal");
            if (term) term.SetActive(false);
            foreach (var pr in UnityEngine.Object.FindObjectsOfType<ParticleSystemRenderer>(true))
                if (pr) pr.enabled = false;

            Renderer side = null, frame = null, glow = null, rail = null, front = null;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r) continue;
                if (r.name == "Cupola_SideGlass_R") side = r;
                else if (r.name == "Cupola_SideFrame_R") frame = r;
                else if (r.name == "Cupola_SideGlow_R") glow = r;
                else if (r.name == "Cupola_SideRail_R") rail = r;
                else if (r.name == "Window_Glass_Pane") front = r;
            }
            report.AppendLine("SIDE " + Name(side) + " mat=" + Mat(side));
            report.AppendLine("FRAME " + Name(frame) + " mat=" + Mat(frame));
            report.AppendLine("GLOW " + Name(glow) + " mat=" + Mat(glow));
            report.AppendLine("RAIL " + Name(rail) + " mat=" + Mat(rail));
            report.AppendLine("FRONTGLASS " + Name(front) + " mat=" + Mat(front));

            Vector3 widePos = new Vector3(-0.95f, 0.22f, -6.98f);
            Vector3 wideLook = new Vector3(-1.85f, 0.30f, -6.90f);
            Vector3 closePos = new Vector3(-1.05f, 0.18f, -6.90f);
            Vector3 closeLook = new Vector3(-1.90f, 0.30f, -6.85f);
            yield return Shot("p1_before_wide", widePos, wideLook, 80f);
            yield return Shot("p1_before_close", closePos, closeLook, 85f);

            if (side)
            {
                side.enabled = false;
                yield return Shot("p1_before_no_sideglass", widePos, wideLook, 80f);
                side.enabled = true;
            }
            if (frame)
            {
                frame.enabled = false;
                yield return Shot("p1_before_no_frame", widePos, wideLook, 80f);
                frame.enabled = true;
            }
            if (glow)
            {
                glow.enabled = false;
                yield return Shot("p1_before_no_glow", widePos, wideLook, 80f);
                glow.enabled = true;
            }

            // Material switch test: side screen (Mat_Screen_Main) -> front window glass.
            Material glass = front != null ? front.sharedMaterial : null;
            if (side && glass != null)
            {
                side.sharedMaterial = glass;
                var sideL = GameObject.Find("Cupola_SideGlass_L");
                if (sideL) sideL.GetComponent<Renderer>().sharedMaterial = glass;
                yield return .2f;
                yield return Shot("p1_after_glass_wide", widePos, wideLook, 80f);
                yield return Shot("p1_after_glass_close", closePos, closeLook, 85f);
                report.AppendLine("AFTER side mat=" + Mat(side) + " glass=" + glass.name);
            }

            // Also show the corrected side window from a standing player height.
            yield return Shot("p1_after_glass_eye", new Vector3(-0.85f, 0.05f, -6.95f), new Vector3(-1.95f, 0.20f, -6.85f), 80f);
            report.AppendLine("DONE");
        }

        static IEnumerator Shot(string name, Vector3 pos, Vector3 look, float fov)
        {
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
            yield return null; yield return null;
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null; cam.targetTexture = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex); rt.Release(); UnityEngine.Object.Destroy(rt);
            report.AppendLine("SHOT " + name);
        }

        static string Name(Renderer r) => r ? r.name : "null";
        static string Mat(Renderer r) => r && r.sharedMaterial ? r.sharedMaterial.name : "null";
    }
}
