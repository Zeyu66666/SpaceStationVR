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
    public static class Round2bProbe
    {
        const string Armed = "[R2B] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;
        static StationMissionManager mission;

        static Round2bProbe() { EditorApplication.playModeStateChanged += OnPlay; }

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
            File.WriteAllText(Path.Combine(outDir, "round2b_report.txt"), report.ToString());
            Debug.Log("[R2B] " + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main;
            mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            var startBtn = holo && holo.welcomePanel ? holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>() : null;
            if (startBtn) startBtn.onClick.Invoke();
            yield return .6f;
            var voice = FlightControlVoice.Instance;
            if (voice) voice.SetSubtitlesVisible(false);

            // P1: dark bulkhead + cyan portal glow at the lab/cupola portal.
            yield return Shot("r2_p1_base", new Vector3(0.35f, -0.05f, -6.55f), new Vector3(0.0f, 0.45f, -5.25f));
            var bulk = Find("Bulkhead_Portal_LabCupola");
            var glow = Find("PortalGlow_LabCupola");
            report.AppendLine("BULK " + (bulk ? bulk.name + " c=" + Fmt(bulk.bounds.center) + " s=" + bulk.bounds.size.ToString("F2") + " mat=" + Mat(bulk) : "null"));
            report.AppendLine("GLOW " + (glow ? glow.name + " c=" + Fmt(glow.bounds.center) + " s=" + glow.bounds.size.ToString("F2") + " mat=" + Mat(glow) : "null"));
            if (bulk) { bulk.enabled = false; yield return Shot("r2_p1_no_bulkhead", new Vector3(0.35f, -0.05f, -6.55f), new Vector3(0.0f, 0.45f, -5.25f)); bulk.enabled = true; }
            if (glow) { glow.enabled = false; yield return Shot("r2_p1_no_glow", new Vector3(0.35f, -0.05f, -6.55f), new Vector3(0.0f, 0.45f, -5.25f)); glow.enabled = true; }
            yield return Shot("r2_p1_center", new Vector3(0.0f, -0.05f, -6.55f), new Vector3(0.0f, 0.45f, -5.25f));

            // Airlock base and targeted toggles.
            Vector3 ap = new Vector3(0f, -0.19f, 9.35f), al = new Vector3(0f, -0.15f, 7.45f);
            yield return Shot("r2b_airlock_base", ap, al);
            var grip = GameObject.Find("S5_Airlock_Grip");
            var rib = Find("Node_Rib_2");
            var citrus = GameObject.Find("Ambient_FloatingCitrus_Hab");
            report.AppendLine("GRIP " + (grip ? Fmt(grip.transform.position) : "null"));
            report.AppendLine("RIB " + (rib ? Fmt(rib.bounds.center) + " " + rib.bounds.size.ToString("F2") + " mat=" + Mat(rib) : "null"));
            report.AppendLine("CITRUS " + (citrus ? Fmt(citrus.transform.position) : "null"));
            if (grip) { grip.SetActive(false); yield return Shot("r2b_airlock_no_grip", ap, al); grip.SetActive(true); }
            if (rib) { rib.enabled = false; yield return Shot("r2b_airlock_no_rib2", ap, al); rib.enabled = true; }
            if (citrus) { citrus.SetActive(false); yield return Shot("r2b_airlock_no_citrus", ap, al); citrus.SetActive(true); }

            // Console base and targeted toggles.
            Vector3 cp = new Vector3(0f, -0.19f, 8.25f), cl = new Vector3(-1.22f, -0.45f, 7.55f);
            yield return Shot("r2b_console_base", cp, cl);
            if (grip) { grip.SetActive(false); yield return Shot("r2b_console_no_grip", cp, cl); grip.SetActive(true); }
            if (rib) { rib.enabled = false; yield return Shot("r2b_console_no_rib2", cp, cl); rib.enabled = true; }

            // P2: open window + bio probe done, DO NOT move/rotate the visual box.
            mission.StartFullPatrol();
            yield return .4f;
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            var rig = GameObject.Find("VR_Player_Rig")?.transform;
            if (rig) rig.position = new Vector3(0f, -1.55f, -6.70f);
            yield return null;
            cam.transform.rotation = Quaternion.LookRotation((new Vector3(0f, 0.10f, -8.20f) - cam.transform.position).normalized, Vector3.up);
            float t = 0f;
            while (!mission.WindowFullyOpen && t < 14f) { t += .15f; yield return .15f; }
            var ops = UnityEngine.Object.FindObjectOfType<StationOps>();
            var bio = ops ? ops.Find("BioLab") : null;
            if (bio != null) { bio.standby = true; if (bio.extra != null && !bio.extra.done) ops.HandleExtraActivated(bio, "round2b"); }
            var grow = GameObject.Find("VFX_BioGrowLight");
            if (grow) grow.SetActive(true);
            var box = FindVisualBox();
            report.AppendLine("BOX " + (box ? PathOf(box.transform) + " pos=" + Fmt(box.transform.position) + " rot=" + box.transform.eulerAngles.ToString("F1") : "null"));
            yield return .6f;
            yield return Shot("r2b_bio_open_plant", new Vector3(0.30f, -0.05f, -5.80f), new Vector3(box ? box.transform.position.x : 0.46f, 0.22f, box ? box.transform.position.z : -6.55f));
            yield return Shot("r2b_bio_open_plant_close", new Vector3(0.36f, -0.02f, -6.02f), new Vector3(0.46f, 0.22f, -6.52f));
            if (box) foreach (var r in box.GetComponentsInChildren<Renderer>(true)) report.AppendLine("BOX-R " + PathOf(r.transform) + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "-"));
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

        static string Mat(Renderer r) => r && r.sharedMaterial ? r.sharedMaterial.name : "-";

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

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            int guard = 0;
            while (t.parent != null && guard++ < 8) { t = t.parent; sb.Insert(0, t.name + "/"); }
            return sb.ToString();
        }
    }
}
