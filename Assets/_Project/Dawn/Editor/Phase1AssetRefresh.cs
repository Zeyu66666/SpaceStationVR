using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SpaceStationVR.Integration.EditorTools;

namespace SpaceStationVR.Dawn.EditorTools
{
    /// <summary>
    /// Phase 1 headless asset refresh:
    /// 1) Verifies URP-Renderer postProcessData binding;
    /// 2) Rebuilds MainStation_VolumeProfile cleanly (removes null component slots);
    /// 3) Regenerates crisp deep-space skybox & crinkled metallic Kapton MLI foil textures + materials.
    /// </summary>
    public static class Phase1AssetRefresh
    {
        private const string RendererPath = "Assets/Settings/URP-Renderer.asset";
        private const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
        private const string VolumeProfilePath = "Assets/_Project/Art_Blender/Materials/MainStation_VolumeProfile.asset";
        private const string MliMaterialPath = "Assets/_Project/Art_Blender/Materials/Mat_Ext_MLI_Gold.mat";
        private const string SkyboxMaterialPath = "Assets/_Project/Integration/Materials/Mat_SpaceSkybox_Museum.mat";

        [MenuItem("Tools/SpaceStationVR/Restore 1216 Photographic Materials")]
        public static void Restore1216()
        {
            MuseumPBRTextureGenerator.RegenerateMLIAndSkybox();
            var mli = AssetDatabase.LoadAssetAtPath<Material>(MliMaterialPath);
            if (mli != null)
            {
                if (mli.HasProperty("_BaseColor")) mli.SetColor("_BaseColor", new Color(0.98f, 0.72f, 0.16f, 1f));
                if (mli.HasProperty("_EmissionColor")) mli.SetColor("_EmissionColor", new Color(0.055f, 0.032f, 0.004f, 1f));
                if (mli.HasProperty("_Metallic")) mli.SetFloat("_Metallic", 0.62f);
                if (mli.HasProperty("_Smoothness")) mli.SetFloat("_Smoothness", 0.68f);
                if (mli.HasProperty("_BumpScale")) mli.SetFloat("_BumpScale", 0.72f);
                if (mli.HasProperty("_TriplanarScale")) mli.SetFloat("_TriplanarScale", 1.15f);
                EditorUtility.SetDirty(mli);
            }

            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            if (sky != null)
            {
                if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", new Color(0.48f, 0.50f, 0.54f, 1f));
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.0f);
                EditorUtility.SetDirty(sky);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[Phase1AssetRefresh] Restored bit-exact 1216 photographic MLI gold foil and deep-space skybox.");
        }

        private static void FixRendererPostProcessData()
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData == null)
                throw new InvalidOperationException("Missing URP renderer data: " + RendererPath);

            if (rendererData.postProcessData == null)
            {
                var ppData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
                if (ppData == null)
                    throw new InvalidOperationException("Missing URP PostProcessData: " + PostProcessDataPath);
                rendererData.postProcessData = ppData;
                EditorUtility.SetDirty(rendererData);
                Debug.Log("[Phase1AssetRefresh] Bound URP PostProcessData cleanly.");
            }
        }

        private static void RebuildVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
                throw new InvalidOperationException("Missing VolumeProfile: " + VolumeProfilePath);

            // Purge any dangling null slots from earlier editor writes
            profile.components.RemoveAll(c => c == null);

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(1.08f);
            bloom.intensity.Override(0.28f);
            bloom.scatter.Override(0.62f);
            bloom.clamp.Override(65472f);
            bloom.highQualityFiltering.Override(true);
            bloom.maxIterations.Override(6);
            EditorUtility.SetDirty(bloom);

            var tone = GetOrAdd<Tonemapping>(profile);
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);
            EditorUtility.SetDirty(tone);

            var colorAdj = GetOrAdd<ColorAdjustments>(profile);
            colorAdj.active = true;
            colorAdj.postExposure.Override(0.08f);
            colorAdj.contrast.Override(10f);
            colorAdj.saturation.Override(8f);
            colorAdj.colorFilter.Override(Color.white);
            EditorUtility.SetDirty(colorAdj);

            var vignette = GetOrAdd<Vignette>(profile);
            vignette.active = true;
            vignette.color.Override(new Color(0.01f, 0.02f, 0.04f, 1f));
            vignette.intensity.Override(0.12f);
            vignette.smoothness.Override(0.48f);
            vignette.rounded.Override(true);
            EditorUtility.SetDirty(vignette);

            EditorUtility.SetDirty(profile);
            Debug.Log("[Phase1AssetRefresh] VolumeProfile rebuilt with " + profile.components.Count + " valid components.");
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var existing) && existing != null) return existing;
            var added = profile.Add<T>(true);
            if (!AssetDatabase.IsSubAsset(added))
                AssetDatabase.AddObjectToAsset(added, profile);
            return added;
        }

        private static void UpdateMaterials()
        {
            var mli = AssetDatabase.LoadAssetAtPath<Material>(MliMaterialPath);
            if (mli != null)
            {
                if (mli.HasProperty("_BaseColor")) mli.SetColor("_BaseColor", new Color(1.0f, 0.84f, 0.38f, 1f));
                if (mli.HasProperty("_Metallic")) mli.SetFloat("_Metallic", 0.78f);
                if (mli.HasProperty("_Smoothness")) mli.SetFloat("_Smoothness", 0.72f);
                if (mli.HasProperty("_BumpScale")) mli.SetFloat("_BumpScale", 0.88f);
                if (mli.HasProperty("_TriplanarScale")) mli.SetFloat("_TriplanarScale", 1.35f);
                EditorUtility.SetDirty(mli);
            }

            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            if (sky != null)
            {
                if (sky.HasProperty("_Tint")) sky.SetColor("_Tint", new Color(0.72f, 0.78f, 0.86f, 1f));
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.05f);
                EditorUtility.SetDirty(sky);
            }
        }
    }
}
