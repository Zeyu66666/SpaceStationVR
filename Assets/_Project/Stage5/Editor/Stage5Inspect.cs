using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using TMPro;

namespace SpaceStationVR.Stage5.EditorTools
{
    public static class Stage5Inspect
    {
        const string ScenePath = "Assets/_Project/Scenes/MainStation.unity";
        static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string OutDir => Path.Combine(Root, "Docs", "stage5", "evidence");

        [MenuItem("Tools/Stage5/Inspect Scene")]
        public static void DumpScene()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            sb.AppendLine("SCENE " + scene.name + " roots=" + scene.rootCount);
            int renderers = 0, lights = 0, canvases = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                Walk(root.transform, 0, sb, ref renderers, ref lights, ref canvases);
            }
            sb.AppendLine();
            sb.AppendLine($"TOTAL renderers={renderers} lights={lights} canvases={canvases}");
            File.WriteAllText(Path.Combine(OutDir, "scene_dump.txt"), sb.ToString());
            Debug.Log("[Stage5Inspect] dump written: " + Path.Combine(OutDir, "scene_dump.txt"));
        }

        static void Walk(Transform t, int depth, StringBuilder sb, ref int renderers, ref int lights, ref int canvases)
        {
            string indent = new string(' ', depth * 2);
            var comps = t.GetComponents<Component>();
            sb.Append(indent).Append(t.name);
            sb.Append("  local=").Append(t.localPosition.ToString("F3"));
            sb.Append(" world=").Append(t.position.ToString("F3"));
            sb.Append(" active=").Append(t.gameObject.activeSelf);
            sb.Append(" |");
            foreach (var c in comps)
            {
                if (c == null) { sb.Append(" [missing]"); continue; }
                if (c is Transform) continue;
                sb.Append(" ").Append(c.GetType().Name);
                if (c is MeshFilter mf && mf.sharedMesh != null)
                {
                    sb.Append("(v=").Append(mf.sharedMesh.vertexCount).Append(",t=").Append(mf.sharedMesh.triangles.Length / 3).Append(")");
                }
                else if (c is Renderer r)
                {
                    renderers++;
                    sb.Append("(mat=");
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (i > 0) sb.Append(",");
                        sb.Append(mats[i] != null ? mats[i].name : "null");
                    }
                    sb.Append(")");
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                        sb.Append("(v=").Append(smr.sharedMesh.vertexCount).Append(")");
                }
                else if (c is Light l)
                {
                    lights++;
                    sb.Append("(").Append(l.type).Append(" int=").Append(l.intensity.ToString("F2"))
                      .Append(" col=").Append(ColorUtility.ToHtmlStringRGB(l.color))
                      .Append(" range=").Append(l.range.ToString("F1"))
                      .Append(" shadows=").Append(l.shadows).Append(")");
                }
                else if (c is Canvas cv)
                {
                    canvases++;
                    sb.Append("(").Append(cv.renderMode).Append(" size=").Append(((RectTransform)t).sizeDelta)
                      .Append(" scale=").Append(t.lossyScale.ToString("F3")).Append(")");
                }
                else if (c is TMP_Text tmp)
                {
                    sb.Append("(\"").Append((tmp.text ?? "").Replace("\n", "\\n")).Append("\" size=").Append(tmp.fontSize).Append(")");
                }
                else if (c is AudioSource src)
                {
                    sb.Append("(clip=").Append(src.clip != null ? src.clip.name : "null").Append(" vol=").Append(src.volume).Append(" loop=").Append(src.loop).Append(")");
                }
            }
            sb.AppendLine();
            for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), depth + 1, sb, ref renderers, ref lights, ref canvases);
        }
    }
}
