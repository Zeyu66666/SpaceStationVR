using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>快速体检：统计 TestScene_D 里的渲染器数量与包围盒范围，判断模型是否真的进场景、朝向是否正确。</summary>
    public static class TestSceneProbe
    {
        const string ScenePath = "Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity";

        [MenuItem("Tools/Member D/⑩ 体检 TestScene_D", false, 10)]
        public static void Probe()
        {
            var sb = new StringBuilder();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var rs = Object.FindObjectsOfType<Renderer>();
            sb.AppendLine("Renderer 数量: " + rs.Length);

            Bounds total = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            int shown = 0;

            foreach (var r in rs)
            {
                if (r == null) continue;
                var b = r.bounds;
                if (first) { total = b; first = false; } else total.Encapsulate(b);

                if (shown++ < 12)
                {
                    string path = r.name;
                    var t = r.transform;
                    var stack = new System.Collections.Generic.Stack<string>();
                    while (t != null) { stack.Push(t.name); t = t.parent; }
                    sb.AppendLine($"  {string.Join("/", stack)}  center={b.center} size={b.size} mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "-")}");
                }
            }

            if (!first) sb.AppendLine($"总包围盒 center={total.center} size={total.size}");

            var cam = Object.FindObjectOfType<Camera>();
            if (cam != null) sb.AppendLine($"相机 pos={cam.transform.position} fwd={cam.transform.forward}");

            foreach (var l in Object.FindObjectsOfType<Light>())
            {
                sb.AppendLine($"灯 {l.name} type={l.type} pos={l.transform.position} intensity={l.intensity} range={l.range}");
            }

            File.WriteAllText("Docs/_testscene_probe.txt", sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[TestSceneProbe]\n" + sb);
        }

        public static void ProbeBatch()
        {
            Probe();
            EditorApplication.Exit(0);
        }
    }
}