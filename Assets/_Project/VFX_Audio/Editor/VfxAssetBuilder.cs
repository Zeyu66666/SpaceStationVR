using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 成员 D 的资源一键生成器（菜单 Tools → Member D）。
    /// 作用：按 Prompt D-1 / D-2 生成全部粒子材质、粒子 Prefab、音效管理器 Prefab 与 TestScene_D 测试场景。
    /// 全部资源都落在 Assets/_Project/VFX_Audio/ 内，不会碰组长 A 的 MainStation.unity 与 .fbx。
    /// 可重复执行（会先删除同名资源再重建）。
    /// </summary>
    public static class VfxAssetBuilder
    {
        const string Root = "Assets/_Project/VFX_Audio";
        const string PrefabDir = Root + "/Prefabs";
        const string MatDir = Root + "/Materials";
        const string TexDir = Root + "/Textures";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/TestScene_D.unity";

        const string PrefabSparks = PrefabDir + "/VFX_PowerSparks.prefab";
        const string PrefabBubbles = PrefabDir + "/VFX_OxygenBubbles.prefab";
        const string PrefabGrow = PrefabDir + "/VFX_BioGrowLight.prefab";
        const string PrefabAudio = PrefabDir + "/StationAudioManager.prefab";

        // ------------------------------------------------------------------ 入口

        [MenuItem("Tools/Member D/① 生成粒子特效·音效 Prefab·TestScene_D", false, 1)]
        public static void BuildAll()
        {
            EnsureFolders();

            var circle = CreateParticleTexture("VFX_SoftCircle", false);
            var ring = CreateParticleTexture("VFX_SoftRing", true);

            var matSpark = CreateParticleMaterial("VFX_Mat_PowerSparks", new Color(1f, 0.72f, 0.25f, 1f), true, circle);
            var matBubble = CreateParticleMaterial("VFX_Mat_OxygenBubbles", new Color(0.55f, 0.9f, 1f, 1f), false, ring);
            var matGrow = CreateParticleMaterial("VFX_Mat_BioGrowLight", new Color(0.6f, 1f, 0.65f, 1f), true, circle);

            BuildSparks(matSpark);
            BuildBubbles(matBubble);
            BuildGrowLight(matGrow);
            BuildAudioManagerPrefab();
            BuildTestScene(false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VfxAssetBuilder] D 组特效 / 音效 / 测试场景已全部生成完毕。");
        }

        /// <summary>供 -executeMethod 批处理调用的入口。</summary>
        public static void BuildAllBatch()
        {
            BuildAll();
            EditorApplication.Exit(0);
        }

        /// <summary>强制从头重建测试场景（会丢弃场景内已有的人工接线，谨慎使用）。</summary>
        [MenuItem("Tools/Member D/⑦ 强制重建 TestScene_D（丢弃场景接线）", false, 7)]
        public static void RebuildTestScene()
        {
            if (!Application.isBatchMode &&
                !EditorUtility.DisplayDialog(
                    "强制重建 TestScene_D",
                    "这会删除并重建 TestScene_D.unity，场景里手工接好的 UnityEvent / 引用会丢失。\n\n确定继续？",
                    "重建", "取消"))
            {
                return;
            }

            BuildTestScene(true);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ 目录 / 贴图

        static void EnsureFolders()
        {
            EnsureFolder("Assets/_Project");
            EnsureFolder(Root);
            EnsureFolder(PrefabDir);
            EnsureFolder(MatDir);
            EnsureFolder(TexDir);
            EnsureFolder(SceneDir);
            EnsureFolder(Root + "/Editor");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            if (!string.IsNullOrEmpty(name)) AssetDatabase.CreateFolder(parent, name);
        }

        /// <summary>程序化生成柔和圆点 / 圆环贴图，避免粒子出现方块。已存在则原样复用（保住 GUID，避免每次重建都改仓库）。</summary>
        static Texture2D CreateParticleTexture(string name, bool ring)
        {
            string assetPath = TexDir + "/" + name + ".png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null) return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a;

                    if (ring)
                    {
                        a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.72f) / 0.24f);
                        a *= Mathf.Clamp01((1f - r) / 0.25f);
                    }
                    else
                    {
                        a = Mathf.Clamp01(1f - r);
                        a *= a;
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            File.WriteAllBytes(AssetPathToAbsolute(assetPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 128;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        static string AssetPathToAbsolute(string assetPath)
        {
            string projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
            return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        // ------------------------------------------------------------------ 材质

        static Shader FindParticleShader()
        {
            string[] candidates =
            {
                "Universal Render Pipeline/Particles/Unlit",
                "Universal Render Pipeline/Unlit",
                "Particles/Standard Unlit",
                "Sprites/Default",
            };

            foreach (var n in candidates)
            {
                var s = Shader.Find(n);
                if (s != null)
                {
                    Debug.Log("[VfxAssetBuilder] 粒子材质使用 Shader: " + n);
                    return s;
                }
            }

            Debug.LogError("[VfxAssetBuilder] 找不到任何可用的粒子 Shader!");
            return Shader.Find("Hidden/InternalErrorShader");
        }

        /// <summary>
        /// 生成或就地更新粒子材质。已存在同一个 .mat 时只改属性、不删除重建，
        /// 这样引用了该材质的 Prefab / 场景不会因为 GUID 变化而丢引用。
        /// </summary>
        static Material CreateParticleMaterial(string name, Color color, bool additive, Texture2D tex)
        {
            string path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;

            if (isNew) mat = new Material(FindParticleShader()) { name = name };
            else if (mat.shader == null || mat.shader.name != FindParticleShader().name)
                mat.shader = FindParticleShader();

            if (tex != null) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);

            // URP 粒子无光照 Shader 的透明 / 叠加设置
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);            // 1 = Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f); // 2 = Additive, 0 = Alpha
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);                  // 双面

            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZTest", (int)CompareFunction.LessEqual);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");

            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            if (isNew)
            {
                AssetDatabase.CreateAsset(mat, path);
                return AssetDatabase.LoadAssetAtPath<Material>(path);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ 粒子 Prefab

        static void BuildSparks(Material mat)
        {
            var go = OpenOrCreatePrefab(PrefabSparks, "VFX_PowerSparks", out bool isNew);
            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.012f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.93f, 0.6f), new Color(1f, 0.45f, 0.05f));
            main.gravityModifier = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 90;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 30f;
            // 每隔 1.1 秒来一小簇爆闪，模拟短路打火
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.2f, 8),
                new ParticleSystem.Burst(1.1f, 8),
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.025f;
            shape.rotation = new Vector3(-90f, 0f, 0f); // 朝本地 +Y 喷

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(MakeGradient(
                new[] { new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.1f), new Color(0.9f, 0.2f, 0.03f) },
                new[] { 1f, 0.9f, 0f }));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f)));

            SetupRenderer(ps, mat, true);
            AttachController(go, true, ps, null, 0f, isNew);
            SaveAndClose(go, PrefabSparks, isNew);
        }

        static void BuildBubbles(Material mat)
        {
            var go = OpenOrCreatePrefab(PrefabBubbles, "VFX_OxygenBubbles", out bool isNew);
            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 4f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.022f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.95f, 1f), new Color(0.35f, 0.75f, 1f));
            main.gravityModifier = -0.015f; // 缓慢上浮
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 48;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 11f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.12f, 0.005f, 0.12f); // 贴合玻璃管内部底面

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.012f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.15f;
            noise.quality = ParticleSystemNoiseQuality.Low; // 移动端用低质量
            noise.octaveCount = 1;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(MakeGradient(
                new[] { new Color(0.7f, 1f, 1f), new Color(0.5f, 0.95f, 1f), new Color(0.4f, 0.85f, 1f) },
                new[] { 0f, 0.75f, 0f }));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.4f, 1f), new Keyframe(1f, 1.15f)));

            SetupRenderer(ps, mat);
            AttachController(go, false, ps, null, 0f, isNew);
            SaveAndClose(go, PrefabBubbles, isNew);
        }

        static void BuildGrowLight(Material mat)
        {
            var go = OpenOrCreatePrefab(PrefabGrow, "VFX_BioGrowLight", out bool isNew);
            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 4f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 1f, 0.6f), new Color(0.3f, 0.9f, 0.45f));
            main.gravityModifier = -0.01f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 24;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 4f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.18f;
            shape.rotation = new Vector3(180f, 0f, 0f); // 朝本地 -Y 缓缓下沉

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            // Unity requires identical curve modes for the three linear velocity axes.
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.06f, -0.02f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(MakeGradient(
                new[] { new Color(0.7f, 1f, 0.7f), new Color(0.45f, 1f, 0.55f), new Color(0.3f, 0.8f, 0.4f) },
                new[] { 0f, 0.8f, 0f }));

            // 植物补光点光源（移动端：不投影、范围小、默认关闭）—— 已存在则复用，不重复创建
            var lightTf = go.transform.Find("Point Light_Grow");
            var lightGo = lightTf != null ? lightTf.gameObject : new GameObject("Point Light_Grow");
            if (lightTf == null) lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            var growLight = lightGo.GetComponent<Light>();
            if (growLight == null) growLight = lightGo.AddComponent<Light>();
            growLight.type = LightType.Point;
            growLight.color = new Color(0.45f, 1f, 0.55f);
            growLight.intensity = 1.1f;
            // 只照亮实验台那一小块，别把整条走廊刷绿
            growLight.range = 1.2f;
            growLight.shadows = LightShadows.None;
            growLight.renderMode = LightRenderMode.Auto;
            growLight.bounceIntensity = 0f;
            growLight.enabled = false; // 默认关闭，由 VfxStateController 在修复后点亮

            SetupRenderer(ps, mat);

            AttachController(go, false, ps, growLight, 1.1f, isNew);
            SaveAndClose(go, PrefabGrow, isNew);
        }

        /// <summary>
        /// 打开已有 Prefab 的内容（保留组件实例标识与手工绑定），不存在才新建。
        /// 注意：已有 Prefab 必须用 LoadPrefabContents 打开，不能删了重建 ——
        /// 否则组件 fileID 会变，场景里已保存的引用会全部丢。
        /// </summary>
        static GameObject OpenOrCreatePrefab(string path, string name, out bool isNew)
        {
            if (File.Exists(path))
            {
                var contents = PrefabUtility.LoadPrefabContents(path);
                if (contents != null)
                {
                    isNew = false;
                    return contents;
                }
            }

            isNew = true;
            return new GameObject(name);
        }

        /// <summary>把内存中的对象写回 Prefab（新建的销毁临时对象，已有的卸载预览场景）。</summary>
        static void SaveAndClose(GameObject go, string path, bool isNew)
        {
            PrefabUtility.SaveAsPrefabAsset(go, path);

            if (isNew) Object.DestroyImmediate(go);
            else PrefabUtility.UnloadPrefabContents(go);

            Debug.Log($"[VfxAssetBuilder] 已{(isNew ? "创建" : "就地更新")} Prefab: {path}");
        }

        static void SetupRenderer(ParticleSystem ps, Material mat, bool stretch = false)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                // 沿速度方向拉出细长轨迹，电火花才有“刺”的感觉
                r.lengthScale = 1.3f;
                r.velocityScale = 0.08f;
                r.cameraVelocityScale = 0f;
            }

            r.sharedMaterial = mat;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.minParticleSize = 0.001f;
            r.maxParticleSize = 0.3f;
            r.enableGPUInstancing = false;
        }

        static Gradient MakeGradient(Color[] colors, float[] alphas)
        {
            var keys = new GradientColorKey[colors.Length];
            var alphaKeys = new GradientAlphaKey[alphas.Length];

            for (int i = 0; i < colors.Length; i++)
            {
                float t = colors.Length == 1 ? 0f : i / (float)(colors.Length - 1);
                keys[i] = new GradientColorKey(colors[i], t);
            }

            for (int i = 0; i < alphas.Length; i++)
            {
                float t = alphas.Length == 1 ? 0f : i / (float)(alphas.Length - 1);
                alphaKeys[i] = new GradientAlphaKey(alphas[i], t);
            }

            var g = new Gradient();
            g.SetKeys(keys, alphaKeys);
            return g;
        }

        static void AttachController(GameObject root, bool initialOn, ParticleSystem ps, Light light, float lightIntensity, bool isNew)
        {
            // 已有控制器就复用，绝不 AddComponent 第二次（那会让组件 fileID 变化）
            var ctl = root.GetComponent<VfxStateController>();
            if (ctl == null) ctl = root.AddComponent<VfxStateController>();

            var so = new SerializedObject(ctl);

            so.FindProperty("playOnEnable").boolValue = initialOn;

            // 只在空数组时填充；用户手工改过就保持不动
            var arr = so.FindProperty("particleSystems");
            if (arr.arraySize == 0)
            {
                arr.arraySize = 1;
                arr.GetArrayElementAtIndex(0).objectReferenceValue = ps;
            }

            var lightProp = so.FindProperty("glowLight");
            if (lightProp.objectReferenceValue == null) lightProp.objectReferenceValue = light;

            // 亮度系数只在新建时写入，避免覆盖调参
            if (isNew) so.FindProperty("lightIntensityOnActivate").floatValue = lightIntensity;

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ 音效管理器

        static void BuildAudioManagerPrefab()
        {
            var go = OpenOrCreatePrefab(PrefabAudio, "StationAudioManager", out bool isNew);

            var mgr = go.GetComponent<StationAudioManager>();
            if (mgr == null) mgr = go.AddComponent<StationAudioManager>();

            // 已存在的音源按名字复用；只补缺失的，绝不重建（否则手工拖进去的 AudioClip 会丢）
            if (mgr.bgmSource == null) mgr.bgmSource = FindOrCreateSource(go.transform, "AudioSource_BGM", true);
            if (mgr.alertSource == null) mgr.alertSource = FindOrCreateSource(go.transform, "AudioSource_Alert", true);
            if (mgr.uiSource == null) mgr.uiSource = FindOrCreateSource(go.transform, "AudioSource_UI", false);

            // 六个音频槽位（alertLoop / socketSnap / buttonClick / systemOnline / shutterOpen / spaceBGM）
            // 属于人工素材绑定，这里一律不碰。

            SaveAndClose(go, PrefabAudio, isNew);
        }

        /// <summary>按子物体名字找音源，找不到才新建。</summary>
        static AudioSource FindOrCreateSource(Transform parent, string name, bool loop)
        {
            var existing = parent.Find(name);
            if (existing != null)
            {
                var found = existing.GetComponent<AudioSource>();
                if (found != null) return found;
            }

            return CreateAudioSource(parent, name, loop, 0f);
        }

        static AudioSource CreateAudioSource(Transform parent, string name, bool loop, float spatialBlend)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = spatialBlend;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 1.5f;
            src.maxDistance = 25f;
            return src;
        }

        // ------------------------------------------------------------------ 测试场景

        /// <summary>
        /// 生成 / 重建 TestScene_D。
        /// 默认**不覆盖**已存在的场景，因为场景里可能已经手工接好 UnityEvent 与引用。
        /// 需要从头重建时用菜单「⑦ 强制重建 TestScene_D」。
        /// </summary>
        static void BuildTestScene(bool force)
        {
            if (!force && File.Exists(ScenePath))
            {
                Debug.Log("[VfxAssetBuilder] TestScene_D 已存在，保持原样（保留其中的人工接线）。"
                        + "如需从头重建，请用 Tools → Member D → ⑦ 强制重建 TestScene_D。");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.30f, 0.33f, 0.40f);
            RenderSettings.fog = false;

            // 主方向光（冷白舱内照明）
            var dirGo = new GameObject("Directional Light");
            dirGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var dir = dirGo.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = new Color(0.85f, 0.9f, 1f);
            dir.intensity = 1.6f;
            dir.shadows = LightShadows.Soft;
            dir.shadowStrength = 0.6f;

            // 舱内补光（廉价、不投影，避免移动端死黑）
            var fillGo = new GameObject("Fill Light_Cabin");
            fillGo.transform.position = new Vector3(0f, 2.2f, -1.2f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 8f;
            fill.intensity = 3.0f;
            fill.color = new Color(0.75f, 0.82f, 1f);
            fill.shadows = LightShadows.None;
            fill.bounceIntensity = 0f;

            // 观察相机
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 1.5f, -3.4f);
            camGo.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();

            // 地面
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Cabin_Floor_Placeholder";
            floor.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
            floor.transform.position = Vector3.zero;
            floor.GetComponent<Renderer>().sharedMaterial = MakePlaceholderMaterial("Placeholder_Floor", new Color(0.18f, 0.2f, 0.24f));

            // 三个系统的替身占位（等 A 的 SpaceStationCore.fbx 合入后，把特效拖到真模型上即可）
            var cabinet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabinet.name = "Power_Cabinet (Placeholder)";
            cabinet.transform.position = new Vector3(-1.6f, 0.9f, 0.6f);
            cabinet.transform.localScale = new Vector3(0.85f, 1.8f, 0.6f);
            cabinet.GetComponent<Renderer>().sharedMaterial = MakePlaceholderMaterial("Placeholder_Power", new Color(0.28f, 0.3f, 0.36f));

            var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tube.name = "LifeSupport_O2_Tube (Placeholder)";
            tube.transform.position = new Vector3(1.6f, 1.0f, 0.6f);
            tube.transform.localScale = new Vector3(0.16f, 0.5f, 0.16f);
            tube.GetComponent<Renderer>().sharedMaterial = MakePlaceholderMaterial("Placeholder_Tube", new Color(0.35f, 0.55f, 0.65f));

            var rack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rack.name = "Bio_PlantRack (Placeholder)";
            rack.transform.position = new Vector3(0f, 0.8f, 1.9f);
            rack.transform.localScale = new Vector3(0.9f, 0.15f, 0.5f);
            rack.GetComponent<Renderer>().sharedMaterial = MakePlaceholderMaterial("Placeholder_Bio", new Color(0.22f, 0.3f, 0.24f));

            // 窗外地球（等 A 的模型合入后换成真地球，脚本直接复用）
            var earth = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            earth.name = "Exterior_Earth (Placeholder)";
            earth.transform.position = new Vector3(26f, 4f, 34f);
            earth.transform.localScale = Vector3.one * 18f;
            earth.GetComponent<Renderer>().sharedMaterial = MakePlaceholderMaterial("Placeholder_Earth", new Color(0.12f, 0.28f, 0.55f));
            earth.AddComponent<EarthRotator>();

            // 三个特效 Prefab 实例
            var sparks = InstantiatePrefab(PrefabSparks, cabinet.transform, new Vector3(0.05f, 0.35f, -0.34f));
            var bubbles = InstantiatePrefab(PrefabBubbles, tube.transform, new Vector3(0f, -0.45f, 0f));
            var grow = InstantiatePrefab(PrefabGrow, rack.transform, new Vector3(0f, 1.2f, 0f));

            // 音效管理器实例
            var audioPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabAudio);
            Object.Instantiate(audioPrefab, Vector3.zero, Quaternion.identity);

            // 性能基线 + 测试驱动
            var driverGo = new GameObject("--- 测试驱动（正式场景可删） ---");
            var driver = driverGo.AddComponent<VfxDemoDriver>();
            driver.powerSparks = sparks != null ? sparks.GetComponent<VfxStateController>() : null;
            driver.oxygenBubbles = bubbles != null ? bubbles.GetComponent<VfxStateController>() : null;
            driver.bioGrowLight = grow != null ? grow.GetComponent<VfxStateController>() : null;
            driver.audioManager = Object.FindObjectOfType<StationAudioManager>();
            driverGo.AddComponent<StationPerformanceSettings>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[VfxAssetBuilder] 已保存测试场景: " + ScenePath);
        }

        static GameObject InstantiatePrefab(string path, Transform parent, Vector3 localPosition)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogError("[VfxAssetBuilder] Prefab 不存在: " + path);
                return null;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.identity;
            return instance;
        }

        static Material MakePlaceholderMaterial(string name, Color color)
        {
            string path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            mat = new Material(shader) { name = name };

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
