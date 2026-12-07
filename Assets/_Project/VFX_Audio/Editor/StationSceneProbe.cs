using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 场景探针：把 MainStation.unity 的完整层级、世界坐标与包围盒导出成文本，
    /// 供成员 D 精确摆放特效与音效（不再靠占位方块猜位置）。
    /// 输出：Docs/_station_hierarchy.txt
    /// </summary>
    public static class StationSceneProbe
    {
        const string MainScene = "Assets/_Project/Scenes/MainStation.unity";
        const string OutPath = "Docs/_station_hierarchy.txt";

        [MenuItem("Tools/Member D/⑥ 导出 MainStation 层级与包围盒", false, 6)]
        public static void Probe()
        {
            var sb = new StringBuilder();

            if (!File.Exists(MainScene))
            {
                Debug.LogError("[StationSceneProbe] 找不到 " + MainScene);
                return;
            }

            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);

            sb.AppendLine("# MainStation.unity 层级导出");
            sb.AppendLine("## 渲染器包围盒（世界空间）");
            sb.AppendLine();

            var renderers = Object.FindObjectsOfType<Renderer>();
            sb.AppendLine("| 路径 | 中心 | 尺寸 | 材质 |");
            sb.AppendLine("| --- | --- | --- | --- |");
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var b = r.bounds;
                string mat = r.sharedMaterial != null ? r.sharedMaterial.name : "-";
                sb.AppendLine($"| {PathOf(r.transform)} | ({b.center.x:F2}, {b.center.y:F2}, {b.center.z:F2}) | ({b.size.x:F2}, {b.size.y:F2}, {b.size.z:F2}) | {mat} |");
            }

            sb.AppendLine();
            sb.AppendLine("## 全部 Transform 路径");
            sb.AppendLine();
            var roots = new List<Transform>();
            foreach (var t in Object.FindObjectsOfType<Transform>())
            {
                if (t.parent == null) roots.Add(t);
            }

            foreach (var root in roots) Dump(root, 0, sb);

            sb.AppendLine();
            sb.AppendLine("## 关键字命中（候选挂点）");
            sb.AppendLine();
            string[] keys = { "power", "life", "o2", "oxygen", "bio", "plant", "seed", "earth", "window", "shutter", "solar", "cabinet", "tube", "rack", "cupola", "hatch", "airlock" };
            foreach (var r in renderers)
            {
                if (r == null) continue;
                string path = PathOf(r.transform);
                string lower = path.ToLowerInvariant();
                foreach (var k in keys)
                {
                    if (lower.Contains(k))
                    {
                        var b = r.bounds;
                        sb.AppendLine($"[{k}] {path}  center=({b.center.x:F2}, {b.center.y:F2}, {b.center.z:F2})  size=({b.size.x:F2}, {b.size.y:F2}, {b.size.z:F2})");
                        break;
                    }
                }
            }

            Directory.CreateDirectory("Docs");
            File.WriteAllText(OutPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[StationSceneProbe] 层级已导出到 " + OutPath);
        }

        public static void ProbeBatch()
        {
            Probe();
            EditorApplication.Exit(0);
        }

        static void Dump(Transform t, int depth, StringBuilder sb)
        {
            var p = t.position;
            sb.AppendLine($"{new string(' ', depth * 2)}{t.name}  pos=({p.x:F2}, {p.y:F2}, {p.z:F2})  active={t.gameObject.activeSelf}");
            for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1, sb);
        }

        static string PathOf(Transform t)
        {
            var stack = new Stack<string>();
            var cur = t;
            while (cur != null)
            {
                stack.Push(cur.name);
                cur = cur.parent;
            }

            return string.Join("/", stack);
        }
    }
}