using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.Stage5
{
    internal static class Stage5Surface
    {
        static readonly System.Collections.Generic.Dictionary<string, Material> Cache = new System.Collections.Generic.Dictionary<string, Material>();

        public static Material PaintWarm => Get("S5_Paint_Warm");
        public static Material PaintCool => Get("S5_Paint_Cool");
        public static Material Brushed => Get("S5_Brushed");
        public static Material Titanium => Get("S5_Titanium");
        public static Material DarkMetal => Get("S5_DarkMetal");
        public static Material Rubber => Get("S5_Rubber");
        public static Material Fabric => Get("S5_Fabric");
        public static Material SoftWall => Get("S5_SoftWall");
        public static Material WhiteCloth => Get("S5_WhiteCloth");
        public static Material GoldFoil => Get("S5_GoldFoil");
        public static Material SolarPanel => Get("S5_SolarPanel");
        public static Material Copper => Get("S5_Copper");
        public static Material Ceramic => Get("S5_Ceramic");
        public static Material AmberGlow => Get("S5_AmberGlow", new Color(1f, .48f, .08f), 2.1f);
        public static Material CyanGlow => Get("S5_CyanGlow", new Color(.16f, .72f, .92f), 2.4f);
        public static Material WarmGlow => Get("S5_WarmGlow", new Color(1f, .73f, .42f), 2.0f);
        public static Material LampLens => Get("S5_LampLens", new Color(1f, .68f, .38f), .62f);
        public static Material RedGlow => Get("S5_RedGlow", new Color(1f, .12f, .08f), 2.2f);
        public static Material GreenGlow => Get("S5_GreenGlow", new Color(.20f, .95f, .44f), 2.3f);
        public static Material WearDecal => Get("S5_WearDecal", Color.white, 0f, true);

        static Material Get(string name) => Get(name, Color.white, 0f, false);

        static Material Get(string name, Color fallbackColor, float emission, bool transparent = false)
        {
            if (Cache.TryGetValue(name, out var cached) && cached) return cached;
            var asset = Resources.Load<Material>("Stage5/" + name);
            if (asset)
            {
                Cache[name] = asset;
                return asset;
            }

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { name = name };
            m.SetColor("_BaseColor", fallbackColor);
            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", fallbackColor * emission);
            }
            Cache[name] = m;
            return m;
        }
    }
}
