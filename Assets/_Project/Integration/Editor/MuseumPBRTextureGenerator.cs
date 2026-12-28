using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace SpaceStationVR.Integration.EditorTools
{
    /// <summary>
    /// 博物馆级 PCVR 无缝高精 PBR 材质纹理生成器（1024x1024 ~ 2048x2048，Aniso=16，Trilinear，无压缩）：
    /// 生成 8 套完整的航天工业 PBR 套件（AlbedoVar / Tangent Normal / Mask(R=Met,G=AO,B=Smooth,A=Wear)）
    /// 输出到 Assets/_Project/Integration/Textures/，不修改任何成员 B/C/D 资产。
    /// </summary>
    public static class MuseumPBRTextureGenerator
    {
        public const string TextureDir = "Assets/_Project/Integration/Textures";
        public const string SkyboxTexPath = TextureDir + "/Tex_SpaceSkybox_Museum.png";
        public const string HoloBorderSpritePath = TextureDir + "/UI_HoloBorderFrame.png";

        public struct TextureSetPaths
        {
            public string albedoPath;
            public string normalPath;
            public string maskPath;
        }

        public static TextureSetPaths GetPaths(string setName)
        {
            return new TextureSetPaths
            {
                albedoPath = $"{TextureDir}/{setName}_AlbedoVar.png",
                normalPath = $"{TextureDir}/{setName}_Normal.png",
                maskPath = $"{TextureDir}/{setName}_Mask.png"
            };
        }

        [MenuItem("Tools/星穹巡检官/展陈画质/① 生成 8 套高精 PBR 纹理套件", false, 100)]
        public static void GenerateAllPBRTexturesMenu()
        {
            GenerateAllPBRTextures(forceRegenerate: true);
        }

        public static void GenerateAllPBRTextures(bool forceRegenerate = false)
        {
            Directory.CreateDirectory(TextureDir);

            GenerateSet("PBR_QuiltedLiner", 1024, 2.8f, EvalQuiltedLiner, forceRegenerate);
            GenerateSet("PBR_HullPanels", 2048, 1.85f, EvalHullPanels, forceRegenerate);
            GenerateSet("PBR_BrushedMetal", 1024, 0.42f, EvalBrushedMetal, forceRegenerate);
            GenerateSet("PBR_FloorDeck", 1024, 2.55f, EvalFloorDeck, forceRegenerate);
            GenerateSet("PBR_MLIGoldFoil", 1024, 2.15f, EvalMLIGoldFoil, forceRegenerate);
            GenerateSet("PBR_SolarPV", 1024, 2.35f, EvalSolarPV, forceRegenerate);
            GenerateSet("PBR_KevlarSuit", 1024, 2.20f, EvalKevlarSuit, forceRegenerate);
            GenerateSet("PBR_RubberGrip", 1024, 1.80f, EvalRubberGrip, forceRegenerate);

            GenerateMuseumSpaceSkybox(forceRegenerate);
            GenerateHoloBorderSprite(forceRegenerate);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureTextureSetImporters("PBR_QuiltedLiner", 1024);
            ConfigureTextureSetImporters("PBR_HullPanels", 2048);
            ConfigureTextureSetImporters("PBR_BrushedMetal", 1024);
            ConfigureTextureSetImporters("PBR_FloorDeck", 1024);
            ConfigureTextureSetImporters("PBR_MLIGoldFoil", 1024);
            ConfigureTextureSetImporters("PBR_SolarPV", 1024);
            ConfigureTextureSetImporters("PBR_KevlarSuit", 1024);
            ConfigureTextureSetImporters("PBR_RubberGrip", 1024);
            ConfigureSkyboxImporter();
            ConfigureHoloBorderImporter();

            AssetDatabase.SaveAssets();
            Debug.Log("[MuseumPBRTextureGenerator] 8 套博物馆级高精 PBR 纹理 + 4K 无缝深空星空 + 全息边框精灵全部就绪。");
        }

        private struct SampleData
        {
            public float height;
            public float albedoR;
            public float albedoG;
            public float albedoB;
            public float metallic;   // 0.5 = neutral
            public float ao;         // 0..1
            public float smoothness; // 0.5 = neutral
            public float wear;       // 0.5 = neutral
        }

        private delegate SampleData PixelEvaluator(float u, float v);

        private static void GenerateSet(string setName, int size, float normalStrength, PixelEvaluator eval, bool force)
        {
            var paths = GetPaths(setName);
            if (!force && File.Exists(paths.albedoPath) && File.Exists(paths.normalPath) && File.Exists(paths.maskPath))
            {
                return;
            }

            float[] heights = new float[size * size];
            Color32[] albedoPixels = new Color32[size * size];
            Color32[] maskPixels = new Color32[size * size];

            Parallel.For(0, size, y =>
            {
                float v = (y + 0.5f) / size;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    var s = eval(u, v);
                    int idx = row + x;
                    heights[idx] = s.height;
                    albedoPixels[idx] = new Color32(
                        ToByte(s.albedoR),
                        ToByte(s.albedoG),
                        ToByte(s.albedoB),
                        255);
                    maskPixels[idx] = new Color32(
                        ToByte(s.metallic),
                        ToByte(s.ao),
                        ToByte(s.smoothness),
                        ToByte(s.wear));
                }
            });

            // 使用 3x3 Sobel 梯度卷积（无缝周期包裹）烘焙高质量切线空间法线贴图
            Color32[] normalPixels = new Color32[size * size];
            float scale = normalStrength * (size / 512f);

            Parallel.For(0, size, y =>
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                int row = y * size;
                int rowM = ym * size;
                int rowP = yp * size;

                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float tl = heights[rowM + xm];
                    float t  = heights[rowM + x];
                    float tr = heights[rowM + xp];
                    float l  = heights[row + xm];
                    float r  = heights[row + xp];
                    float bl = heights[rowP + xm];
                    float b  = heights[rowP + x];
                    float br = heights[rowP + xp];

                    float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dY = (bl + 2f * b + br) - (tl + 2f * t + tr);

                    float nx = -dX * scale;
                    float ny = -dY * scale;
                    float nz = 1.0f;
                    float invLen = 1f / (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);

                    normalPixels[row + x] = new Color32(
                        ToByte(nx * invLen * 0.5f + 0.5f),
                        ToByte(ny * invLen * 0.5f + 0.5f),
                        ToByte(nz * invLen * 0.5f + 0.5f),
                        255);
                }
            });

            WritePng(paths.albedoPath, size, albedoPixels);
            WritePng(paths.normalPath, size, normalPixels);
            WritePng(paths.maskPath, size, maskPixels);
        }

        private static void WritePng(string assetPath, int size, Color32[] pixels)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void ConfigureTextureSetImporters(string setName, int maxSize)
        {
            var paths = GetPaths(setName);
            ConfigureSingleImporter(paths.albedoPath, isNormal: false, sRGB: true, maxSize: maxSize);
            ConfigureSingleImporter(paths.normalPath, isNormal: true, sRGB: false, maxSize: maxSize);
            ConfigureSingleImporter(paths.maskPath, isNormal: false, sRGB: false, maxSize: maxSize);
        }

        private static void ConfigureSingleImporter(string path, bool isNormal, bool sRGB, int maxSize)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;

            bool dirty = false;
            var targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (ti.sRGBTexture != sRGB) { ti.sRGBTexture = sRGB; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
            if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.Uncompressed)
            {
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                dirty = true;
            }
            if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; dirty = true; }

            if (dirty) ti.SaveAndReimport();
        }

        // ==================================================================
        // 8 套博物馆级程序化航天工业材质评价函数（100% 周期无缝平铺）
        // ==================================================================

        /// <summary>1. 空间站舱壁 Nomex 菱形软包绗缝（天和核心舱内衬）</summary>
        private static SampleData EvalQuiltedLiner(float u, float v)
        {
            // 4x4 旋转 45 度菱形绗缝格（周期无缝）
            float du = (u + v) * 4f;
            float dv = (u - v + 4f) * 4f;
            float fu = Frac(du) - 0.5f;
            float fv = Frac(dv) - 0.5f;

            // 枕状鼓包高度：中心圆润隆起，缝线处紧致内凹
            float edgeDist = Math.Min(0.5f - Math.Abs(fu), 0.5f - Math.Abs(fv));
            float pillow = SmoothStep(0.0f, 0.22f, edgeDist);
            float dome = (float)Math.Pow(pillow, 0.62) * (0.85f + 0.15f * (float)Math.Cos(fu * 3.14159f) * (float)Math.Cos(fv * 3.14159f));

            // 沿缝线的精密车缝针脚凹点
            float alongSeam = Math.Abs(fu) > Math.Abs(fv) ? dv : du;
            float stitchDash = (float)Math.Sin(alongSeam * 2f * 3.1415926f * 10f);
            float stitchGroove = (1f - SmoothStep(0.012f, 0.038f, edgeDist)) * (stitchDash > 0f ? 0.12f : 0.04f);

            // 细密防燃 Nomex 织物经纬微纹理
            float weave = ((float)Math.Sin(u * 2f * 3.1415926f * 160f) * (float)Math.Sin(v * 2f * 3.1415926f * 160f)) * 0.018f;
            float macroCloth = (PeriodicFbm(u, v, 8, 3, 17) - 0.5f) * 0.045f;

            float height = Clamp01(dome * 0.84f - stitchGroove + weave + macroCloth);
            float ao = Clamp01(0.42f + 0.58f * SmoothStep(0.0f, 0.14f, edgeDist));
            float tone = Clamp01(0.77f + dome * 0.09f + weave * 0.7f + macroCloth * 0.6f - stitchGroove * 0.8f);
            float smooth = Clamp01(0.44f + dome * 0.14f - (1f - ao) * 0.22f + macroCloth * 0.5f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone,
                albedoB = tone * 0.99f,
                metallic = 0.5f,
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.45f + dome * 0.22f)
            };
        }

        /// <summary>2. 航天级铝锂合金烤漆舱板 + 精密拼接缝 + 沉头铆钉 + 细腻拉丝微纹</summary>
        private static SampleData EvalHullPanels(float u, float v)
        {
            // 2x2 主舱壁拼接大板 + 子检修面板接缝
            float px = Frac(u * 2f);
            float py = Frac(v * 2f);
            int cellX = (int)Math.Floor(u * 2f) & 1;
            int cellY = (int)Math.Floor(v * 2f) & 1;

            float edgeX = Math.Min(px, 1f - px);
            float edgeY = Math.Min(py, 1f - py);
            float seamDist = Math.Min(edgeX, edgeY);

            // 倒角面板拼缝
            float seamDepth = 1f - SmoothStep(0.0035f, 0.011f, seamDist);
            float bevelLift = SmoothStep(0.008f, 0.016f, seamDist) * (1f - SmoothStep(0.016f, 0.028f, seamDist)) * 0.06f;

            // 沿板边整齐排布的沉头十字铆钉（每边 8 颗）
            float rivet = 0f;
            float rivetAO = 1f;
            float rivetBorder = 0.036f;
            if (Math.Abs(edgeX - rivetBorder) < 0.016f && edgeY > 0.04f)
            {
                float ry = Frac(py * 8f) - 0.5f;
                float d = (float)Math.Sqrt((edgeX - rivetBorder) * (edgeX - rivetBorder) + (ry / 8f) * (ry / 8f));
                rivet = Math.Max(rivet, 1f - SmoothStep(0.0055f, 0.0095f, d));
                rivetAO = Math.Min(rivetAO, 0.68f + 0.32f * SmoothStep(0.007f, 0.012f, d));
            }
            if (Math.Abs(edgeY - rivetBorder) < 0.016f && edgeX > 0.04f)
            {
                float rx = Frac(px * 8f) - 0.5f;
                float d = (float)Math.Sqrt((edgeY - rivetBorder) * (edgeY - rivetBorder) + (rx / 8f) * (rx / 8f));
                rivet = Math.Max(rivet, 1f - SmoothStep(0.0055f, 0.0095f, d));
                rivetAO = Math.Min(rivetAO, 0.68f + 0.32f * SmoothStep(0.007f, 0.012f, d));
            }

            // 细腻航天烤漆微颗粒 + 极柔和单向缎面拉丝 + 极轻微面板色差（杜绝高光噪点条纹）
            float brush = (PeriodicNoise(u * 8f, v * 48f, 8, 48, 41) - 0.5f) * 0.008f;
            float microGrain = (PeriodicFbm(u, v, 18, 3, 53) - 0.5f) * 0.018f;
            float panelBias = (Hash2(cellX, cellY, 99) - 0.5f) * 0.030f;

            float height = Clamp01(0.62f - seamDepth * 0.42f + bevelLift - rivet * 0.14f + brush + microGrain);
            float ao = Clamp01((0.36f + 0.64f * SmoothStep(0.003f, 0.020f, seamDist)) * rivetAO);
            float tone = Clamp01(0.80f + panelBias + brush * 0.8f + microGrain * 0.7f - seamDepth * 0.24f - rivet * 0.08f);
            float smooth = Clamp01(0.52f + bevelLift * 2.2f + brush * 1.4f - seamDepth * 0.35f + microGrain * 1.1f);
            float wear = Clamp01(0.50f + bevelLift * 3.5f - seamDepth * 0.3f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone,
                albedoB = tone,
                metallic = Clamp01(0.50f + rivet * 0.25f + bevelLift * 1.5f),
                ao = ao,
                smoothness = smooth,
                wear = wear
            };
        }

        /// <summary>3. CNC 精加工缎面阳极氧化钛合金（柔顺细腻，零条形码锯齿反光）</summary>
        private static SampleData EvalBrushedMetal(float u, float v)
        {
            float streak1 = (PeriodicNoise(u * 6f, v * 48f, 6, 48, 107) - 0.5f) * 0.032f;
            float streak2 = (PeriodicNoise(u * 12f, v * 28f, 12, 28, 131) - 0.5f) * 0.024f;
            float satin = (PeriodicFbm(u, v, 10, 3, 149) - 0.5f) * 0.045f;

            // 细微机械加工接缝线
            float seamDist = Math.Min(Frac(u * 2f), 1f - Frac(u * 2f));
            float seam = 1f - SmoothStep(0.003f, 0.009f, seamDist);

            float height = Clamp01(0.54f + streak1 + streak2 + satin * 0.35f - seam * 0.16f);
            float ao = Clamp01(0.72f + 0.28f * SmoothStep(0.003f, 0.016f, seamDist));
            float tone = Clamp01(0.84f + streak1 * 0.45f + satin * 0.50f - seam * 0.14f);
            float smooth = Clamp01(0.54f + streak1 * 0.9f + streak2 * 0.7f + satin * 0.65f - seam * 0.20f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone,
                albedoB = tone,
                metallic = Clamp01(0.52f + satin * 0.25f - seam * 0.15f),
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.50f + streak1 * 0.8f + satin * 0.35f)
            };
        }

        /// <summary>4. 空间站舱底防滑菱形花纹甲板与格栅槽</summary>
        private static SampleData EvalFloorDeck(float u, float v)
        {
            const float cells = 12f;
            float gx = u * cells;
            float gy = v * cells;
            int ix = (int)Math.Floor(gx);
            int iy = (int)Math.Floor(gy);
            float fx = Frac(gx) - 0.5f;
            float fy = Frac(gy) - 0.5f;

            // 交错正交防滑凸纹（真实航天器铝合金防滑踏板）
            bool horiz = ((ix + iy) & 1) == 0;
            float ax = horiz ? fx : fy;
            float ay = horiz ? fy : fx;

            // 胶囊形凸起花纹
            float dx = Math.Max(0f, Math.Abs(ax) - 0.22f);
            float dy = Math.Abs(ay) * 2.4f;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            float tread = 1f - SmoothStep(0.11f, 0.20f, dist);

            // 大格板缝（每 2x2 块）
            float plateX = Math.Min(Frac(u * 2f), 1f - Frac(u * 2f));
            float plateY = Math.Min(Frac(v * 2f), 1f - Frac(v * 2f));
            float plateSeam = 1f - SmoothStep(0.005f, 0.015f, Math.Min(plateX, plateY));

            float grit = (PeriodicFbm(u, v, 32, 3, 211) - 0.5f) * 0.07f;

            float height = Clamp01(0.32f + tread * 0.46f - plateSeam * 0.26f + grit);
            float ao = Clamp01((0.52f + 0.48f * tread) * (0.38f + 0.62f * (1f - plateSeam)));
            float tone = Clamp01(0.74f + tread * 0.14f + grit * 0.7f - plateSeam * 0.25f);
            // 凸纹顶部因磨光而高光更锐利，凹槽偏哑光
            float smooth = Clamp01(0.36f + tread * 0.36f + grit * 0.5f - plateSeam * 0.22f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone,
                albedoB = tone,
                metallic = Clamp01(0.45f + tread * 0.25f),
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.35f + tread * 0.45f)
            };
        }

        /// <summary>5. 舱外金色 Kapton MLI 多层隔热锡箔褶皱（宽阔真实折面 + 温暖金反光 + 接缝胶带）</summary>
        private static SampleData EvalMLIGoldFoil(float u, float v)
        {
            // 更舒展的双尺度周期性 Worley 折面，呈现航天级金箔的饱满缎面高光而非细碎黑噪点
            float v1 = PeriodicWorleyRidge(u, v, 6, 307);
            float v2 = PeriodicWorleyRidge(u, v, 14, 331);
            float softWave = (PeriodicFbm(u, v, 8, 3, 353) - 0.5f) * 0.14f;

            float seamDist = Math.Min(Frac(u * 2f), 1f - Frac(u * 2f));
            float tape = 1f - SmoothStep(0.014f, 0.022f, seamDist);

            float crinkle = v1 * 0.65f + v2 * 0.25f + softWave;
            float height = Clamp01(crinkle * (1f - tape * 0.50f) + tape * 0.55f);
            float ao = Clamp01(0.76f + 0.24f * SmoothStep(0.05f, 0.50f, v1));
            float tone = Clamp01(0.86f + (v1 - 0.42f) * 0.18f + (v2 - 0.45f) * 0.08f - tape * 0.05f);
            float smooth = Clamp01(0.58f + (v1 - 0.5f) * 0.18f + tape * 0.14f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone * 0.96f,
                albedoB = tone * 0.85f,
                metallic = Clamp01(0.54f + (v1 - 0.5f) * 0.16f),
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.52f + v1 * 0.35f)
            };
        }

        /// <summary>6. 太阳翼单晶硅光伏电池阵（8x8 切角硅片 + 银色主栅线 + 细密副栅）</summary>
        private static SampleData EvalSolarPV(float u, float v)
        {
            const float grid = 8f;
            float fu = Frac(u * grid);
            float fv = Frac(v * grid);
            float du = Math.Min(fu, 1f - fu);
            float dv = Math.Min(fv, 1f - fv);

            // 电池片间距缝 + 45 度经典单晶硅切角
            float gap = 1f - SmoothStep(0.018f, 0.036f, Math.Min(du, dv));
            float corner = 1f - SmoothStep(0.085f, 0.115f, du + dv);
            float border = Math.Max(gap, corner);

            // 两条主银色汇流条（Busbar）
            float bus1 = 1f - SmoothStep(0.010f, 0.020f, Math.Abs(fu - 0.28f));
            float bus2 = 1f - SmoothStep(0.010f, 0.020f, Math.Abs(fu - 0.72f));
            float busbar = Math.Max(bus1, bus2) * (1f - border);

            // 细密水平金属集电栅线（Fingers）
            float fingerWave = 0.5f + 0.5f * (float)Math.Sin(fv * 2f * 3.1415926f * 14f);
            float finger = SmoothStep(0.84f, 0.96f, fingerWave) * (1f - border) * 0.45f;

            // 单晶硅微弱片间蓝紫反射差异
            int cx = (int)Math.Floor(u * grid);
            int cy = (int)Math.Floor(v * grid);
            float cellShift = (Hash2(cx, cy, 409) - 0.5f) * 0.12f;

            float metalMask = Clamp01(0.35f + busbar * 0.62f + finger * 0.35f + border * 0.25f);
            float height = Clamp01(0.55f - border * 0.32f + busbar * 0.14f + finger * 0.05f);
            float ao = Clamp01(0.45f + 0.55f * (1f - border));

            // 硅片底色微蓝变体，银栅偏亮白
            float silverBoost = Math.Max(busbar * 0.70f, finger * 0.32f) + corner * 0.35f;
            float r = Clamp01(0.72f + cellShift * 0.5f + silverBoost);
            float g = Clamp01(0.76f + cellShift * 0.6f + silverBoost);
            float b = Clamp01(0.86f + cellShift * 0.8f + silverBoost * 0.85f);

            float smooth = Clamp01(0.68f - border * 0.42f + busbar * 0.12f);

            return new SampleData
            {
                height = height,
                albedoR = r,
                albedoG = g,
                albedoB = b,
                metallic = metalMask,
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.5f + silverBoost * 0.5f)
            };
        }

        /// <summary>7. 飞天舱外航天服 Orthofabric 凯夫拉防撕裂编织布纹</summary>
        private static SampleData EvalKevlarSuit(float u, float v)
        {
            // 高密度平纹编织 + 每 12 丝一根防撕裂加粗格栅（Ripstop grid）
            const float freq = 96f;
            float wx = u * freq;
            float wy = v * freq;
            int ix = (int)Math.Floor(wx);
            int iy = (int)Math.Floor(wy);
            float fx = Frac(wx);
            float fy = Frac(wy);

            bool over = ((ix + iy) & 1) == 0;
            float warp = (float)Math.Sin(fx * 3.1415926f);
            float weft = (float)Math.Sin(fy * 3.1415926f);
            float threadH = over ? (0.45f + 0.55f * warp) * (0.72f + 0.28f * weft)
                                 : (0.45f + 0.55f * weft) * (0.72f + 0.28f * warp);

            // Ripstop 防撕裂加粗经纬筋（每 12 格一条）
            float ripX = (ix % 12 == 0) ? 0.18f : 0f;
            float ripY = (iy % 12 == 0) ? 0.18f : 0f;
            float ripstop = Math.Max(ripX, ripY);

            // 极柔和布面折叠起伏
            float fold = (PeriodicFbm(u, v, 5, 3, 509) - 0.5f) * 0.16f;

            float height = Clamp01(threadH * 0.62f + ripstop + 0.20f + fold);
            float ao = Clamp01(0.62f + 0.38f * threadH);
            float tone = Clamp01(0.79f + (threadH - 0.5f) * 0.10f + ripstop * 0.15f + fold * 0.3f);
            float smooth = Clamp01(0.46f + (threadH - 0.5f) * 0.22f + ripstop * 0.16f);

            return new SampleData
            {
                height = height,
                albedoR = tone,
                albedoG = tone,
                albedoB = tone,
                metallic = 0.45f,
                ao = ao,
                smoothness = smooth,
                wear = Clamp01(0.48f + ripstop)
            };
        }

        /// <summary>8. 航天密封橡胶 / 魔术贴防滑微粒表面</summary>
        private static SampleData EvalRubberGrip(float u, float v)
        {
            float stipple1 = PeriodicNoise(u * 80f, v * 80f, 80, 80, 613);
            float stipple2 = PeriodicNoise(u * 40f, v * 40f, 40, 40, 631);
            float bump = stipple1 * 0.65f + stipple2 * 0.35f;

            return new SampleData
            {
                height = bump,
                albedoR = 0.76f + bump * 0.10f,
                albedoG = 0.76f + bump * 0.10f,
                albedoB = 0.78f + bump * 0.10f,
                metallic = 0.4f,
                ao = 0.65f + 0.35f * bump,
                smoothness = 0.36f + bump * 0.24f,
                wear = 0.45f + bump * 0.2f
            };
        }

        // ==================================================================
        // 无缝周期噪声与数学辅助（线程安全，纯标量）
        // ==================================================================

        private static float PeriodicFbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int period = basePeriod;
            for (int i = 0; i < octaves; i++)
            {
                sum += PeriodicNoise(u * period, v * period, period, period, seed + i * 37) * amp;
                norm += amp;
                amp *= 0.5f;
                period *= 2;
            }
            return sum / norm;
        }

        private static float PeriodicNoise(float x, float y, int periodX, int periodY, int seed)
        {
            int x0 = Mod((int)Math.Floor(x), periodX);
            int y0 = Mod((int)Math.Floor(y), periodY);
            int x1 = (x0 + 1) % periodX;
            int y1 = (y0 + 1) % periodY;

            float fx = x - (float)Math.Floor(x);
            float fy = y - (float)Math.Floor(y);
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = Hash2(x0, y0, seed);
            float b = Hash2(x1, y0, seed);
            float c = Hash2(x0, y1, seed);
            float d = Hash2(x1, y1, seed);

            float ab = a + (b - a) * ux;
            float cd = c + (d - c) * ux;
            return ab + (cd - ab) * uy;
        }

        /// <summary>周期性 Worley 距离差（F2 - F1），刻画锡箔折痕与多面体褶皱</summary>
        private static float PeriodicWorleyRidge(float u, float v, int period, int seed)
        {
            float gx = u * period;
            float gy = v * period;
            int ix = (int)Math.Floor(gx);
            int iy = (int)Math.Floor(gy);
            float fx = gx - ix;
            float fy = gy - iy;

            float f1 = 10f;
            float f2 = 10f;

            for (int dy = -1; dy <= 1; dy++)
            {
                int cy = Mod(iy + dy, period);
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = Mod(ix + dx, period);
                    float px = dx + Hash2(cx, cy, seed) - fx;
                    float py = dy + Hash2(cx, cy, seed + 193) - fy;
                    float d = (float)Math.Sqrt(px * px + py * py);
                    if (d < f1) { f2 = f1; f1 = d; }
                    else if (d < f2) { f2 = d; }
                }
            }

            return Clamp01((f2 - f1) * 1.45f);
        }

        private static float Hash2(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static int Mod(int a, int m)
        {
            int r = a % m;
            return r < 0 ? r + m : r;
        }

        private static float Frac(float x) => x - (float)Math.Floor(x);
        private static float Clamp01(float x) => x < 0f ? 0f : (x > 1f ? 1f : x);

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v) => (byte)Math.Round(Clamp01(v) * 255f);

        // ==================================================================
        // 4K 博物馆级深空无缝星空穹顶贴图（Equirectangular -> TextureCube，零接缝/零十字马赛克星点）
        // ==================================================================

        /// <summary>定向重生成 1216 原始深空星空与 Kapton MLI 金箔贴图（不覆盖其他资产）</summary>
        public static void RegenerateMLIAndSkybox()
        {
            Directory.CreateDirectory(TextureDir);
            GenerateSet("PBR_MLIGoldFoil", 1024, 2.15f, EvalMLIGoldFoil, true);
            GenerateMuseumSpaceSkybox(true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureTextureSetImporters("PBR_MLIGoldFoil", 1024);
            ConfigureSkyboxImporter();
        }

        private static void GenerateMuseumSpaceSkybox(bool force)
        {
            if (!force && File.Exists(SkyboxTexPath)) return;

            const int width = 4096;
            const int height = 2048;
            float[] rBuf = new float[width * height];
            float[] gBuf = new float[width * height];
            float[] bBuf = new float[width * height];

            // 1. 纯净近黑真空底色 + 极微妙倾斜银道面微弱星云雾霭（3D 方向求值，绝对零接缝）
            Parallel.For(0, height, y =>
            {
                float v = (y + 0.5f) / height;
                float lat = (v - 0.5f) * (float)Math.PI;
                float cosLat = (float)Math.Cos(lat);
                float dy = (float)Math.Sin(lat);
                int row = y * width;

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float lon = u * 2f * (float)Math.PI;
                    float dx = cosLat * (float)Math.Cos(lon);
                    float dz = cosLat * (float)Math.Sin(lon);

                    // 倾斜 32 度银道面距离
                    float galPlane = Math.Abs(dx * 0.42f + dy * 0.80f - dz * 0.43f);
                    float band = (float)Math.Exp(-galPlane * galPlane * 16.0);
                    float dust = (float)(Math.Sin(dx * 5.2 + dz * 4.1) * Math.Cos(dy * 6.3 - dx * 3.7) * 0.5 + 0.5);
                    float nebula = band * (0.35f + 0.65f * dust) * 0.032f;

                    int idx = row + x;
                    rBuf[idx] = 0.004f + nebula * 0.58f;
                    gBuf[idx] = 0.006f + nebula * 0.72f;
                    bBuf[idx] = 0.013f + nebula * 1.15f;
                }
            });

            // 2. 撒布 7500 颗高精度亚像素抗锯齿针尖恒星（遵循真实光谱色温 O/B/A/F/G/K/M）
            var rng = new System.Random(202604);
            Color[] spectralColors =
            {
                new Color(0.74f, 0.86f, 1.00f), // O/B 蓝白
                new Color(0.92f, 0.95f, 1.00f), // A 纯白
                new Color(1.00f, 0.98f, 0.92f), // F 暖白
                new Color(1.00f, 0.92f, 0.76f), // G 太阳金
                new Color(1.00f, 0.78f, 0.55f)  // K/M 橙红
            };

            const int starCount = 7500;
            for (int i = 0; i < starCount; i++)
            {
                float z = (float)(rng.NextDouble() * 2.0 - 1.0);
                float phi = (float)(rng.NextDouble() * 2.0 * Math.PI);
                float rxy = (float)Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
                float sx = rxy * (float)Math.Cos(phi);
                float sy = z;
                float sz = rxy * (float)Math.Sin(phi);

                float u = (float)((Math.Atan2(sz, sx) / (2.0 * Math.PI)) + 0.5);
                float v = (float)((Math.Asin(Math.Max(-1f, Math.Min(1f, sy))) / Math.PI) + 0.5);

                float cx = u * width;
                float cy = v * height;
                float cosLatScale = Math.Max(0.22f, (float)Math.Cos((v - 0.5f) * Math.PI));

                float mag = (float)Math.Pow(rng.NextDouble(), 5.2);
                float brightness = 0.22f + mag * 1.65f;
                float radiusPx = 0.65f + mag * 1.55f;
                Color sc = spectralColors[rng.Next(spectralColors.Length)];

                int radX = Math.Max(1, (int)Math.Ceiling(radiusPx * 2.5f / cosLatScale));
                int radY = Math.Max(1, (int)Math.Ceiling(radiusPx * 2.5f));
                int ix0 = (int)Math.Floor(cx);
                int iy0 = (int)Math.Floor(cy);

                for (int oy = -radY; oy <= radY; oy++)
                {
                    int py = iy0 + oy;
                    if (py < 0 || py >= height) continue;
                    float dyPx = (py + 0.5f) - cy;
                    int row = py * width;
                    for (int ox = -radX; ox <= radX; ox++)
                    {
                        int px = Mod(ix0 + ox, width);
                        float dxPx = ((ix0 + ox + 0.5f) - cx) * cosLatScale;
                        float d2 = (dxPx * dxPx + dyPx * dyPx) / (radiusPx * radiusPx);
                        if (d2 > 6.5f) continue;
                        float w = (float)Math.Exp(-d2 * 1.95f) * brightness;
                        int idx = row + px;
                        rBuf[idx] += sc.r * w;
                        gBuf[idx] += sc.g * w;
                        bBuf[idx] += sc.b * w;
                    }
                }
            }

            var pixels = new Color32[width * height];
            Parallel.For(0, width * height, idx =>
            {
                pixels[idx] = new Color32(
                    ToByte(rBuf[idx]),
                    ToByte(gBuf[idx]),
                    ToByte(bBuf[idx]),
                    255);
            });

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            File.WriteAllBytes(SkyboxTexPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void ConfigureSkyboxImporter()
        {
            if (!(AssetImporter.GetAtPath(SkyboxTexPath) is TextureImporter ti)) return;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.TextureCube;
            ti.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }

        // ==================================================================
        // 64x64 9-Sliced 博物馆级全息边框精灵（透明内芯 + 锐利发光青边，替代实心青块）
        // ==================================================================

        private static void GenerateHoloBorderSprite(bool force)
        {
            if (!force && File.Exists(HoloBorderSpritePath)) return;

            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dist = Math.Min(Math.Min(x, size - 1 - x), Math.Min(y, size - 1 - y));
                    float alpha = 0f;
                    if (dist <= 1) alpha = 1.0f;
                    else if (dist == 2) alpha = 0.72f;
                    else if (dist == 3) alpha = 0.26f;
                    else if (dist == 4) alpha = 0.08f;

                    // 四角加强科技感直角高光卡口
                    bool inCorner = (x < 12 || x >= size - 12) && (y < 12 || y >= size - 12);
                    if (inCorner && dist <= 3) alpha = Math.Max(alpha, 0.95f);

                    pixels[y * size + x] = new Color32(255, 255, 255, ToByte(alpha));
                }
            }

            WritePng(HoloBorderSpritePath, size, pixels);
        }

        private static void ConfigureHoloBorderImporter()
        {
            if (!(AssetImporter.GetAtPath(HoloBorderSpritePath) is TextureImporter ti)) return;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spriteBorder = new Vector4(16f, 16f, 16f, 16f);
            ti.sRGBTexture = true;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }
    }
}
