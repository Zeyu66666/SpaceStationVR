using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 把三个特效 Prefab 渲染成 PNG 预览图，方便在没有 Pico 真机时先目视检查材质/粒子是否正常
    /// （尤其能提前发现“紫红材质 / 黑块 / 贴图丢失”这类 URP Shader 问题）。
    /// 输出目录：Docs/Screenshots/
    /// </summary>
    public static class VfxPreviewRenderer
    {
        const int Width = 720;
        const int Height = 720;
        const string ScenePath = "Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity";

        static readonly string[] Prefabs =
        {
            "Assets/_Project/VFX_Audio/Prefabs/VFX_PowerSparks.prefab",
            "Assets/_Project/VFX_Audio/Prefabs/VFX_OxygenBubbles.prefab",
            "Assets/_Project/VFX_Audio/Prefabs/VFX_BioGrowLight.prefab",
        };

        static string OutDir =>
            Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Docs", "Screenshots");

        [MenuItem("Tools/Member D/④ 渲染特效预览图（PNG）", false, 4)]
        public static void RenderAll()
        {
            Directory.CreateDirectory(OutDir);

            foreach (var prefabPath in Prefabs)
            {
                string name = Path.GetFileNameWithoutExtension(prefabPath);
                string pngPath = Path.Combine(OutDir, "Preview_" + name + ".png");
                try
                {
                    if (RenderEffect(prefabPath, pngPath)) Debug.Log($"[VfxPreviewRenderer] 已输出：{pngPath}");
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"[VfxPreviewRenderer] 渲染 {name} 失败：{e}");
                }
            }

            RenderSceneOverview();
        }

        public static void RenderAllBatch()
        {
            RenderAll();
            EditorApplication.Exit(0);
        }

        [MenuItem("Tools/Member D/⑤ 渲染 TestScene_D 全景图", false, 5)]
        public static void RenderSceneOverview()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogWarning("[VfxPreviewRenderer] 还没有 TestScene_D，跳过全景图。");
                return;
            }

            Directory.CreateDirectory(OutDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var cam = Object.FindObjectOfType<Camera>();
            if (cam == null)
            {
                Debug.LogWarning("[VfxPreviewRenderer] TestScene_D 里找不到相机，跳过全景图。");
                return;
            }

            // 代表“全部修好之后”的状态：激活所有特效并推进粒子时间
            foreach (var ctl in Object.FindObjectsOfType<VfxStateController>())
            {
                ctl.Activate();
            }

            foreach (var ps in Object.FindObjectsOfType<ParticleSystem>())
            {
                ps.Simulate(2.2f, true, true);
            }

            string pngPath = Path.Combine(OutDir, "TestScene_D_Overview.png");
            RenderCamera(cam, 1280, 720, pngPath);
            Debug.Log($"[VfxPreviewRenderer] 已输出场景全景图：{pngPath}");
        }

        static bool RenderEffect(string prefabPath, string pngPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[VfxPreviewRenderer] 找不到 Prefab：{prefabPath}");
                return false;
            }

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);

            // 让粒子先跑一会儿，出画面时才有东西
            foreach (var ps in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Play(true);
                ps.Simulate(1.6f, true, true);
            }

            var camGo = new GameObject("PreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.012f, 0.02f);
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 50f;
            cam.transform.position = new Vector3(0f, 0.08f, -1.0f);
            cam.transform.LookAt(new Vector3(0f, 0.08f, 0f));
            camGo.AddComponent<UniversalAdditionalCameraData>();

            RenderCamera(cam, Width, Height, pngPath);
            return true;
        }

        static void RenderCamera(Camera cam, int width, int height, string pngPath)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();

            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            File.WriteAllBytes(pngPath, tex.EncodeToPNG());

            cam.targetTexture = null;
            RenderTexture.active = prevActive;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
