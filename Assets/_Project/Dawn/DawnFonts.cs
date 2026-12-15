using TMPro;
using UnityEngine.TextCore.LowLevel;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // One runtime atlas shared by every Dawn overlay so dynamic Chinese glyphs do not dirty the EVA font asset.
    internal static class DawnFonts
    {
        static TMP_FontAsset font;
        static bool looked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { font=null; looked=false; }

        public static TMP_FontAsset Get()
        {
            if (font) return font;
            if (!looked)
            {
                looked = true;
                var face = Resources.Load<Font>("Orbit/OrbitalSansSC");
                if(face)
                {
                    font=TMP_FontAsset.CreateFontAsset(face,64,7,GlyphRenderMode.SDFAA,2048,2048,AtlasPopulationMode.Dynamic,true);
                    if(font)
                    {
                        font.name="Orbital Sans SC Runtime";
                        font.fallbackFontAssetTable=new System.Collections.Generic.List<TMP_FontAsset>();
                        foreach(var fallback in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                        {
                            if(!fallback || fallback.name!="EVA_SimHei_Dynamic_SDF" || !fallback.sourceFontFile) continue;
                            var backup=TMP_FontAsset.CreateFontAsset(fallback.sourceFontFile);
                            if(backup) font.fallbackFontAssetTable.Add(backup);
                            break;
                        }
                        return font;
                    }
                }
                foreach (var candidate in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (!candidate || candidate.name != "EVA_SimHei_Dynamic_SDF") continue;
                    if (!candidate.sourceFontFile) continue;
                    font = TMP_FontAsset.CreateFontAsset(candidate.sourceFontFile);
                    if (font) font.name = "Dawn_Runtime_SDF";
                    break;
                }
            }
            if (!font) font = TMP_Settings.defaultFontAsset;
            return font;
        }

        public static TMP_Text Label(Transform parent, string name, float width, float height, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = Get();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = true;
            text.raycastTarget = false;
            text.color = new Color(1f, .93f, .82f, 1f);
            var rect = text.rectTransform;
            rect.sizeDelta = new Vector2(width, height);
            return text;
        }

        public static Canvas WorldCanvas(Transform parent, Vector3 position, Quaternion rotation, float width, float height)
        {
            var canvas = new GameObject("Dawn_Canvas", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.transform.SetParent(parent, true);
            canvas.transform.SetPositionAndRotation(position, rotation);
            canvas.transform.localScale = Vector3.one * .001f;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            return canvas;
        }

        public static void SortShared(TMP_Text text)
        {
            var renderer = text.GetComponent<Renderer>();
            if (renderer != null) renderer.sortingOrder = 10;
        }
    }
}
