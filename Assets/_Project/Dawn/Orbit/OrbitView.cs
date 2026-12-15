using System.Collections.Generic;
using SpaceStationVR.Stage5;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace SpaceStationVR.Dawn
{
    // All values are in the local coordinate system of a world-space cockpit canvas.
    internal static class OrbitView
    {
        public static readonly Color Paper = Hex(0xF3F6EE), Sky = Hex(0x99CBDC), Ice = Hex(0x5FE4EC),
            Gold = Hex(0xFFC361), Mint = Hex(0x8FF2B3), Coral = Hex(0xFF8968), Ink = Hex(0x091523),
            Slate = Hex(0x172D41), Tile = Hex(0x21415A), Muted = Hex(0x66859A);

        public static Color Hex(int hex, float alpha = 1f) =>
            new Color(((hex >> 16) & 255)/255f, ((hex >> 8) & 255)/255f, (hex & 255)/255f, alpha);

        public static RectTransform Rect(Transform root, string id, float x, float y, float w, float h, float depth = 0)
        {
            var rect = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
            rect.SetParent(root, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition3D = new Vector3(x, y, depth);
            return rect;
        }

        public static Image Box(Transform root, string id, float x, float y, float w, float h, Color color, float depth = 0)
        {
            var image = Rect(root, id, x, y, w, h, depth).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        public static TMP_Text Text(Transform root, string id, string message, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var t = DawnFonts.Label(root, id, w, h, size);
            t.rectTransform.anchoredPosition = new Vector2(x,y);
            t.raycastTarget = false;
            t.alignment = align;
            t.color = color;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMin = size*.72f;
            t.fontSizeMax = size;
            t.text = message;
            return t;
        }

        public static Transform Model(string name, Transform parent, Vector3 local, Quaternion rot)
        {
            var asset = Resources.Load<GameObject>("Orbit/FlightDeck");
            if (!asset) { Debug.LogError("[Orbit] FlightDeck.fbx is missing"); return null; }
            foreach (var source in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                if (source.name != name) continue;
                var part = new GameObject("Orbit_" + name, typeof(MeshFilter), typeof(MeshRenderer));
                var t = part.transform;
                t.SetParent(parent, false);
                t.localPosition = local;
                // The exported mesh's front is +Z. Canvas faces -Z, with +Y up.
                t.localRotation = rot * Quaternion.Euler(0,180,0);
                part.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                var r = part.GetComponent<MeshRenderer>();
                var materials = source.GetComponent<Renderer>().sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = Surface(materials[i] ? materials[i].name : "");
                r.sharedMaterials = materials;
                r.shadowCastingMode = ShadowCastingMode.Off;
                return t;
            }
            Debug.LogError("[Orbit] Unknown flight deck part " + name);
            return null;
        }

        static readonly Dictionary<string, Material> finishes = new Dictionary<string, Material>();
        static Material Surface(string name)
        {
            switch (name)
            {
                case "Orb_Ivory": return Stage5Surface.PaintWarm;
                case "Orb_Aluminium": return Stage5Surface.Brushed;
                case "Orb_Soft": return Stage5Surface.Rubber;
                case "Orb_Graphite": return Stage5Surface.DarkMetal;
            }

            if (finishes.TryGetValue(name, out var cached) && cached) return cached;
            int value;
            switch (name)
            {
                case "Orb_Ochre": value = 0xFF942B; break;
                case "Orb_Sprout": value = 0x93D245; break;
                case "Orb_Stem": value = 0x85BD39; break;
                case "Orb_Vein": value = 0xBBDE67; break;
                case "Orb_Frond": value = 0x36AE61; break;
                default: value = 0x0C1723; break;
            }
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) {name = name + "_Runtime"};
            m.SetColor("_BaseColor", Hex(value));
            m.SetFloat("_Smoothness", name == "Orb_Ink" ? .15f : .38f);
            if (name != "Orb_Ink" && name != "Orb_Ochre")
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Hex(value).linear * .16f);
            }
            finishes[name] = m;
            return m;
        }
    }
}