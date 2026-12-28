using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.Dawn.EditorTools
{
    public static class OrbitBuild
    {
        const string Scene="Assets/_Project/Scenes/MainStation.unity";
        const string Orbit="Assets/_Project/Dawn/Resources/Orbit/";

        static string ReadSlot()
        {
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-orbitOut");
            string slot=index>=0 && index+1<args.Length?args[index+1]:DateTime.Now.ToString("MMdd_HHmm");
            if(slot.Length<1 || slot.Length>56 || !slot.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'))
                throw new ArgumentException("Invalid build subdirectory");
            return slot;
        }

        static string[] ValidateProject(bool android=false)
        {
            string[] scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray();
            if(scenes.Length!=1 || scenes[0]!=Scene) throw new Exception("Expected only MainStation.");
            var current=EditorSceneManager.OpenScene(Scene);
            int broken=0;
            foreach(var root in current.GetRootGameObjects())
                foreach(var t in root.GetComponentsInChildren<Transform>(true))
                    if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)
                    {
                        Debug.LogError("Missing component on "+t.name);
                        broken++;
                    }
            if(broken>0) throw new Exception("Fix missing scripts before packaging.");
            foreach(var kit in new[]{"Service","LifeScience","Expedition","Quarters","Passage","Truss","Crew","Handholds","Freight","Cooling"})
            {
                foreach(var detail in new[]{"","Lite"})
                {
                    var model=AssetDatabase.LoadAssetAtPath<GameObject>(Orbit+kit+detail+".fbx");
                    if(!model || model.GetComponentsInChildren<MeshFilter>(true).Length==0)
                        throw new Exception("Missing meshes "+kit+detail);
                    if(kit=="Service" && !model.GetComponentsInChildren<MeshFilter>(true).Any(m=>m.name=="PowerRocker"))
                        throw new Exception("No physical contactor in "+kit+detail);
                    if(kit=="Cooling")
                    {
                        var parts=model.GetComponentsInChildren<MeshFilter>(true);
                        foreach(var id in new[]{"CoolPanel","HeatFrame","HeatVane","HeatHinge","HeatGate","HeatBank","HeatSocket"})
                            if(!parts.Any(m=>m.name==id && m.sharedMesh))
                                throw new Exception("Missing cooling hardware "+id+detail);
                        var size=parts.Single(m=>m.name=="HeatVane").sharedMesh.bounds.size;
                        if(size.x<4.12f || size.x>4.24f || size.y>.14f || size.z>.04f)
                            throw new Exception("Radiator vane outside journal clearance "+detail+" "+size);
                        int wings=0;
                        foreach(var root in current.GetRootGameObjects())
                            wings+=root.GetComponentsInChildren<Transform>(true).Count(t=>t.name.StartsWith("Ext_Radiator_",StringComparison.Ordinal));
                        if(wings!=4) throw new Exception("Expected four original heat rejection surfaces, got "+wings);
                    }
                    if(kit=="Freight")
                    {
                        var parts=model.GetComponentsInChildren<MeshFilter>(true);
                        foreach(var id in new[]{"RmsCase","RmsSocket","RmsTray","RmsLatch","RmsCarrier","RmsSight","RmsGuide","RmsBoard","RmsJack","RmsShoe"})
                            if(!parts.Any(m=>m.name==id && m.sharedMesh))
                                throw new Exception("Missing freight hardware "+id+detail);
                    }
                    if(kit=="Handholds")
                    {
                        var holds=model.GetComponentsInChildren<MeshFilter>(true);
                        if(holds.Length!=12 || !AssetDatabase.LoadAssetAtPath<Texture2D>(Orbit+"RailMarks.png"))
                            throw new Exception("Incomplete numbered rail kit "+detail);
                        for(int i=1;i<=12;i++)
                        {
                            var mf=holds.Single(h=>h.name=="Hold"+i.ToString("D2"));
                            var bounds=mf.sharedMesh.bounds;
                            if(bounds.size.y<.50f || bounds.size.y>1.01f || bounds.size.x>.15f ||
                                bounds.size.z<.12f || bounds.size.z>.17f || Mathf.Abs(bounds.center.z)<.03f)
                                throw new Exception("Check axis and metre scale for "+mf.name+detail+" "+bounds);
                        }
                    }
                }
            }
            foreach(var file in new[]{"CabinStrip","OrbitDiscs","OrbitalHorizon","PvLaminate","VisorUIOverlay","VisorTMPOverlay"})
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(Orbit+file+".shader");
                if(!shader) throw new Exception("Missing shader "+file);
                if(ShaderUtil.ShaderHasError(shader))
                    throw new Exception("Broken shader "+file+" "+string.Join(" | ",ShaderUtil.GetShaderMessages(shader).Select(s=>s.line+" "+s.message)));
            }
            var dem=AssetDatabase.LoadAssetAtPath<Texture2D>(Orbit+"ldem_4_uint.tif");
            var lroc=AssetDatabase.LoadAssetAtPath<Texture2D>(Orbit+"lroc_color_2k.jpg");
            var demImporter=(TextureImporter)AssetImporter.GetAtPath(Orbit+"ldem_4_uint.tif");
            var colourImporter=(TextureImporter)AssetImporter.GetAtPath(Orbit+"lroc_color_2k.jpg");
            // Validate the importer as well as the native texture to catch colour-space overrides.
            int expectW=android?1024:2048, expectH=android?512:1024;
            if(!dem || !lroc || !demImporter || !colourImporter || dem.width!=1440 || dem.height!=720 || dem.format!=TextureFormat.R16 || demImporter.sRGBTexture ||
                lroc.width!=expectW || lroc.height!=expectH || !colourImporter.sRGBTexture)
                throw new Exception($"Invalid lunar data import {dem?.format} {demImporter?.sRGBTexture} {lroc?.width} × {lroc?.height} {colourImporter?.sRGBTexture}");
            Debug.Log("[OrbitBuild] LRO colour "+lroc.format+" LOLA "+dem.format);
            var title=AssetDatabase.LoadAssetAtPath<Shader>(Orbit+"FirstLight.shader");
            var ship=AssetDatabase.LoadAssetAtPath<Texture2D>(Orbit+"Aurora.png");
            if(!title || ShaderUtil.ShaderHasError(title) || !ship || ship.width<2000)
                throw new Exception("Missing title foreground or invalid Earth shader.");
            Debug.Log("[OrbitBuild] No missing scripts in the enabled scene. All flight kits present.");
            return scenes;
        }

        // Command line only. Never replace an earlier release or build in an arbitrary directory.
        public static void Windows()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode");
            string slot=ReadSlot();
            string dest="Builds/"+slot;
            if(File.Exists(Path.Combine(dest,"SpaceStationVR.exe"))) throw new IOException("Choose a fresh output name");
            string[] scenes=ValidateProject();
            Directory.CreateDirectory(dest);
            var recipe=new BuildPlayerOptions{
                scenes=scenes,
                locationPathName=dest+"/SpaceStationVR.exe",
                target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.StrictMode
            };
            var summary=BuildPipeline.BuildPlayer(recipe).summary;
            string outcome=$"{summary.result} | {summary.totalSize} bytes | {summary.totalErrors} errors | {summary.totalWarnings} warnings | {summary.totalTime}";
            File.WriteAllText(dest+"/build.txt",outcome+"\n"+Application.unityVersion+"\n"+Scene);
            Debug.Log("[OrbitBuild] "+outcome);
            if(summary.result!=BuildResult.Succeeded || summary.totalErrors>0) throw new Exception(outcome);
        }

        // Command line PICO Neo 3 ARM64 IL2CPP Release APK build. Never overwrites existing APKs.
        public static void Android()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode");
            string slot=ReadSlot();
            string dest="Builds/"+slot;
            string apkPath=Path.Combine(dest,slot+".apk");
            if(File.Exists(apkPath)) throw new IOException("Choose a fresh output name");
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)
            {
                if(!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android))
                    throw new Exception("Failed to switch build target to Android");
            }
            string[] scenes=ValidateProject(true);
            var pxrAsset=AssetDatabase.LoadMainAssetAtPath("Assets/XR/Settings/PXR_Settings.asset");
            if(!pxrAsset) throw new Exception("PXR_Settings.asset missing");
            var pxrSo=new SerializedObject(pxrAsset);
            var stereoProp=pxrSo.FindProperty("stereoRenderingModeAndroid");
            if(stereoProp==null || stereoProp.enumNames[stereoProp.enumValueIndex]!="Multiview")
                throw new Exception("Expected PXR Multiview stereo rendering mode");
            if(!EditorBuildSettings.TryGetConfigObject("Unity.XR.PXR.Settings",out ScriptableObject _))
                EditorBuildSettings.AddConfigObject("Unity.XR.PXR.Settings",pxrAsset,true);
            if(PlayerSettings.colorSpace!=ColorSpace.Linear)
                throw new Exception("Expected Linear color space");
            if(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)!=ScriptingImplementation.IL2CPP)
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            if(PlayerSettings.Android.targetArchitectures!=AndroidArchitecture.ARM64)
                PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            if((int)PlayerSettings.Android.minSdkVersion<29)
                PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)29;
            // Use highest installed Android SDK if pinned API 33 is absent on this host.
            PlayerSettings.Android.targetSdkVersion=AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.Vulkan,GraphicsDeviceType.OpenGLES3});
            EditorUserBuildSettings.development=false;
            EditorUserBuildSettings.buildAppBundle=false;
            EditorUserBuildSettings.androidBuildSystem=AndroidBuildSystem.Gradle;
            EditorUserBuildSettings.androidBuildSubtarget=MobileTextureSubtarget.ASTC;

            Directory.CreateDirectory(dest);
            var recipe=new BuildPlayerOptions{
                scenes=scenes,
                locationPathName=apkPath,
                target=BuildTarget.Android,
                targetGroup=BuildTargetGroup.Android,
                options=BuildOptions.StrictMode
            };
            var summary=BuildPipeline.BuildPlayer(recipe).summary;
            long apkBytes=File.Exists(apkPath)?new FileInfo(apkPath).Length:0;
            string sha="";
            if(apkBytes>0)
            {
                using(var sha256=SHA256.Create())
                using(var fs=File.OpenRead(apkPath))
                    sha=BitConverter.ToString(sha256.ComputeHash(fs)).Replace("-","").ToLowerInvariant();
            }
            string appId=PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string outcome=$"{summary.result} | apk={apkBytes} bytes ({apkBytes/1048576.0:F2} MB) | {summary.totalErrors} errors | {summary.totalWarnings} warnings | {summary.totalTime}";
            File.WriteAllText(Path.Combine(dest,"build_android.txt"),
                outcome+"\n"+
                $"apk={apkPath}\nsha256={sha}\npackage={appId}\n"+
                $"minSdk={(int)PlayerSettings.Android.minSdkVersion} targetSdk={PlayerSettings.Android.targetSdkVersion} arch={PlayerSettings.Android.targetArchitectures} backend=IL2CPP stereo=Multiview\n"+
                $"unity={Application.unityVersion}\nscene={Scene}\n");
            Debug.Log("[OrbitBuild.Android] "+outcome+" sha256="+sha);
            if(summary.result!=BuildResult.Succeeded || summary.totalErrors>0 || apkBytes<=0)
                throw new Exception(outcome);
        }
    }
}