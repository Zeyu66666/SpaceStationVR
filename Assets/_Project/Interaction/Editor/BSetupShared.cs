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

        /// <summary>XRI Starter Assets 自带的 XR Origin (XR Rig) 预制体，B-1 用它搭底座。</summary>
        public const string StarterRigPrefabPath =
            "Assets/Samples/XR Interaction Toolkit/2.6.4/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

        /// <summary>XRI 的交互层配置文件（Project Settings → XR Interaction Toolkit 写的就是它）。</summary>
        public const string InteractionLayerSettingsPath =
            "Assets/XRI/Settings/Resources/InteractionLayerSettings.asset";

        /// <summary>成员 B 需要的三个交互层，顺序即创建顺序。</summary>
        public static readonly string[] RequiredInteractionLayers = { "PowerPart", "LifePart", "BioPart" };
        // The XRI 2.6.4 Starter Assets teleport rays use interaction layer 31.
        public const int TeleportationLayer = 1 << 31;

        /// <summary>
        /// 确保 PowerPart / LifePart / BioPart 三个交互层存在。
        /// XRI 的 InteractionLayerSettings 是 internal 类型，无法直接引用，
        /// 这里用 SerializedObject 操作它的 m_LayerNames 数组（等价于 Project Settings 里点 +）。
        /// </summary>
        public static void EnsureInteractionLayers()
        {
            var settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(InteractionLayerSettingsPath);
            if (settings == null)
            {
                Debug.LogWarning("[B-Setup] 没找到 " + InteractionLayerSettingsPath +
                                 "，交互层掩码会留空（插槽防呆失效），请手动在 Project Settings 里新建交互层。");
                return;
            }

            var so = new SerializedObject(settings);
            var names = so.FindProperty("m_LayerNames");
            if (names == null || !names.isArray)
            {
                Debug.LogWarning("[B-Setup] InteractionLayerSettings 里没有 m_LayerNames 字段，跳过交互层创建。");
                return;
            }

            var dirty = false;
            foreach (var layerName in RequiredInteractionLayers)
            {
                if (InteractionLayerMask.NameToLayer(layerName) >= 0)
                {
                    continue;
                }

                var slot = -1;
                for (var i = 1; i < names.arraySize; i++)
                {
                    if (string.IsNullOrEmpty(names.GetArrayElementAtIndex(i).stringValue))
                    {
                        slot = i;
                        break;
                    }
                }

                if (slot < 0)
                {
                    Debug.LogWarning($"[B-Setup] 交互层已满 32 个，无法创建 {layerName}。");
                    break;
                }

                names.GetArrayElementAtIndex(slot).stringValue = layerName;
                dirty = true;
                Debug.Log($"[B-Setup] 已创建交互层 {layerName}（index {slot}）。");
            }

            if (!dirty)
            {
                return;
            }

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(InteractionLayerSettingsPath, ImportAssetOptions.ForceUpdate);
        }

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
