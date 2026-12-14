using UnityEngine;
using UnityEditor;
using System.Linq;
public static class DawnVerify {
 public static void Check(){
 const string path="Assets/_Project/Dawn/Resources/Dawn/";
 var mat=AssetDatabase.LoadAssetAtPath<Material>(path+"DawnSurface.mat");
 if (!mat) {
 mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
 mat.SetTexture("_BaseMap",Resources.Load<Texture2D>("Dawn/DawnAtlas"));
 mat.SetFloat("_Smoothness",.31f);
 mat.SetFloat("_Cull",0f);
 AssetDatabase.CreateAsset(mat,path+"DawnSurface.mat");
 }
 var go=Object.Instantiate(Resources.Load<GameObject>("Dawn/DawnSet"));
 foreach(var r in go.GetComponentsInChildren<Renderer>()){
 var mesh=r is SkinnedMeshRenderer sk?sk.sharedMesh:r.GetComponent<MeshFilter>().sharedMesh;
 Debug.Log("DAWN "+r.name+" "+r.transform.position.ToString("F4")+" "+r.bounds+" "+mesh.blendShapeCount+" "+mesh.triangles.Length/3);
 }
 Object.DestroyImmediate(go);
 }
}
