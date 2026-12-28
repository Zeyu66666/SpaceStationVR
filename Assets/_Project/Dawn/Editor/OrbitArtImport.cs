using UnityEditor;
using UnityEngine;

namespace SpaceStationVR.Dawn.EditorTools
{
    // Limit import changes to the new hardware. Runtime meshes carry two UV sets and paint.
    sealed class OrbitArtImport : AssetPostprocessor
    {
        const string AssetsRoot="Assets/_Project/Dawn/Resources/Orbit/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(AssetsRoot) || assetPath.EndsWith("FlightDeck.fbx")) return;
            var f=(ModelImporter)assetImporter;
            f.materialImportMode=ModelImporterMaterialImportMode.None;
            f.importAnimation=false;
            f.animationType=ModelImporterAnimationType.None;
            f.importCameras=false;
            f.importLights=false;
            f.importNormals=ModelImporterNormals.Import;
            f.importTangents=ModelImporterTangents.None;
            f.generateSecondaryUV=false;
            f.isReadable=false;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(AssetsRoot)) return;
            var t=(TextureImporter)assetImporter;
            bool grain=assetPath.EndsWith("Grain.png");
            t.sRGBTexture=!grain;
            t.textureCompression=TextureImporterCompression.CompressedHQ;
            t.alphaSource=TextureImporterAlphaSource.None;
            t.mipmapEnabled=true;
            t.anisoLevel=grain ? 8 : 8;
            if (grain) t.mipMapBias=-0.25f;
            t.wrapMode=grain ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.filterMode=FilterMode.Trilinear;
            if(assetPath.EndsWith("ldem_4_uint.tif"))
            {
                // LOLA is a linear 16-bit height field. Do not quantise, gamma-correct
                // or rescale it: the optical relief gradient uses the source grid spacing.
                t.sRGBTexture=false;
                t.npotScale=TextureImporterNPOTScale.None;
                t.mipmapEnabled=false;
                t.anisoLevel=1;
                t.filterMode=FilterMode.Bilinear;
                t.textureCompression=TextureImporterCompression.Uncompressed;
                foreach(string target in new[]{"Standalone","Android"})
                {
                    var height=t.GetPlatformTextureSettings(target);
                    height.overridden=true;
                    height.maxTextureSize=2048;
                    height.format=TextureImporterFormat.R16;
                    t.SetPlatformTextureSettings(height);
                }
                return;
            }
            if(assetPath.EndsWith("Instruments.png"))
            {
                t.alphaSource=TextureImporterAlphaSource.FromInput;
                t.alphaIsTransparency=true;
                t.textureCompression=TextureImporterCompression.Uncompressed;
                t.maxTextureSize=2048;
                var mobile=t.GetPlatformTextureSettings("Android");
                mobile.overridden=true;
                mobile.maxTextureSize=2048;
                mobile.format=TextureImporterFormat.ASTC_4x4;
                t.SetPlatformTextureSettings(mobile);
            }
            if(assetPath.EndsWith("Aurora.png"))
            {
                t.alphaSource=TextureImporterAlphaSource.FromInput;
                t.alphaIsTransparency=true;
                t.npotScale=TextureImporterNPOTScale.None;
                t.maxTextureSize=4096;
                var mobile=t.GetPlatformTextureSettings("Android");
                mobile.overridden=true;
                mobile.maxTextureSize=2048;
                mobile.format=TextureImporterFormat.ASTC_6x6;
                t.SetPlatformTextureSettings(mobile);
            }
            if (assetPath.Contains("/Atlas_"))
            {
                bool clouds=assetPath.EndsWith("clouds.jpg");
                bool night=assetPath.EndsWith("nightmap.jpg");
                t.wrapMode=TextureWrapMode.Repeat;
                t.sRGBTexture=!clouds;
                t.maxTextureSize=night ? 4096 : 8192;
                t.textureCompression=TextureImporterCompression.CompressedHQ;
                t.anisoLevel=16;
                t.mipMapBias=-0.5f;
                // Unity 2022 LTS accepts ASTC RGB on Android. Sample cloud density from .r.
                t.textureType=TextureImporterType.Default;
                t.wrapModeV=TextureWrapMode.Clamp;
                var a=t.GetPlatformTextureSettings("Android");
                a.overridden=true;
                a.maxTextureSize=night ? 4096 : 8192;
                a.format=TextureImporterFormat.ASTC_4x4;
                a.compressionQuality=100;
                t.SetPlatformTextureSettings(a);
            }
        }
    }
}