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
using UnityEngine.UI;

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class Round2fProbe
    {
        const string Armed = "[R2F] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;
        static EVAAirlockSequence airlock;
        static EVASuitController suit;
        static StationMissionManager mission;

        static Round2fProbe() { EditorApplication.playModeStateChanged += OnPlay; }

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
            if (EditorApplication.timeSinceStartup - started > 200) { Finish(1); return; }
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
            File.WriteAllText(Path.Combine(outDir, "round2f_report.txt"), report.ToString());
            Debug.Log("[R2F] " + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main;
            var eva = GameObject.Find("EVA_SystemRoot");
            if (eva) { airlock = eva.GetComponent<EVAAirlockSequence>(); suit = eva.GetComponent<EVASuitController>(); }
            mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            var term = GameObject.Find("Station_HoloTerminal");
            var polish = UnityEngine.Object.FindObjectOfType<SpaceStationVR.Stage5.Stage5UIPolish>();
            var canvas = term ? term.GetComponent<Canvas>() : null;

            // P1: screen back before/after (Stage5 backface hide uses Canvas.enabled, mission stays alive).
            if (term && canvas)
            {
                if (polish) polish.enabled = false;
                canvas.enabled = true;
                Vector3 backPos = term.transform.position + term.transform.forward * 1.35f;
                yield return Shot("r2f_p1_screenback_welcome", backPos, term.transform.position);
                var startBtn = holo && holo.welcomePanel ? holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>() : null;
                if (startBtn) startBtn.onClick.Invoke();
                yield return .8f;
                yield return Shot("r2f_p1_screenback_hud", backPos, term.transform.position);
                if (polish) polish.enabled = true;
                yield return .4f;
                yield return Shot("r2f_p1_screenback_hidden", backPos, term.transform.position);
                report.AppendLine("CANVAS enabled=" + canvas.enabled + " term=" + Fmt(term.transform.position));
            }

            // Window + console ready/vacuum with final cue rings.
            mission.StartFullPatrol();
            yield return .4f;
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            mission.TryOpenWindow();
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 8f) { t += .15f; yield return .15f; }
            report.AppendLine("WINDOW " + mission.WindowFullyOpen);
            suit.EquipAllImmediate();
            yield return .4f;
            Vector3 cp = new Vector3(0f, -0.19f, 8.25f), cl = new Vector3(-1.22f, -0.45f, 7.55f);
            yield return Shot("r2f_console_ready", cp, cl);
            airlock.TryStartDepressurize(.12f);
            t = 0f;
            while (airlock.CurrentState != EVAAirlockState.DepressurizedIndoors && t < 8f) { t += .15f; yield return .15f; }
            report.AppendLine("STATE " + airlock.CurrentState);
            yield return Shot("r2f_console_vacuum", cp, cl);

            Vector3 ladder = FindLadderCenter();
            yield return Shot("r2f_exit_cue", new Vector3(0f, -0.19f, 8.55f), ladder);
            yield return Shot("r2f_chest_down", new Vector3(0f, -0.19f, 8.80f), new Vector3(0f, -1.10f, 8.20f));
            var box = FindVisualBox();
            yield return Shot("r2f_p2_original", new Vector3(0.30f, -0.05f, -5.85f), new Vector3(0.45f, -0.30f, -6.72f));
            report.AppendLine("BOX " + (box ? Fmt(box.transform.position) : "null"));
            report.AppendLine("DONE");
        }

        static Vector3 FindLadderCenter()
        {
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                if (r && r.name == "EVA_Airlock_Ladder") return r.bounds.center;
            return new Vector3(0f, 1.25f, 7.66f);
        }

        static GameObject FindVisualBox()
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>(true))
                if (t.name == "Prop_SpacePlantBox" && t.Find("PlantBox_Seedlings") != null) return t.gameObject;
            return null;
        }

        static IEnumerator Shot(string name, Vector3 pos, Vector3 look)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
            yield return null;
            yield return null;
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
            report.AppendLine("SHOT " + name + " cam=" + Fmt(pos) + " look=" + Fmt(look));
        }

        static string Fmt(Vector3 v) => "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
    }
}
