using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.EVA;
using SpaceStationVR.EVA.EditorTools;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class PlayerFixProbe
    {
        const string Armed = "[PFP] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;

        static PlayerFixProbe()
        {
            EditorApplication.playModeStateChanged += OnPlay;
        }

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
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Pump;
                return;
            }
            if (EditorApplication.timeSinceStartup - started > 180)
            {
                Finish(1);
                return;
            }
            if (waitGame > 0)
            {
                if (Time.time < waitGame) return;
                waitGame = -1;
            }
            try
            {
                var cur = stack.Count > 0 ? stack.Peek() : active;
                if (cur == null || !cur.MoveNext())
                {
                    if (stack.Count > 0) { stack.Pop(); return; }
                    active = null; Finish(0); return;
                }
                if (cur.Current is IEnumerator nested) { stack.Push(nested); return; }
                if (cur.Current is float f) waitGame = Time.time + f;
            }
            catch (Exception e)
            {
                report.AppendLine("EXCEPTION " + e);
                active = null;
                stack.Clear();
                Finish(1);
                return;
            }
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Pump;
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "probe_report.txt"), report.ToString());
            Debug.Log("[PFP] done code=" + code + "\n" + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static Camera cam;
        static Transform rig;

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.5f;
            cam = Camera.main;
            var rigGo = GameObject.Find("VR_Player_Rig");
            rig = rigGo ? rigGo.transform : null;
            report.AppendLine("CAM " + Fmt(cam.transform.position) + " rot=" + cam.transform.eulerAngles.ToString("F1")
                + " fov=" + cam.fieldOfView + " rig=" + (rig ? Fmt(rig.position) : "null"));
            var desktop = UnityEngine.Object.FindObjectOfType<EVADesktopPreviewController>();
            if (desktop) desktop.enabled = false;
            var mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            if (mission != null) { mission.StartMission(); yield return .3f; }

            var names = new[] {
                "Station_HoloTerminal","Panel_Welcome","Panel_HUD","Panel_Result",
                "Window_Shutter_Top","Window_Shutter_Bottom","Window_Glass_Pane","Window_AmbientRing",
                "Cupola_GrowHood","Cupola_Leaves","Cupola_Pot","Cupola_FramePlant","Cupola_Sill",
                "Prop_SpacePlantBox","PlantBox_BackPanel","BioLab_Incubator_Glass","BioLab_Plant",
                "EVA_Suit_Display","EVA_SuitRack","EVA_Helmet_Prop","EVA_AirlockConsole",
                "EVA_Btn_Depressurize","EVA_Btn_Repressurize","EVA_Btn_QuickEVA",
                "EVA_Airlock_Ladder","Airlock_ZenithEVA_Door","Airlock_ZenithEVA_Collar",
                "EVA_ChestDCM_FP","EVA_JetpackSwitch_Mount","EVA_FP_Glove_L","EVA_FP_Glove_R",
                "EVA_HelmetHUD_Canvas","EVA_WristHUD_Canvas",
                "Ambient_CalibCube_NodeHub","Ambient_Strap_NodeHub",
                "S5_Cupola_FramePlant","S5_Cupola_Leaves","S5_Airlock_Threshold","S5_Airlock_Grip"
            };
            foreach (var n in names)
            {
                var all = UnityEngine.Object.FindObjectsOfType<Transform>(true).Where(t => t.name == n).ToList();
                if (all.Count == 0) { report.AppendLine("NODE " + n + " MISSING"); continue; }
                foreach (var t in all)
                {
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    string bb = rs.Length == 0 ? "no-renderer" : BoundsStr(rs);
                    string mats = string.Join(",", rs.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct().ToArray());
                    report.AppendLine("NODE " + PathOf(t) + " active=" + t.gameObject.activeInHierarchy + " " + bb + " mats=" + mats);
                }
            }
            yield return null;
            var plantBox = GameObject.Find("Prop_SpacePlantBox");
            if (plantBox != null)
            {
                foreach (var rr in plantBox.GetComponentsInChildren<Renderer>(true))
                    report.AppendLine("PLANTBOX " + PathOf(rr.transform) + " c=" + Fmt(rr.bounds.center)
                        + " s=" + rr.bounds.size.ToString("F2") + " mat=" + (rr.sharedMaterial ? rr.sharedMaterial.name : "null"));
            }
            var chestRoot = GameObject.Find("EVA_FP_ChestDCM_Root");
            if (chestRoot != null)
                report.AppendLine("CHESTROOT pos=" + Fmt(chestRoot.transform.position) + " scale=" + chestRoot.transform.lossyScale.ToString("F2"));
            LogNear(cam.transform.position, 4.5f, "AIRLOCK/NEAR-CAM");

            // candidate views
            yield return ShotAt("a1_spawn", new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0.0f, 4.0f));
            yield return ShotAt("a2_cupola", new Vector3(0f, -0.05f, -6.15f), new Vector3(0f, 0.15f, -8.2f));
            yield return ShotAt("a3_bio", new Vector3(0.30f, -0.05f, -5.85f), new Vector3(0.45f, -0.30f, -6.72f));
            foreach (var sp in new[] { new Vector2(.44f, .75f), new Vector2(.52f, .78f), new Vector2(.60f, .82f), new Vector2(.40f, .55f) })
            {
                var ray = cam.ViewportPointToRay(new Vector3(sp.x, sp.y, 0f));
                var hits = Physics.RaycastAll(ray, 5f, ~(1 << 2)).OrderBy(h => h.distance).Take(4).ToArray();
                report.AppendLine("BIO-RAY " + sp.ToString("F2"));
                var rray = cam.ViewportPointToRay(new Vector3(sp.x, sp.y, 0f));
                foreach (var rr in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                {
                    if (!rr.enabled || !rr.gameObject.activeInHierarchy) continue;
                    if (!rr.bounds.IntersectRay(rray, out float rd)) continue;
                    if (rd > 3f) continue;
                    report.AppendLine("  rend " + rd.ToString("F2") + " " + PathOf(rr.transform) + " mat=" + (rr.sharedMaterial ? rr.sharedMaterial.name : "-"));
                }
                foreach (var h in hits) report.AppendLine("  hit " + h.distance.ToString("F2") + " " + PathOf(h.collider.transform));
            }
            yield return ShotAt("a4_airlock_back", new Vector3(0f, -0.05f, 9.35f), new Vector3(0f, -0.15f, 7.45f));
            yield return ShotAt("a5_airlock_console", new Vector3(0.2f, -0.05f, 8.7f), new Vector3(-1.15f, -0.5f, 7.45f));
            yield return ShotAt("a6_suit", new Vector3(0f, -0.05f, 8.8f), new Vector3(1.15f, -0.35f, 7.5f));
            yield return ShotAt("a7_node_open", new Vector3(0f, -0.05f, 9.2f), new Vector3(0f, -0.1f, 11.0f));
            yield return ShotAt("a8_hall", new Vector3(0f, 0.0f, 4.5f), new Vector3(0f, 0.0f, 0f));
            var suitC = UnityEngine.Object.FindObjectOfType<EVASuitController>();
            if (suitC != null) { suitC.EquipAllImmediate(); yield return .4f; report.AppendLine("SUIT worn=" + suitC.IsSuitWorn + " helmet=" + suitC.IsHelmetOn); }
            yield return ShotAt("a9_chest_down", new Vector3(0f, -0.19f, 8.8f), new Vector3(0f, -1.1f, 8.25f));
            yield return ShotAt("a10_chest_fwd", new Vector3(0f, -0.19f, 8.8f), new Vector3(0f, -0.19f, 7.0f));
            // raycast identification at the player's airlock viewpoint
            cam.transform.SetPositionAndRotation(new Vector3(0f, -0.05f, 9.35f), Quaternion.LookRotation(new Vector3(0f, -0.15f, 7.45f) - new Vector3(0f, -0.05f, 9.35f), Vector3.up));
            yield return null;
            foreach (var sp in new[] { new Vector2(.18f, .82f), new Vector2(.82f, .82f), new Vector2(.5f, .55f), new Vector2(.7f, .5f) })
            {
                var ray = cam.ScreenPointToRay(new Vector3(sp.x * Screen.width, sp.y * Screen.height, 0f));
                var hits = Physics.RaycastAll(ray, 6f, ~(1 << 2)).OrderBy(h => h.distance).Take(4).ToArray();
                report.AppendLine("RAY " + sp.ToString("F2"));
                foreach (var h in hits) report.AppendLine("  hit " + h.distance.ToString("F2") + " " + PathOf(h.collider.transform) + " mat=" + (h.collider.GetComponent<Renderer>() ? h.collider.GetComponent<Renderer>().sharedMaterial.name : "-"));
            }

            report.AppendLine("DONE");
            yield return null;
        }

        static IEnumerator ShotAt(string name, Vector3 pos, Vector3 look)
        {
            if (!cam) yield break;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((look - pos).normalized, Vector3.up));
            yield return null;
            yield return null;
            Capture(name);
            report.AppendLine("SHOT " + name + " cam=" + Fmt(pos) + " look=" + Fmt(look));
            LogNear(pos, 4.0f, name);
        }

        static void Capture(string name)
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

        static void LogNear(Vector3 p, float radius, string tag)
        {
            report.AppendLine("--- NEAR " + tag + " r=" + radius + " ---");
            var rows = new List<(float d, string s)>();
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                float d = Vector3.Distance(p, b.center);
                if (d > radius) continue;
                string mats = string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name).Distinct().ToArray());
                rows.Add((d, PathOf(r.transform) + " c=" + Fmt(b.center) + " s=" + b.size.ToString("F2") + " mat=" + mats));
            }
            foreach (var row in rows.OrderBy(x => x.d).Take(80))
                report.AppendLine("  d=" + row.d.ToString("F2") + " " + row.s);
        }

        static string BoundsStr(Renderer[] rs)
        {
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return "c=" + Fmt(b.center) + " s=" + b.size.ToString("F2");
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






