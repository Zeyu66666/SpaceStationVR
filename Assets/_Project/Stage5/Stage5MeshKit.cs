using System.Collections.Generic;
using SpaceStationVR.Dawn;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.Stage5
{
    internal sealed class Stage5Mesh
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> triangles = new List<int>();

        static readonly Vector3[] CubeNormals =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };

        public int VertexCount => vertices.Count;
        public int TriangleCount => triangles.Count / 3;

        public void Box(Vector3 center, Quaternion rotation, Vector3 size, Rect uv)
        {
            Matrix4x4 trs = Matrix4x4.TRS(center, rotation, Vector3.one);
            Vector3 half = size * .5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = CubeNormals[f];
                Vector3 a, b, c, d;
                switch (f)
                {
                    case 0: a = new Vector3(half.x, -half.y, -half.z); b = new Vector3(half.x, half.y, -half.z); c = new Vector3(half.x, half.y, half.z); d = new Vector3(half.x, -half.y, half.z); break;
                    case 1: a = new Vector3(-half.x, half.y, -half.z); b = new Vector3(-half.x, -half.y, -half.z); c = new Vector3(-half.x, -half.y, half.z); d = new Vector3(-half.x, half.y, half.z); break;
                    case 2: a = new Vector3(-half.x, half.y, -half.z); b = new Vector3(half.x, half.y, -half.z); c = new Vector3(half.x, half.y, half.z); d = new Vector3(-half.x, half.y, half.z); break;
                    case 3: a = new Vector3(-half.x, -half.y, half.z); b = new Vector3(half.x, -half.y, half.z); c = new Vector3(half.x, -half.y, -half.z); d = new Vector3(-half.x, -half.y, -half.z); break;
                    case 4: a = new Vector3(-half.x, -half.y, half.z); b = new Vector3(-half.x, half.y, half.z); c = new Vector3(half.x, half.y, half.z); d = new Vector3(half.x, -half.y, half.z); break;
                    default: a = new Vector3(half.x, -half.y, -half.z); b = new Vector3(half.x, half.y, -half.z); c = new Vector3(-half.x, half.y, -half.z); d = new Vector3(-half.x, -half.y, -half.z); break;
                }
                Vector3 wn = rotation * n;
                int i0 = Add(trs.MultiplyPoint3x4(a), wn, Uv(uv, 0, 0));
                int i1 = Add(trs.MultiplyPoint3x4(b), wn, Uv(uv, 0, 1));
                int i2 = Add(trs.MultiplyPoint3x4(c), wn, Uv(uv, 1, 1));
                int i3 = Add(trs.MultiplyPoint3x4(d), wn, Uv(uv, 1, 0));
                triangles.Add(i0); triangles.Add(i1); triangles.Add(i2);
                triangles.Add(i0); triangles.Add(i2); triangles.Add(i3);
            }
        }

        public void Cylinder(Vector3 from, Vector3 to, float radius, int sides, bool caps = true, Rect uv = default)
        {
            if (uv.width == 0f) uv = new Rect(0, 0, 1, 1);
            Vector3 axis = (to - from).normalized;
            Vector3 up = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > .95f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(axis, up).normalized;
            up = Vector3.Cross(right, axis).normalized;
            int baseIndex = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float t = i / (float)sides;
                float ang = t * Mathf.PI * 2f;
                Vector3 dir = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                Add(from + dir * radius, dir, Uv(uv, t, 0));
                Add(to + dir * radius, dir, Uv(uv, t, 1));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = baseIndex + i * 2;
                int b = a + 2;
                AddTri(a, b, a + 1);
                AddTri(b, b + 1, a + 1);
            }
            if (caps)
            {
                Cap(from, -axis, right, up, radius, sides, uv);
                Cap(to, axis, right, up, radius, sides, uv);
            }
        }

        void Cap(Vector3 center, Vector3 normal, Vector3 right, Vector3 up, float radius, int sides, Rect uv)
        {
            int c = Add(center, normal, new Vector2(uv.center.x, uv.center.y));
            int first = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i / (float)sides * Mathf.PI * 2f;
                Vector3 dir = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                Add(center + dir * radius, normal, Uv(uv, .5f + .5f * Mathf.Cos(ang), .5f + .5f * Mathf.Sin(ang)));
            }
            for (int i = 0; i < sides; i++)
            {
                if (normal == -Vector3.forward || normal.x + normal.y + normal.z < 0f)
                    AddTri(c, first + i + 1, first + i);
                else
                    AddTri(c, first + i, first + i + 1);
            }
        }

        public void Tube(IReadOnlyList<Vector3> points, float radius, int sides = 7, bool caps = true)
        {
            if (points == null || points.Count < 2) return;
            for (int s = 0; s < points.Count - 1; s++)
            {
                Vector3 a = points[s];
                Vector3 b = points[s + 1];
                Vector3 axis = (b - a).normalized;
                Vector3 up = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > .95f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(axis, up).normalized;
                up = Vector3.Cross(right, axis).normalized;
                int bi = vertices.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float ang = i / (float)sides * Mathf.PI * 2f;
                    Vector3 d = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                    Add(a + d * radius, d, new Vector2(i / (float)sides, 0));
                    Add(b + d * radius, d, new Vector2(i / (float)sides, 1));
                }
                for (int i = 0; i < sides; i++)
                {
                    int p = bi + i * 2;
                    AddTri(p, p + 2, p + 1);
                    AddTri(p + 2, p + 3, p + 1);
                }
            }
            if (caps)
            {
                Vector3 a0 = points[0], a1 = points[1];
                Vector3 b0 = points[points.Count - 1], b1 = points[points.Count - 2];
                CylinderCapDisk(a0, (a0 - a1).normalized, radius, sides);
                CylinderCapDisk(b0, (b0 - b1).normalized, radius, sides);
            }
        }

        void CylinderCapDisk(Vector3 center, Vector3 normal, float radius, int sides)
        {
            Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > .95f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(normal, up).normalized;
            up = Vector3.Cross(right, normal).normalized;
            Cap(center, normal, right, up, radius, sides, new Rect(0, 0, 1, 1));
        }

        public void Quad(Vector3 center, Quaternion rotation, Vector2 size, Rect uv)
        {
            Vector3 halfR = rotation * new Vector3(size.x * .5f, 0, 0);
            Vector3 halfU = rotation * new Vector3(0, size.y * .5f, 0);
            Vector3 n = rotation * Vector3.forward;
            int a = Add(center - halfR - halfU, n, Uv(uv, 0, 0));
            int b = Add(center - halfR + halfU, n, Uv(uv, 0, 1));
            int c = Add(center + halfR + halfU, n, Uv(uv, 1, 1));
            int d = Add(center + halfR - halfU, n, Uv(uv, 1, 0));
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        public void ToLocal(Matrix4x4 worldToLocal)
        {
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] = worldToLocal.MultiplyPoint3x4(vertices[i]);
                normals[i] = worldToLocal.MultiplyVector(normals[i]).normalized;
            }
        }

        public GameObject Build(string name, Material material, Transform parent, bool shadows = true, bool receive = true)
        {
            if (vertices.Count == 0) return null;
            var mesh = new Mesh { name = "S5_" + name };
            if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("S5_" + name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receive;
            return go;
        }

        int Add(Vector3 v, Vector3 n, Vector2 uv)
        {
            vertices.Add(v);
            normals.Add(n.normalized);
            uvs.Add(uv);
            return vertices.Count - 1;
        }

        void AddTri(int a, int b, int c)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }

        static Vector2 Uv(Rect r, float u, float v) => new Vector2(r.x + r.width * u, r.y + r.height * v);
    }

    internal static class Stage5Kit
    {
        public static Transform Root(string name)
        {
            var go = new GameObject(name);
            return go.transform;
        }

        public static void Plaque(Transform parent, string text, Vector3 position, Quaternion rotation,
            float width, float height, int fontSize, Color color, bool alignLeft = false)
        {
            var canvas = DawnFonts.WorldCanvas(parent, position, rotation * Quaternion.Euler(0f, 180f, 0f), width * 1000f, height * 1000f);
            canvas.name = "S5_Label_" + text.Replace("\n", "_");
            canvas.transform.localScale = Vector3.one * .001f;
            var label = DawnFonts.Label(canvas.transform, "Text", width * 1000f - 16f, height * 1000f - 8f, fontSize);
            label.text = text;
            label.color = color;
            label.alignment = alignLeft ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.margin = new Vector4(8f, 0f, 8f, 0f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(width * 1000f - 16f, height * 1000f - 8f);
            label.raycastTarget = false;
        }

        public static void Screw(Stage5Mesh mesh, Vector3 center, Quaternion rot, float radius = .006f)
        {
            mesh.Cylinder(center - rot * Vector3.forward * .0025f, center + rot * Vector3.forward * .0025f, radius, 8);
        }

        public static void Cable(Stage5Mesh mesh, Vector3 a, Vector3 b, float sag, float radius)
        {
            var pts = new List<Vector3>();
            Vector3 mid = (a + b) * .5f + Vector3.down * sag;
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                Vector3 p = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * mid + t * t * b;
                pts.Add(p);
            }
            mesh.Tube(pts, radius, 6);
        }

        public static Bounds Bounds(Transform t)
        {
            var r = t ? t.GetComponentInChildren<Renderer>() : null;
            return r ? r.bounds : new Bounds(t ? t.position : Vector3.zero, Vector3.one * .1f);
        }

        public static Vector3 FrontCenter(Bounds b, Vector3 faceNormal)
        {
            Vector3 c = b.center;
            Vector3 ext = b.extents;
            if (Mathf.Abs(faceNormal.x) > .5f) c.x += Mathf.Sign(faceNormal.x) * ext.x;
            else if (Mathf.Abs(faceNormal.y) > .5f) c.y += Mathf.Sign(faceNormal.y) * ext.y;
            else c.z += Mathf.Sign(faceNormal.z) * ext.z;
            return c;
        }
    }
}
