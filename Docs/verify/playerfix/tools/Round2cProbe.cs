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
    public static class Round2cProbe
    {
        const string Armed = "[R2C] Armed";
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

        static Round2cProbe() { EditorApplication.playModeStateChanged += OnPlay; }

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
            File.WriteAllText(Path.Combine(outDir, "round2c_report.txt"), report.ToString());
            Debug.Log("[R2C] " + report);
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
            var startBtn = holo && holo.welcomePanel ? holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>() : null;
            if (startBtn) startBtn.onClick.Invoke();
            yield return .6f;
            var voice = FlightControlVoice.Instance;
            if (voice) voice.SetSubtitlesVisible(false);

            // P1: lab side of the lab/cupola portal bulkhead, offset right so the portal is lower-left.
            yield return Shot("r2c_p1_lab", new Vector3(0.55f, -0.05f, -4.30f), new Vector3(0.0f, 0.55f, -5.25f));
            var bulk = Find("Bulkhead_Portal_LabCupola");
            if (bulk) { bulk.enabled = false; yield return Shot("r2c_p1_lab_no_bulk", new Vector3(0.55f, -0.05f, -4.30f), new Vector3(0.0f, 0.55f, -5.25f)); bulk.enabled = true; }
            report.AppendLine("BULK " + (bulk ? bulk.transform.name + " " + bulk.bounds.size.ToString("F2") + " mat=" + bulk.sharedMaterial.name : "null"));

            // Airlock/console after grip removal.
            Vector3 ap = new Vector3(0f, -0.19f, 9.35f), al = new Vector3(0f, -0.15f, 7.45f);
            yield return Shot("r2c_airlock", ap, al);
            report.AppendLine("GRIP exists=" + (GameObject.Find("S5_Airlock_Grip") != null));
            Vector3 cp = new Vector3(0f, -0.19f, 8.25f), cl = new Vector3(-1.22f, -0.45f, 7.55f);
            yield return Shot("r2c_console_no_suit", cp, cl);

            // Complete repairs, open window at the dome with the camera itself.
            mission.StartFullPatrol();
            yield return .4f;
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            cam.transform.SetPositionAndRotation(new Vector3(0f, -0.05f, -6.70f),
                Quaternion.LookRotation((new Vector3(0f, 0.10f, -8.20f) - new Vector3(0f, -0.05f, -6.70f)).normalized, Vector3.up));
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 14f) { t += .15f; yield return .15f; }
            report.AppendLine("WINDOW " + mission.WindowFullyOpen);

            // console ready + vacuum, with suit/helmet
            suit.EquipAllImmediate();
            yield return .5f;
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation((cl - cp).normalized, Vector3.up));
            yield return null;
            yield return Shot("r2c_console_ready", cp, cl);
            airlock.TryStartDepressurize(.12f);
            t = 0f;
            while (airlock.CurrentState != EVAAirlockState.DepressurizedIndoors && t < 8f) { t += .15f; yield return .15f; }
            cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation((cl - cp).normalized, Vector3.up));
            yield return null;
            yield return Shot("r2c_console_vacuum", cp, cl);

            // exit cue at the actual ladder/hatch click point
            var ladder = GameObject.Find("EVA_Airlock_Ladder");
            Vector3 lp = ladder ? ladder.transform.position : new Vector3(0f, 1.25f, 7.66f);
            yield return Shot("r2c_exit_cue", new Vector3(0f, -0.19f, 8.55f), lp);
            report.AppendLine("LADDER " + Fmt(lp));

            // chest top-down (no giant label)
            yield return Shot("r2c_chest_down", new Vector3(0f, -0.19f, 8.80f), new Vector3(0f, -1.10f, 8.20f));

            // P2 after window open + probe self-test + plants; visual box left as spawned.
            var ops = UnityEngine.Object.FindObjectOfType<StationOps>();
            var bio = ops ? ops.Find("BioLab") : null;
            if (bio != null) { bio.standby = true; if (bio.extra != null && !bio.extra.done) ops.HandleExtraActivated(bio, "round2c"); }
            var grow = GameObject.Find("VFX_BioGrowLight");
            if (grow) grow.SetActive(true);
            var box = FindVisualBox();
            report.AppendLine("BOX " + (box ? Fmt(box.transform.position) + " rot=" + box.transform.eulerAngles.ToString("F1") : "null"));
            yield return .6f;
            yield return Shot("r2c_p2_open_plant", new Vector3(0.30f, -0.05f, -5.80f), new Vector3(box ? box.transform.position.x : 0.46f, 0.22f, box ? box.transform.position.z : -6.55f));
            yield return Shot("r2c_p2_open_plant_wide", new Vector3(0.20f, 0.05f, -5.40f), new Vector3(0.0f, 0.15f, -7.0f));
            report.AppendLine("DONE");
        }

        static Renderer Find(string name)
        {
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                if (r && r.name == name) return r;
            return null;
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
