using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SpaceStationVR.Interaction.EditorTools
{
    /// <summary>
    /// 成员 B 的菜单总入口：一键生成 + 提交前自检。
    /// </summary>
    internal static class InteractionToolsMenu
    {
        [MenuItem("Tools/星穹巡检官/成员B/★ 一键生成 B-1~B-3 全部资产", priority = 50)]
        public static void CreateAll()
        {
            BSetupShared.EnsureInteractionLayers();
            PropSetupWizard.CreatePropPrefabs();
            StationSetupWizard.CreateStationPrefabs();
            RigSetupWizard.CreateTestScene();
            RigSetupWizard.CreateRigPrefab();

            if (Application.isBatchMode)
            {
                Debug.Log("[B-Setup] 批处理模式：已生成全部资产。");
                return;
            }

            EditorUtility.DisplayDialog(
                "成员B 资产生成完成",
                "已生成：\n" +
                "• Interaction/Prefabs/VR_Player_Rig.prefab\n" +
                "• Interaction/Prefabs/Prop_BatteryCell / Prop_O2Filter / Prop_SpacePlantBox\n" +
                "• Interaction/Prefabs/Station_Power / Station_LifeSupport / Station_BioLab\n" +
                "• Interaction/TestScene_B.unity\n\n" +
                "下一步：打开 TestScene_B 按 Play，用左手摇杆瞬移、右手抓取配件插入工位并按按钮。",
                "好");
        }

        [MenuItem("Tools/星穹巡检官/成员B/⑤ 提交前自检", priority = 60)]
        public static void RunChecklist()
        {
            var missing = new List<string>();
            string[] expected =
            {
                BSetupShared.PrefabDir + "/VR_Player_Rig.prefab",
                BSetupShared.PrefabDir + "/Prop_BatteryCell.prefab",
                BSetupShared.PrefabDir + "/Prop_O2Filter.prefab",
                BSetupShared.PrefabDir + "/Prop_SpacePlantBox.prefab",
                BSetupShared.PrefabDir + "/Station_Power.prefab",
                BSetupShared.PrefabDir + "/Station_LifeSupport.prefab",
                BSetupShared.PrefabDir + "/Station_BioLab.prefab",
                BSetupShared.TestScenePath,
            };

            foreach (var path in expected)
            {
                if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
                {
                    missing.Add(path);
                }
            }

            if (missing.Count == 0)
            {
                Debug.Log("[B-自检] 8 项产物齐全：3 道具 + 3 工位 + XR 底座 + 测试场景。");
                if (!Application.isBatchMode)
                {
                    EditorUtility.DisplayDialog("自检通过", "B 的 8 项产物已全部生成，可以提交。", "好");
                }
            }
            else
            {
                Debug.LogWarning("[B-自检] 缺少：\n" + string.Join("\n", missing));
                if (!Application.isBatchMode)
                {
                    EditorUtility.DisplayDialog("自检未通过", "缺少 " + missing.Count + " 项，请先执行一键生成。", "好");
                }
            }
        }
    }
}
