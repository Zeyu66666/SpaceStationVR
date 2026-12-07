using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 在真实舱体的 TestScene_D 里，从三个机位渲染预览图，用于验收「特效是否融进舱内美术」。
    /// 输出 Docs/Screenshots/Real_*.png
    /// </summary>
    public static class RealScenePreviewRenderer
    {
        const string ScenePath = "Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity";

        struct Shot
        {
            public string file;
            public Vector3 position;
            public Vector3 lookAt;
            public float fov;
            public bool sparksOn;
            public bool bubblesOn;
            public bool growOn;
        }

        static string OutDir => Path.Combine(
            Directory.GetParent(Application.dataPath)!.FullName, "Docs", "Screenshots");

        static readonly Shot[] Shots =
        {
            // 舱窗 + 地球 + 全部修好后的状态
            new Shot { file = "Real_01_Cupola_Earth", position = new Vector3(0f, 0.30f, -4.40f), lookAt = new Vector3(0f, 0.10f, -9.0f), fov = 70f, sparksOn = false, bubblesOn = true, growOn = true },
            // 能源柜特写（故障态：火花喷发）
            new Shot { file = "Real_02_Power_Sparks", position = new Vector3(0.70f, 0.05f, 0.60f), lookAt = new Vector3(1.70f, -0.30f, 0.60f), fov = 55f, sparksOn = true, bubblesOn = false, growOn = false },
            // 生保制氧管特写（气泡）—— 退远一点，能看清整根玻璃管
            new Shot { file = "Real_03_LifeSupport_Bubbles", position = new Vector3(-0.15f, 0.15f, -1.45f), lookAt = new Vector3(-1.38f, -0.35f, -2.91f), fov = 62f, sparksOn = false, bubblesOn = true, growOn = false },
            // 实验舱植物补光 —— 退到实验舱外沿，能看到补光光池与幼苗
            new Shot { file = "Real_04_BioLab_Grow", position = new Vector3(0.45f, 0.20f, -5.15f), lookAt = new Vector3(-0.35f, -0.60f, -6.85f), fov = 62f, sparksOn = false, bubblesOn = false, growOn = true },
        };

        [MenuItem("Tools/Member D/⑨ 渲染真实舱体特效预览", false, 9)]
        public static void RenderAll()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("[RealScenePreviewRenderer] 没有 TestScene_D，请先执行 ⑧");
                return;
            }

            Directory.CreateDirectory(OutDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var cam = Object.FindObjectOfType<Camera>();
            if (cam == null)
            {
                Debug.LogError("[RealScenePreviewRenderer] 场景里没有相机");
                return;
            }

            foreach (var shot in Shots)
            {
                cam.transform.position = shot.position;
                cam.transform.rotation = Quaternion.LookRotation((shot.lookAt - shot.position).normalized);
                cam.fieldOfView = shot.fov;
                cam.clearFlags = CameraClearFlags.Skybox;

                SetEffects(shot);

                // 让粒子推进一会儿，画面里才有东西
                foreach (var ps in Object.FindObjectsOfType<ParticleSystem>())
                {
                    if (ps.isPlaying)
                    {
                        ps.Simulate(1.4f, true, true);
                    }
                }

                string path = Path.Combine(OutDir, shot.file + ".png");
                RenderCamera(cam, 1280, 720, path);
                Debug.Log("[RealScenePreviewRenderer] 已输出 " + path);
            }
        }

        public static void RenderAllBatch()
        {
            RenderAll();
            EditorApplication.Exit(0);
        }

        static void SetEffects(Shot shot)
        {
            foreach (var ctl in Object.FindObjectsOfType<VfxStateController>())
            {
                string n = ctl.gameObject.name;
                bool on = false;

                if (n.Contains("Sparks")) on = shot.sparksOn;
                else if (n.Contains("Bubbles")) on = shot.bubblesOn;
                else if (n.Contains("Grow")) on = shot.growOn;

                if (on) ctl.Activate();
                else ctl.Deactivate();
            }
        }

        static void RenderCamera(Camera cam, int width, int height, string pngPath)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();

            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());

            cam.targetTexture = null;
            RenderTexture.active = prev;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}