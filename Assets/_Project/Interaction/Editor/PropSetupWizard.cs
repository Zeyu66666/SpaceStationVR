using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Interaction.EditorTools
{
    /// <summary>
    /// Prompt B-2：三个微重力可抓取道具（电池 / 氧滤芯 / 植物培养箱）。
    /// 物理参数与 ZeroGProp 的召回逻辑一一对应，生成后可直接 Play 测试。
    /// </summary>
    internal static class PropSetupWizard
    {
        [MenuItem("Tools/星穹巡检官/成员B/③ 生成三个失重道具预制体（B-2）", priority = 30)]
        public static void CreatePropPrefabs()
        {
            BSetupShared.EnsureFolders();
            BSetupShared.EnsureInteractionLayers();

            CreateProp("Prop_BatteryCell", PrimitiveType.Cylinder, new Vector3(0.10f, 0.06f, 0.10f),
                "PowerPart", new Color(0.85f, 0.55f, 0.15f));

            CreateProp("Prop_O2Filter", PrimitiveType.Cube, new Vector3(0.14f, 0.22f, 0.14f),
                "LifePart", new Color(0.75f, 0.80f, 0.85f));

            CreateProp("Prop_SpacePlantBox", PrimitiveType.Cube, new Vector3(0.30f, 0.16f, 0.30f),
                "BioPart", new Color(0.30f, 0.60f, 0.35f));

            AssetDatabase.SaveAssets();
            Debug.Log("[B-2] 三个失重道具预制体已生成到 " + BSetupShared.PrefabDir);
        }

        private static void CreateProp(string name, PrimitiveType shape, Vector3 scale, string layerName, Color color)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.localScale = scale;

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = BSetupShared.GetOrCreateMaterial(name + "_Mat", color);
            }

            // 手册要求：关闭重力、Drag 1.2、Angular Drag 0.8
            var body = go.AddComponent<Rigidbody>();
            body.mass = 0.4f;
            body.useGravity = false;
            body.drag = 1.2f;
            body.angularDrag = 0.8f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            var anchor = new GameObject("Grab_Attach");
            anchor.transform.SetParent(go.transform, false);
            grab.attachTransform = anchor.transform;

            var mask = BSetupShared.MaskOf(layerName);
            if (mask.value != 0)
            {
                grab.interactionLayers = mask;
            }

            go.AddComponent<ZeroGProp>();

            var path = BSetupShared.PrefabDir + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }
    }
}
