using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA.EditorTools;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.PlayerFix
{
    [InitializeOnLoad]
    public static class P1MeshProbe
    {
        const string Armed = "[P1M] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static Camera cam;
        static P1MeshProbe() { EditorApplication.playModeStateChanged += OnPlay; }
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
            File.WriteAllText(Path.Combine(outDir, "p1mesh_report.txt"), report.ToString());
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

            // Remove the previous floating overlay quads for this test.
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>(true).ToArray())
                if (t.name.StartsWith("Cupola_SideView_")) UnityEngine.Object.Destroy(t.gameObject);
            yield return .3f;

            Vector3 pos = new Vector3(-1.05f, 0.18f, -6.90f);
            Vector3 look = new Vector3(-1.90f, 0.30f, -6.85f);
            yield return Shot("p1mesh_before", pos, look);

            var tex = BuildStarTexture();
            var mat = new Material(Shader.Find("Unlit/Texture"));
            mat.mainTexture = tex;

            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r) continue;
                if (r.name != "Cupola_SideGlass_R" && r.name != "Cupola_SideGlass_L") continue;
                var mf = r.GetComponent<MeshFilter>();
                var smr = r as SkinnedMeshRenderer;
                Mesh src = mf != null ? mf.sharedMesh : (smr != null ? smr.sharedMesh : null);
                if (src == null) { report.AppendLine("NO MESH " + r.name); continue; }
                var clone = UnityEngine.Object.Instantiate(src);
                clone.name = src.name + "_StarUV";
                MakeUVs(clone);
                if (mf != null) mf.mesh = clone;
                else if (smr != null) smr.sharedMesh = clone;
                var mats = r.sharedMaterials;
                var repl = new Material[mats.Length];
                for (int i = 0; i < repl.Length; i++) repl[i] = mat;
                r.sharedMaterials = repl;
                report.AppendLine("DIRECT " + r.name + " static=" + r.isPartOfStaticBatch + " subs=" + mats.Length + " verts=" + clone.vertexCount);
            }
            yield return .3f;
            yield return Shot("p1mesh_direct", pos, look);

            // Fallback: same-transform proxy renderer using the cloned mesh, original renderer disabled.
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r) continue;
                if (r.name != "Cupola_SideGlass_R" && r.name != "Cupola_SideGlass_L") continue;
                if (!r.isPartOfStaticBatch) continue;
                var mf = r.GetComponent<MeshFilter>();
                var smr = r as SkinnedMeshRenderer;
                Mesh src = mf != null ? mf.sharedMesh : (smr != null ? smr.sharedMesh : null);
                if (src == null) continue;
                var clone = UnityEngine.Object.Instantiate(src);
                clone.name = src.name + "_StarProxy";
                MakeUVs(clone);
                var go = new GameObject(r.name + "_StarProxy");
                go.transform.SetParent(r.transform.parent, false);
                go.transform.position = r.transform.position;
                go.transform.rotation = r.transform.rotation;
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = clone;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                r.enabled = false;
                report.AppendLine("PROXY " + r.name + " pos=" + r.transform.position.ToString("F2"));
            }
            yield return .3f;
            yield return Shot("p1mesh_proxy", pos, look);
            report.AppendLine("DONE");
        }

        static void MakeUVs(Mesh mesh)
        {
            var verts = mesh.vertices;
            var b = mesh.bounds;
            var axes = new[] { 0, 1, 2 }.OrderByDescending(i => b.size[i]).ToArray();
            int ua = axes[0], va = axes[1];
            float us = Mathf.Max(b.size[ua], 1e-5f), vs = Mathf.Max(b.size[va], 1e-5f);
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                float u = (verts[i][ua] - b.min[ua]) / us;
                float v = (verts[i][va] - b.min[va]) / vs;
                uvs[i] = new Vector2(u, v);
            }
            mesh.uv = uvs;
            mesh.RecalculateBounds();
        }

        static Texture2D BuildStarTexture()
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var cols = new Color32[size * size];
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(2, 4, 9, 255);
            var rnd = new System.Random(20261214);
            for (int i = 0; i < 520; i++)
            {
                int x = rnd.Next(size), y = rnd.Next(size);
                byte bb = (byte)(150 + rnd.Next(105));
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int px = (x + dx) % size, py = (y + dy) % size;
                        cols[py * size + px] = new Color32(bb, bb, (byte)Mathf.Min(255, bb + 20), 255);
                    }
            }
            tex.SetPixels32(cols);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            return tex;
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
