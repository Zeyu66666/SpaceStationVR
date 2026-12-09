using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Interaction.EditorTools
{
    /// <summary>
    /// 成员 B 搭建工具共用的常量与小工具。
    /// </summary>
    internal static class BSetupShared
    {
        public const string InteractionRoot = "Assets/_Project/Interaction";
        public const string PrefabDir = InteractionRoot + "/Prefabs";
        public const string ScriptDir = InteractionRoot + "/Scripts";
        public const string MaterialDir = InteractionRoot + "/Materials";
        public const string TestScenePath = InteractionRoot + "/TestScene_B.unity";
        public const string InteriorModelPath = "Assets/_Project/Art_Blender/Models/SpaceStation_Interior.fbx";

        public const string DefaultInputActionsPath =
            "Assets/Samples/XR Interaction Toolkit/2.6.4/Starter Assets/XRI Default Input Actions.inputactions";

        public static void EnsureFolders()
        {
            EnsureFolder(PrefabDir);
            EnsureFolder(ScriptDir);
            AssetDatabase.Refresh();
        }

        private static void EnsureFolder(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder))
            {
                Directory.CreateDirectory(folder);
            }
        }

        /// <summary>按名称取交互层掩码；层不存在时返回 0 并给出可执行的提示。</summary>
        public static InteractionLayerMask MaskOf(string layerName)
        {
            var layer = InteractionLayerMask.NameToLayer(layerName);
            if (layer < 0)
            {
                Debug.LogWarning(
                    $"[B-Setup] 交互层 {layerName} 还没创建。请到 Project Settings → XR Interaction Toolkit → " +
                    "Interaction Layers 里新增 PowerPart / LifePart / BioPart 后再生成一次。");
                return 0;
            }

            return 1 << layer;
        }

        /// <summary>取或建一个 URP Lit 材质，避免每次生成都新建一堆重复材质。</summary>
        public static Material GetOrCreateMaterial(string name, Color color)
        {
            EnsureFolder(MaterialDir);
            var path = MaterialDir + "/" + name + ".mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
