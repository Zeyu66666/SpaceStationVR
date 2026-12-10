using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Interaction.EditorTools
{
    /// <summary>
    /// Prompt B-3：三大维修工位的"交互铁三角"（插槽吸附 + 重启按钮 + 手柄震动）。
    /// 三个工位共用 RepairStation.cs，靠交互层做防呆。
    /// </summary>
    internal static class StationSetupWizard
    {
        [MenuItem("Tools/星穹巡检官/成员B/④ 生成三大维修工位预制体（B-3）", priority = 40)]
        public static void CreateStationPrefabs()
        {
            BSetupShared.EnsureFolders();
            BSetupShared.EnsureInteractionLayers();

            CreateStation("Station_Power", "Power", "PowerPart", new Vector3(-1.6f, 1.1f, 1.2f));
            CreateStation("Station_LifeSupport", "LifeSupport", "LifePart", new Vector3(0f, 1.1f, 1.2f));
            CreateStation("Station_BioLab", "BioLab", "BioPart", new Vector3(1.6f, 1.1f, 1.2f));

            AssetDatabase.SaveAssets();
            Debug.Log("[B-3] 三大工位预制体已生成（插槽 + 重启按钮 + 震动反馈已连线）");
        }

        private static void CreateStation(string name, string stationId, string layerName, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.position = position;

            // 机柜外壳：保留分段碰撞，不封住插槽凹口
            var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shell.name = "Cabinet_Shell";
            shell.transform.SetParent(root.transform, false);
            shell.transform.localScale = new Vector3(0.9f, 1.1f, 0.45f);
            Object.DestroyImmediate(shell.GetComponent<BoxCollider>());

            var shellRenderer = shell.GetComponent<Renderer>();
            if (shellRenderer != null)
            {
                shellRenderer.sharedMaterial = BSetupShared.GetOrCreateMaterial(
                    "Mat_" + stationId + "_Cabinet", new Color(0.35f, 0.38f, 0.42f));
            }

            // 插槽：球形 Trigger（半径 0.25 米起）+ XRSocketInteractor
            var socketGo = new GameObject("Socket_" + stationId);
            socketGo.transform.SetParent(root.transform, false);
            socketGo.transform.localPosition = new Vector3(0f, 0.1f, 0.28f);

            var sphere = socketGo.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.25f;

            var socket = socketGo.AddComponent<XRSocketInteractor>();
            var mask = BSetupShared.MaskOf(layerName);
            if (mask.value != 0)
            {
                socket.interactionLayers = mask;
            }

            // 吸附对齐锚点（人工核对外壳与凹口贴合度）
            var anchor = new GameObject("Attach_Anchor_" + stationId);
            anchor.transform.SetParent(socketGo.transform, false);
            anchor.transform.localPosition = Vector3.zero;

            // 重启按钮
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = "Restart_Button_" + stationId;
            button.transform.SetParent(root.transform, false);
            button.transform.localScale = new Vector3(0.12f, 0.06f, 0.06f);
            button.transform.localPosition = new Vector3(0.32f, -0.25f, 0.24f);

            var buttonRenderer = button.GetComponent<Renderer>();
            if (buttonRenderer != null)
            {
                buttonRenderer.sharedMaterial = BSetupShared.GetOrCreateMaterial(
                    "Mat_" + stationId + "_Button", new Color(0.85f, 0.20f, 0.16f));
            }

            var buttonInteractable = button.AddComponent<XRSimpleInteractable>();

            var station = root.AddComponent<RepairStation>();
            station.Bind(socket, buttonInteractable, stationId, mask, anchor.transform);

            var path = BSetupShared.PrefabDir + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }
    }
}
