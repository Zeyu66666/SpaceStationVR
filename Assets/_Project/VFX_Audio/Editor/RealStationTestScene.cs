using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 用**真实舱体模型**搭建 TestScene_D：从 MainStation.unity 复制光照/相机/环境设置，
    /// 实例化 SpaceStation_Interior.fbx，再把三个特效按真实部件坐标摆进去。
    /// 所有坐标来自 StationSceneProbe 导出的 MainStation 层级（见 Docs/_station_hierarchy.txt）。
    /// </summary>
    public static class RealStationTestScene
    {
        const string MainScene = "Assets/_Project/Scenes/MainStation.unity";
        const string InteriorPrefab = "Assets/_Project/Art_Blender/Models/SpaceStation_Interior.fbx";
        const string ScenePath = "Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity";

        const string PrefabSparks = "Assets/_Project/VFX_Audio/Prefabs/VFX_PowerSparks.prefab";
        const string PrefabBubbles = "Assets/_Project/VFX_Audio/Prefabs/VFX_OxygenBubbles.prefab";
        const string PrefabGrow = "Assets/_Project/VFX_Audio/Prefabs/VFX_BioGrowLight.prefab";
        const string PrefabAudio = "Assets/_Project/VFX_Audio/Prefabs/StationAudioManager.prefab";

        // ---- 真实部件世界坐标（取自 MainStation 层级导出） ----
        static readonly Vector3 PowerSocketAnchor = new Vector3(1.72f, -0.40f, 0.60f);   // Power_Socket_Frame
        static readonly Vector3 PowerCabinetFace = new Vector3(1.44f, 0.49f, 0.35f);     // Power_Cabinet_Status
        static readonly Vector3 O2TubeBase = new Vector3(-1.38f, -0.80f, -2.91f);        // LifeSupport_Tube_Base
        static readonly Vector3 BioVialAnchor = new Vector3(-0.60f, -0.73f, -6.60f);     // BioLab 台面
        static readonly Vector3 EarthPos = new Vector3(0f, -4.35f, -23.00f);             // Exterior_Earth

        [MenuItem("Tools/Member D/⑧ 用真实舱体重建 TestScene_D", false, 8)]
        public static void Build()
        {
            // 批处理（-executeMethod）下没有对话框，直接重建
            if (!Application.isBatchMode &&
                File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("重建 TestScene_D",
                    "将用真实舱体模型重新生成该场景（旧的人工接线会丢失）。继续？", "重建", "取消"))
            {
                return;
            }

            // 1. 先读 MainStation 的光照 / 相机 / 环境（只读，不修改它）
            var snapshot = CaptureLightingSnapshot(MainScene);

            // 2. 新建空场景
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ApplyEnvironment(snapshot);

            // 3. 实例化真实舱体（沿用主场景里的真实旋转，否则 FBX 自带的 +90° 会让舱体躺倒）
            var interior = InstantiateModel(snapshot);
            if (interior == null) return;

            // 4. 特效按真实坐标摆放
            var sparks = PlacePrefab(PrefabSparks, "VFX_PowerSparks", PowerSocketAnchor);
            var bubbles = PlacePrefab(PrefabBubbles, "VFX_OxygenBubbles", O2TubeBase);
            var grow = PlacePrefab(PrefabGrow, "VFX_BioGrowLight", BioVialAnchor);

            // 气泡朝上、贴合玻璃管（管高约 0.9m，直径约 0.24m）
            if (bubbles != null) FitBubblesToTube(bubbles);
            // 生长补光朝下照在实验台
            if (grow != null) grow.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            // 火花贴着电源插座口
            if (sparks != null) sparks.transform.rotation = Quaternion.identity;

            // 5. 音效 / 性能 / 测试驱动
            var audioPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabAudio);
            var audio = audioPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(audioPrefab)
                : null;

            var driverGo = new GameObject("--- 测试驱动（正式场景可删） ---");
            var driver = driverGo.AddComponent<VfxDemoDriver>();
            driver.powerSparks = sparks != null ? sparks.GetComponent<VfxStateController>() : null;
            driver.oxygenBubbles = bubbles != null ? bubbles.GetComponent<VfxStateController>() : null;
            driver.bioGrowLight = grow != null ? grow.GetComponent<VfxStateController>() : null;
            driver.audioManager = audio != null ? audio.GetComponent<StationAudioManager>() : null;
            driverGo.AddComponent<StationPerformanceSettings>();

            // 6. 观察相机（沿用主场景相机朝向，正对舱窗与地球）
            CreateCamera(snapshot);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[RealStationTestScene] 已用真实舱体生成 " + ScenePath);
        }

        public static void BuildBatch()
        {
            Build();
            EditorApplication.Exit(0);
        }

        // ---------------------------------------------------------------- 光照快照

        struct LightSnap
        {
            public LightType type;
            public Color color;
            public float intensity;
            public float range;
            public LightShadows shadows;
            public Vector3 position;
            public Quaternion rotation;
        }

        struct EnvSnap
        {
            public Material skybox;
            public AmbientMode ambientMode;
            public Color ambientLight;
            public bool fog;
            public LightSnap[] lights;

            // 舱体根节点与相机在 MainStation 里的真实变换（FBX 自带 +90° 绕 X 的朝向，
            // 主场景是靠实例上的旋转抵消的，这里必须原样复制，否则整舱会转倒）
            public bool hasModelRoot;
            public Vector3 modelPos;
            public Quaternion modelRot;
            public Vector3 modelScale;

            public bool hasCamera;
            public Vector3 camPos;
            public Quaternion camRot;
        }

        static EnvSnap CaptureLightingSnapshot(string scenePath)
        {
            var snap = new EnvSnap { lights = new LightSnap[0] };

            if (!File.Exists(scenePath)) return snap;

            // 打开主场景只为了读参数；最后不保存，主场景保持原样
            var current = EditorSceneManager.GetActiveScene();
            bool hasCurrent = !string.IsNullOrEmpty(current.path);
            string currentPath = current.path;

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            snap.skybox = RenderSettings.skybox;
            snap.ambientMode = RenderSettings.ambientMode;
            snap.ambientLight = RenderSettings.ambientLight;
            snap.fog = RenderSettings.fog;

            var lights = Object.FindObjectsOfType<Light>();
            var list = new System.Collections.Generic.List<LightSnap>();
            foreach (var l in lights)
            {
                if (l == null) continue;
                list.Add(new LightSnap
                {
                    type = l.type,
                    color = l.color,
                    intensity = l.intensity,
                    range = l.range,
                    shadows = l.shadows,
                    position = l.transform.position,
                    rotation = l.transform.rotation,
                });
            }

            snap.lights = list.ToArray();

            // 抓舱体根节点的真实变换
            foreach (var go in Object.FindObjectsOfType<GameObject>())
            {
                if (go.name != "SpaceStation_Interior") continue;
                snap.hasModelRoot = true;
                snap.modelPos = go.transform.position;
                snap.modelRot = go.transform.rotation;
                snap.modelScale = go.transform.localScale;
                break;
            }

            // 抓主相机
            var mainCam = Object.FindObjectOfType<Camera>();
            if (mainCam != null)
            {
                snap.hasCamera = true;
                snap.camPos = mainCam.transform.position;
                snap.camRot = mainCam.transform.rotation;
            }

            // 回到原场景（通常是空场景），避免把主场景状态带进新场景
            if (hasCurrent && File.Exists(currentPath))
                EditorSceneManager.OpenScene(currentPath, OpenSceneMode.Single);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            return snap;
        }

        static void ApplyEnvironment(EnvSnap snap)
        {
            RenderSettings.skybox = snap.skybox;
            RenderSettings.ambientMode = snap.ambientMode;
            RenderSettings.ambientLight = snap.ambientLight;
            RenderSettings.fog = snap.fog;

            if (snap.lights == null) return;

            int index = 0;
            foreach (var s in snap.lights)
            {
                var go = new GameObject("Light_" + index++);
                go.transform.position = s.position;
                go.transform.rotation = s.rotation;

                var l = go.AddComponent<Light>();
                l.type = s.type;
                l.color = s.color;
                l.intensity = s.intensity;
                l.range = s.range;
                l.shadows = s.shadows;
            }

            Debug.Log($"[RealStationTestScene] 已从 MainStation 复制 {snap.lights.Length} 盏灯与环境设置");
        }

        // ---------------------------------------------------------------- 舱体与特效

        static GameObject InstantiateModel(EnvSnap snap)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(InteriorPrefab);
            if (prefab == null)
            {
                Debug.LogError("[RealStationTestScene] 找不到舱体模型：" + InteriorPrefab);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);

            if (snap.hasModelRoot)
            {
                go.transform.position = snap.modelPos;
                go.transform.rotation = snap.modelRot;
                go.transform.localScale = snap.modelScale;
                Debug.Log($"[RealStationTestScene] 已沿用主场景舱体变换 rot={snap.modelRot.eulerAngles} scale={snap.modelScale}");
            }
            else
            {
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                Debug.LogWarning("[RealStationTestScene] 主场景里没找到 SpaceStation_Interior，模型按原点摆放，可能朝向不对。");
            }

            return go;
        }

        static GameObject PlacePrefab(string prefabPath, string name, Vector3 worldPosition)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError("[RealStationTestScene] 找不到 Prefab：" + prefabPath);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.position = worldPosition;
            go.transform.rotation = Quaternion.identity;
            return go;
        }

        /// <summary>把气泡发射盒缩到玻璃管内径（直径约 0.24m），并抬到管底。</summary>
        static void FitBubblesToTube(GameObject bubbles)
        {
            var ps = bubbles.GetComponent<ParticleSystem>();
            if (ps == null) return;

            var shape = ps.shape;
            // 新版本的 shape.scale 是 Vector3 属性
            shape.scale = new Vector3(0.18f, 0.005f, 0.18f);

            // 管高 0.9m，气泡 2~3 秒走完，速度约 0.3 m/s 偏慢，这里略提
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.028f);
        }

        static void CreateCamera(EnvSnap snap)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";

            if (snap.hasCamera)
            {
                camGo.transform.position = snap.camPos;
                camGo.transform.rotation = snap.camRot;
            }
            else
            {
                // 兜底：站在舱窗（z≈-8）前方，朝 -Z 望向地球
                camGo.transform.position = new Vector3(0f, 0.3f, -4.6f);
                camGo.transform.rotation = Quaternion.Euler(4f, 180f, 0f);
            }

            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.fieldOfView = 70f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
        }
    }
}