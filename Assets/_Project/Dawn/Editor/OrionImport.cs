using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class OrionImport
{
    const string Path="Assets/_Project/Dawn/Resources/Orion/";
    public static void Build()
    {
        foreach(var id in new[]{"Normal","Mask"}){
            var importer=(TextureImporter)AssetImporter.GetAtPath(Path+"Orion_"+id+".png");
            if(id=="Normal") importer.textureType=TextureImporterType.NormalMap;
            importer.sRGBTexture=false;
            importer.SaveAndReimport();
        }
        var mat=AssetDatabase.LoadAssetAtPath<Material>(Path+"SuitSurface.mat");
        if(!mat){
            mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat,Path+"SuitSurface.mat");
        }
        mat.SetTexture("_BaseMap",Resources.Load<Texture2D>("Orion/Orion_Albedo"));
        mat.SetTexture("_BumpMap",Resources.Load<Texture2D>("Orion/Orion_Normal"));
        mat.SetTexture("_MetallicGlossMap",Resources.Load<Texture2D>("Orion/Orion_Mask"));
        mat.SetFloat("_BumpScale",.45f);
        mat.SetFloat("_Smoothness",.85f);
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        foreach(var n in new[]{"Glove_Indoor_L","Glove_Indoor_R","EVA_Glove_L","EVA_Glove_R"}){
            var a=Resources.Load<GameObject>("Orion/"+n);
            var go=Object.Instantiate(a);
            var mesh=go.GetComponentInChildren<SkinnedMeshRenderer>();
            var clip=Resources.LoadAll<AnimationClip>("Orion/"+n).First(c=>!c.name.StartsWith("__"));
            foreach(float t in new[]{0f,.5f,1f}){
                clip.SampleAnimation(go,clip.length*t);
                var finger=go.GetComponentsInChildren<Transform>().First(x=>x.name.Contains("Middle_3"));
                Debug.Log("ORION "+n+" "+go.transform.eulerAngles+" "+finger.position.ToString("F4")+" "+mesh.bounds);
            }
            Object.DestroyImmediate(go);
        }
        var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
        foreach(var t in scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true))){
            if(System.Text.RegularExpressions.Regex.IsMatch(t.name,@"^(Left Controller|Right Controller|EVA_Suit_Display|EVA_Helmet_Prop|EVA_Glove_.|EVA_FP_GloveMount_.|Poke Point|Cylinder|Move|Grab Move|Prop_BatteryCell|Prop_O2Filter|Prop_SpacePlantBox|Station_HoloTerminal|Panel_HUD|Text_Progress|Text_Timer)$"))
                Debug.Log("ORION "+t.name+" "+t.position+" "+t.eulerAngles+" parent "+t.parent?.name+" "+string.Join(",",t.GetComponents<Component>().Where(x=>x).Select(x=>x.GetType().Name)));
        }
    }
}
