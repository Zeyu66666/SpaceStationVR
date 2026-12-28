using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceStationVR.Dawn.EditorTools
{
    /// <summary>Compile selected PICO variants without changing the active project target.
    /// A compiler check cannot measure headset performance, optics or driver behaviour.</summary>
    public static class OrbitMobileCheck
    {
        const string Root="Assets/_Project/Dawn/Resources/Orbit/";
        // Unity 2022.3 packs two SMOL-V programs into the Vulkan pass, with offset/size
        // pairs after the format word. GLSL has separate guarded entry points in one string.
        static bool CompletePair(ShaderCompilerPlatform api,byte[] code,bool stereo)
        {
            if(code==null || code.Length<20) return false;
            if(api==ShaderCompilerPlatform.GLES3x)
            {
                string source=System.Text.Encoding.UTF8.GetString(code);
                int fragment=source.IndexOf("#ifdef FRAGMENT",StringComparison.Ordinal);
                if(fragment<=0) return false;
                string vertex=source.Substring(0,fragment);
                return vertex.Contains("#ifdef VERTEX") && vertex.Contains("void main(") &&
                    source.Substring(fragment).Contains("void main(") && (!stereo ||
                    vertex.Contains("GL_OVR_multiview2") && vertex.Contains("num_views = 2") &&
                    vertex.Contains("gl_ViewID_OVR"));
            }
            bool Module(int offset,int size) => offset>=20 && size>24 && offset<=code.Length-size &&
                BitConverter.ToUInt32(code,offset)==0x534D4F4C;
            int a=BitConverter.ToInt32(code,4), n=BitConverter.ToInt32(code,8);
            int b=BitConverter.ToInt32(code,12), m=BitConverter.ToInt32(code,16);
            return Module(a,n) && Module(b,m) && (a+n<=b || b+m<=a);
        }

        public static void Compile()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode");
            var settings=AssetDatabase.LoadMainAssetAtPath("Assets/XR/Settings/PXR_Settings.asset");
            if(!settings) throw new Exception("PICO settings missing");
            var pxr=new SerializedObject(settings);
            var mode=pxr.FindProperty("stereoRenderingModeAndroid");
            if(mode==null || mode.enumNames[mode.enumValueIndex]!="Multiview" ||
                (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64)==0 ||
                PlayerSettings.colorSpace!=ColorSpace.Linear)
                throw new Exception("Expected ARM64, PXR Multiview and linear colour");
            Debug.Log("[MobileCheck] PXR Multiview ARM64 Linear. Android graphics APIs "+
                string.Join(", ",PlayerSettings.GetGraphicsAPIs(BuildTarget.Android)));
            int count=0,failed=0, calls=0;
            foreach(string file in new[]{"CabinStrip","FlightFinish","OrbitDiscs","OrbitalHorizon","PvLaminate",
                                        "VisorUIOverlay","VisorTMPOverlay"})
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(Root+file+".shader");
                if(!shader) throw new Exception("Missing "+file);
                var sub=ShaderUtil.GetShaderData(shader).GetSubshader(0);
                // Pass 1 is a one-off 2D offscreen plate. URP's borrowed shadow/depth
                // passes are not part of this test of the authored forward shaders.
                for(int i=0;i<(file=="OrbitDiscs"?2:1);i++)
                {
                    var pass=sub.GetPass(i);
                    var main=i==1?Array.Empty<string>():new[]{"STEREO_MULTIVIEW_ON"};
                    var choices=file=="FlightFinish" ? new[]{main,new[]{"STEREO_MULTIVIEW_ON","INSTANCING_ON",
                        "_ADDITIONAL_LIGHTS","_MAIN_LIGHT_SHADOWS_CASCADE","_SHADOWS_SOFT"}} : new[]{main};
                    foreach(var keywords in choices)
                    foreach(var api in new[]{ShaderCompilerPlatform.Vulkan,ShaderCompilerPlatform.GLES3x})
                    {
                        // Unity packs both stages together for these APIs. A successful
                        // Fragment call alone may legitimately return an empty byte array.
                        var id=$"{file}/{i} {api}"+(keywords.Length>1?" lit+instanced":"");
                        var vertex=pass.CompileVariant(ShaderType.Vertex,keywords,api,BuildTarget.Android);
                        var fragment=pass.CompileVariant(ShaderType.Fragment,keywords,api,BuildTarget.Android);
                        calls+=2;
                        var vs=pass.PreprocessVariant(ShaderType.Vertex,keywords,api,BuildTarget.Android,false);
                        bool views=i!=0 || (vs.Success && vs.PreprocessedCode.Contains("gl_ViewID"));
                        int bytes=(vertex.ShaderData?.Length??0)+(fragment.ShaderData?.Length??0);
                        bool paired=CompletePair(api,vertex.ShaderData,i==0);
                        bool ok=vertex.Success && fragment.Success && vs.Success && views && paired;
                        ++count;
                        if(!ok) ++failed;
                        Debug.Log($"[MobileCheck] {(ok?"PASS":"FAIL")} {id} vertex={vertex.Success} fragment={fragment.Success} "+
                            $"bytes={bytes} paired={paired} mode={(i==1?"optics":views?"multiview":"missing views")} "+
                            string.Join(" | ",vertex.Messages.Concat(fragment.Messages).Select(m=>m.message)));
                    }
                }
            }
            Debug.Log($"[MobileCheck] {count-failed}/{count} pass/API pairs passed ({calls} stage calls)");
            if(failed>0) throw new Exception("Android shader checks failed");
        }
    }
}
