using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceStationVR.Dawn.EditorTools
{
    public static class OrbitBuild
    {
        const string Scene="Assets/_Project/Scenes/MainStation.unity";
        const string Orbit="Assets/_Project/Dawn/Resources/Orbit/";

        // Command line only. Never replace an earlier release or build in an arbitrary directory.
        public static void Windows()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode");
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-orbitOut");
            string slot=index>=0 && index+1<args.Length?args[index+1]:DateTime.Now.ToString("MMdd_HHmm");
            if(slot.Length<1 || slot.Length>56 || !slot.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'))
                throw new ArgumentException("Invalid build subdirectory");
            string dest="Builds/"+slot;
            if(File.Exists(Path.Combine(dest,"SpaceStationVR.exe"))) throw new IOException("Choose a fresh output name");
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
            foreach(var kit in new[]{"Service","LifeScience","Expedition","Quarters","Passage","Truss","Crew","Handholds"})
            {
                foreach(var detail in new[]{"","Lite"})
                {
                    var model=AssetDatabase.LoadAssetAtPath<GameObject>(Orbit+kit+detail+".fbx");
                    if(!model || model.GetComponentsInChildren<MeshFilter>(true).Length==0)
                        throw new Exception("Missing meshes "+kit+detail);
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
            var title=AssetDatabase.LoadAssetAtPath<Shader>(Orbit+"FirstLight.shader");
            var ship=AssetDatabase.LoadAssetAtPath<Texture2D>(Orbit+"Aurora.png");
            if(!title || ShaderUtil.ShaderHasError(title) || !ship || ship.width<2000)
                throw new Exception("Missing title foreground or invalid Earth shader.");
            Debug.Log("[OrbitBuild] No missing scripts in the enabled scene. All flight kits present.");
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
    }
}