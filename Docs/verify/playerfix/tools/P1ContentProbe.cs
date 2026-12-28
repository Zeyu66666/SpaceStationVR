using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    public static class P1ContentProbe
    {
        const string Armed = "[P1C] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;

        static P1ContentProbe() { EditorApplication.playModeStateChanged += OnPlay; }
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
            if (EditorApplication.timeSinceStartup - started > 150) { Finish(1); return; }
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
            File.WriteAllText(Path.Combine(outDir, "p1content_report.txt"), report.ToString());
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

            Renderer side = null, sideL = null, main = null, life = null;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r) continue;
                if (r.name == "Cupola_SideGlass_R") side = r;
                else if (r.name == "Cupola_SideGlass_L") sideL = r;
                else if (r.name == "FlightCtrl_MonGlass_1") main = r;
                else if (r.name == "CrewTablet_Screen") life = r;
            }
            var driver = UnityEngine.Object.FindObjectOfType<StationTelemetryScreenDriver>();
            report.AppendLine("SIDE=" + M(side) + " MAIN=" + M(main) + " LIFE=" + M(life) + " driver=" + (driver != null));

            Vector3 pos = new Vector3(-1.05f, 0.18f, -6.90f);
            Vector3 look = new Vector3(-1.90f, 0.30f, -6.85f);
            yield return Shot("p1c_before", pos, look);
            if (side) { side.enabled = false; yield return Shot("p1c_before_no_side", pos, look); side.enabled = true; }

            // Start mission so the telemetry screens are in a fault/active state.
            var mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            if (mission != null) { mission.StartFullPatrol(); yield return .8f; }
            yield return Shot("p1c_mission_start", pos, look);

            if (driver != null)
            {
                driver.CollectScreens();
                yield return .8f;
                yield return Shot("p1c_after_collect", pos, look);
            }

            if (side && main != null)
            {
                var mpb = new MaterialPropertyBlock();
                main.GetPropertyBlock(mpb);
                side.SetPropertyBlock(mpb);
                if (sideL) sideL.SetPropertyBlock(mpb);
                yield return .3f;
                yield return Shot("p1c_after_main_block", pos, look);
                side.sharedMaterial = main.sharedMaterial;
                if (sideL) sideL.sharedMaterial = main.sharedMaterial;
                yield return .3f;
                yield return Shot("p1c_after_main_mat", pos, look);
            }
            if (side && life != null)
            {
                side.sharedMaterial = life.sharedMaterial;
                if (sideL) sideL.sharedMaterial = life.sharedMaterial;
                yield return .3f;
                yield return Shot("p1c_after_life_mat", pos, look);
            }
            report.AppendLine("DONE");
        }

        static IEnumerator Shot(string name, Vector3 pos, Vector3 look)
        {
            cam.fieldOfView = 85f;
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

        static string M(Renderer r) => r && r.sharedMaterial ? r.name + ":" + r.sharedMaterial.name : (r ? r.name : "null");
    }
}
