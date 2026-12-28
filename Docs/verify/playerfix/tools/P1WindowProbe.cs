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
    public static class P1WindowProbe
    {
        const string Armed = "[P1W] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;

        static P1WindowProbe() { EditorApplication.playModeStateChanged += OnPlay; }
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
            File.WriteAllText(Path.Combine(outDir, "p1window_report.txt"), report.ToString());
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

            Renderer sideR = null, sideL = null, front = null;
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r) continue;
                if (r.name == "Cupola_SideGlass_R") sideR = r;
                else if (r.name == "Cupola_SideGlass_L") sideL = r;
                else if (r.name == "Window_Glass_Pane") front = r;
            }
            Vector3 pos = new Vector3(-1.05f, 0.18f, -6.90f);
            Vector3 look = new Vector3(-1.90f, 0.30f, -6.85f);
            Vector3 wide = new Vector3(-0.95f, 0.22f, -6.98f);
            Vector3 wideLook = new Vector3(-1.85f, 0.30f, -6.90f);
            yield return Shot("p1w_before", pos, look);

            // Stars texture (512, black with points) for the side window view.
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var cols = new Color32[size * size];
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(3, 5, 10, 255);
            var rnd = new System.Random(20261214);
            for (int i = 0; i < 420; i++)
            {
                int x = rnd.Next(size), y = rnd.Next(size);
                byte b = (byte)(140 + rnd.Next(115));
                cols[y * size + x] = new Color32(b, b, (byte)Mathf.Min(255, b + 20), 255);
            }
            tex.SetPixels32(cols); tex.Apply();
            var starMat = new Material(Shader.Find("Sprites/Default"));
            starMat.mainTexture = tex;
            starMat.color = Color.white;

            Material glass = front != null ? front.sharedMaterial : null;
            if (sideR && glass) sideR.sharedMaterial = glass;
            if (sideL && glass) sideL.sharedMaterial = glass;

            CreateQuad("Cupola_SideStar_R", new Vector3(-2.90f, 0.32f, -6.80f), Quaternion.Euler(0, 90, 0), starMat);
            CreateQuad("Cupola_SideStar_L", new Vector3(2.90f, 0.32f, -6.80f), Quaternion.Euler(0, -90, 0), starMat);
            yield return .3f;
            yield return Shot("p1w_after", pos, look);
            yield return Shot("p1w_after_wide", wide, wideLook);
            report.AppendLine("DONE");
        }

        static void CreateQuad(string name, Vector3 pos, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            var col = go.GetComponent<Collider>(); if (col) UnityEngine.Object.Destroy(col);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = new Vector3(4.0f, 3.0f, 1f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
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
    }
}
