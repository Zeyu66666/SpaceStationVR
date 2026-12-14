using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.Stage5.EditorTools
{
    public static class Stage5Installer
    {
        const string Root = "Assets/_Project/Stage5";
        const string Res = Root + "/Resources/Stage5";
        const string Tex = Root + "/Textures";
        const string Pbr = "Assets/_Project/Integration/Textures";

        [MenuItem("Tools/Stage5/Install Materials And Textures")]
        public static void Install()
        {
            Directory.CreateDirectory(Res);
            ConfigureTexture(Tex + "/Earth_Day_4K_LandMask.png", 4096, true, true, false);
            ConfigureTexture(Tex + "/Earth_Night_4K.png", 4096, true, true, false);
            ConfigureTexture(Tex + "/Earth_Clouds_4K.png", 4096, false, true, false);
            ConfigureTexture(Res + "/UI_Panel_Industrial.png", 256, false, false, true);
            ConfigureTexture(Res + "/UI_Button_Industrial.png", 256, false, false, true);
            ConfigureTexture(Res + "/UI_Grid_Fine.png", 256, false, false, true);
            ConfigureTexture(Res + "/UI_Icon_Warning.png", 128, false, false, true);
            ConfigureTexture(Res + "/Stage5_Wear_Atlas.png", 1024, false, true, true);
            ConfigureTexture(Pbr + "/S5_SoftFabric_AlbedoVar.png", 1024, true, true, false);
            ConfigureTexture(Pbr + "/S5_SoftFabric_Mask.png", 1024, false, true, false);
            ConfigureNormal(Pbr + "/S5_SoftFabric_Normal.png");

            Make("S5_Paint_Warm", new Color(.46f, .48f, .48f), .58f, .30f, "PBR_HullPanels", 1.2f, .95f);
            Make("S5_Paint_Cool", new Color(.35f, .39f, .41f), .68f, .34f, "PBR_HullPanels", 1.3f, 1.05f);
            Make("S5_Brushed", new Color(.38f, .41f, .44f), .90f, .48f, "PBR_BrushedMetal", 2.2f, 1.0f);
            Make("S5_Titanium", new Color(.31f, .34f, .37f), .88f, .40f, "PBR_BrushedMetal", 2.6f, .9f);
            Make("S5_DarkMetal", new Color(.045f, .052f, .059f), .82f, .42f, "PBR_BrushedMetal", 1.5f, 1.1f);
            Make("S5_Rubber", new Color(.030f, .033f, .036f), 0f, .10f, "PBR_RubberGrip", 3.4f, 1.0f);
            Make("S5_Fabric", new Color(.58f, .52f, .43f), 0f, .16f, "S5_SoftFabric", 1.6f, .55f);
            Make("S5_SoftWall", new Color(.46f, .43f, .39f), 0f, .10f, "S5_SoftFabric", 1.05f, .48f);
            Make("S5_WhiteCloth", new Color(.68f, .69f, .66f), 0f, .12f, "PBR_KevlarSuit", 3.2f, .45f);
            Make("S5_GoldFoil", new Color(.86f, .61f, .18f), .85f, .52f, "PBR_MLIGoldFoil", 2.4f, .8f);
            Make("S5_SolarPanel", new Color(.30f, .38f, .49f), .55f, .46f, "PBR_SolarPV", 1.1f, .8f);
            Make("S5_Copper", new Color(.56f, .27f, .11f), 1f, .58f, "PBR_BrushedMetal", 4.5f, .7f);
            Make("S5_Ceramic", new Color(.72f, .74f, .73f), .10f, .24f, "PBR_HullPanels", 1.3f, .9f);
            Glow("S5_AmberGlow", new Color(1f, .48f, .08f), 2.1f);
            Glow("S5_CyanGlow", new Color(.16f, .72f, .92f), 2.4f);
            Glow("S5_WarmGlow", new Color(1f, .73f, .42f), 2.0f);
            Glow("S5_RedGlow", new Color(1f, .12f, .08f), 2.2f);
            Glow("S5_GreenGlow", new Color(.20f, .95f, .44f), 2.3f);
            Glow("S5_LampLens", new Color(1f, .68f, .38f), .36f);

            MakeWear();
            SoftenQuiltAsset();
            MakeEarth();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Stage5] materials, 4K Earth maps and UI textures installed.");
        }

        static void ConfigureTexture(string path, int maxSize, bool sRgb, bool mip, bool uiAlpha)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null)
            {
                Debug.LogError("[Stage5] missing texture: " + path);
                return;
            }
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.crunchedCompression = false;
            imp.mipmapEnabled = mip;
            imp.anisoLevel = uiAlpha ? 1 : 8;
            imp.sRGBTexture = sRgb;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = uiAlpha;
            imp.wrapMode = uiAlpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = uiAlpha ? Mathf.Min(maxSize, 256) : maxSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
        }

        static void ConfigureNormal(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = TextureImporterType.NormalMap;
            imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.sRGBTexture = false;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.SaveAndReimport();
        }

        static Material Make(string name, Color color, float metallic, float smoothness, string set, float tile, float bump)
        {
            var shader = Shader.Find("StarInspector/MuseumTriplanarPBR");
            if (!shader) shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Res + "/" + name + ".mat");
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, Res + "/" + name + ".mat");
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetTexture("_DetailAlbedoMap", Load(Pbr + "/" + set + "_AlbedoVar.png"));
            mat.SetTexture("_DetailBumpMap", Load(Pbr + "/" + set + "_Normal.png"));
            mat.SetTexture("_DetailMaskMap", Load(Pbr + "/" + set + "_Mask.png"));
            mat.SetFloat("_TriplanarScale", tile);
            mat.SetFloat("_BumpScale", bump);
            mat.SetFloat("_AlbedoVarStrength", .30f);
            mat.SetFloat("_SmoothnessVarStrength", .28f);
            mat.SetFloat("_MetallicVarStrength", .14f);
            mat.SetFloat("_WearHighlight", .24f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Glow(string name, Color color, float strength)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Res + "/" + name + ".mat");
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, Res + "/" + name + ".mat");
            }
            mat.SetColor("_BaseColor", color);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * strength);
            mat.SetFloat("_Smoothness", .35f);
            EditorUtility.SetDirty(mat);
        }

        static void MakeWear()
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Res + "/S5_WearDecal.mat");
            if (!mat)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, Res + "/S5_WearDecal.mat");
            }
            mat.SetTexture("_BaseMap", Load(Res + "/Stage5_Wear_Atlas.png"));
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, .55f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
        }

        static void SoftenQuiltAsset()
        {
            Soften("Assets/_Project/Art_Blender/Materials/Mat_Quilted_Pad.mat", new Color(.46f, .43f, .39f), 1.05f);
            // The habitat wall material shared the same diamond normal; it is the dominant
            // surface in the sleep berth, so give it the same woven-cloth treatment.
            Soften("Assets/_Project/Art_Blender/Materials/Mat_Hab_Warm.mat", new Color(.46f, .43f, .39f), 1.18f);
        }

        static void Soften(string path, Color color, float tile)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) return;
            var shader = Shader.Find("StarInspector/MuseumTriplanarPBR");
            if (shader) mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", .10f);
            mat.SetTexture("_DetailAlbedoMap", Load(Pbr + "/S5_SoftFabric_AlbedoVar.png"));
            mat.SetTexture("_DetailBumpMap", Load(Pbr + "/S5_SoftFabric_Normal.png"));
            mat.SetTexture("_DetailMaskMap", Load(Pbr + "/S5_SoftFabric_Mask.png"));
            mat.SetFloat("_TriplanarScale", tile);
            mat.SetFloat("_BumpScale", .48f);
            mat.SetFloat("_AlbedoVarStrength", .72f);
            mat.SetFloat("_SmoothnessVarStrength", .20f);
            mat.SetFloat("_MetallicVarStrength", 0f);
            mat.SetFloat("_WearHighlight", .10f);
            EditorUtility.SetDirty(mat);
        }

        static void MakeEarth()
        {
            var shader = Shader.Find("StarInspector/EarthOrbitalSphere");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Res + "/S5_Earth_4K.mat");
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, Res + "/S5_Earth_4K.mat");
            }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", Load(Tex + "/Earth_Day_4K_LandMask.png"));
            mat.SetTexture("_NightMap", Load(Tex + "/Earth_Night_4K.png"));
            mat.SetTexture("_CloudMap", Load(Tex + "/Earth_Clouds_4K.png"));
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 1f));
            mat.SetFloat("_LonOffset", .45f);
            mat.SetFloat("_CloudCoverage", .48f);
            mat.SetFloat("_CloudSpeed", .014f);
            mat.SetFloat("_OceanSpecStrength", .50f);
            mat.SetFloat("_CityLightStrength", 2.15f);
            mat.SetFloat("_NightStrength", 1.35f);
            mat.SetFloat("_CloudMapStrength", 1.05f);
            mat.SetFloat("_RimStrength", .48f);
            EditorUtility.SetDirty(mat);

            var atmo = AssetDatabase.LoadAssetAtPath<Material>(Res + "/S5_EarthAtmosphere.mat");
            if (!atmo)
            {
                atmo = new Material(Shader.Find("StarInspector/EarthAtmosphereRim"));
                AssetDatabase.CreateAsset(atmo, Res + "/S5_EarthAtmosphere.mat");
            }
            atmo.SetColor("_RimColor", new Color(.22f, .58f, 1f, 1f));
            atmo.SetColor("_SunsetColor", new Color(1f, .43f, .18f, 1f));
            atmo.SetFloat("_RimPower", 3.5f);
            atmo.SetFloat("_RimIntensity", .76f);
            EditorUtility.SetDirty(atmo);
        }

        static Texture2D Load(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
