using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Interaction.EditorTools
{
    /// <summary>
    /// Prompt B-1：XR 底座（防晕动弧线瞬移 + 45° 阶梯转向）+ TestScene_B。
    /// </summary>
    internal static class RigSetupWizard
    {
        [MenuItem("Tools/星穹巡检官/成员B/① 生成 TestScene_B 测试场景", priority = 10)]
        public static void CreateTestScene()
        {
            BSetupShared.EnsureFolders();

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildStationReference();
            BuildLighting();
            BuildRigInScene();
            EnsureInteractionManager();

            EditorSceneManager.SaveScene(scene, BSetupShared.TestScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[B-1] 已生成测试场景：{BSetupShared.TestScenePath}，可直接按 Play 验证。");
        }

        [MenuItem("Tools/星穹巡检官/成员B/② 生成 VR_Player_Rig 预制体（B-1）", priority = 20)]
        public static void CreateRigPrefab()
        {
            BSetupShared.EnsureFolders();

            var rig = BuildRigInScene();
            if (rig == null)
            {
                return;
            }

            var path = BSetupShared.PrefabDir + "/VR_Player_Rig.prefab";
            PrefabUtility.SaveAsPrefabAsset(rig, path);
            Debug.Log($"[B-1] XR 底座预制体已保存：{path}（左摇杆弧线瞬移 + 45° 阶梯转向）");
        }

        private static void BuildStationReference()
        {
            var interior = AssetDatabase.LoadAssetAtPath<GameObject>(BSetupShared.InteriorModelPath);
            if (interior == null)
            {
                Debug.LogWarning("[B-1] 没找到 " + BSetupShared.InteriorModelPath + "，TestScene_B 里将没有舱内参照。");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(interior);
            instance.name = "SpaceStation_Interior_Reference";
            instance.transform.position = Vector3.zero;
        }

        private static void BuildLighting()
        {
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            light.color = new Color(0.88f, 0.93f, 1.0f);
            lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        }

        private static GameObject BuildRigInScene()
        {
            var existing = GameObject.Find("XR Origin");
            if (existing != null)
            {
                return existing;
            }

            // 优先用 XRI 自带的创建菜单，保证手柄、射线的连线是官方配置
            EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (VR)");
            var rig = GameObject.Find("XR Origin");

            if (rig == null)
            {
                Debug.LogError(
                    "[B-1] 没找到 XR Origin。请先到 Window → Package Manager → XR Interaction Toolkit → " +
                    "Samples → Starter Assets → Import，再执行本菜单。");
                return null;
            }

            EnsureInteractionManager();

            if (rig.GetComponent<TeleportationProvider>() == null)
            {
                rig.AddComponent<TeleportationProvider>();
            }

            var snapTurn = rig.GetComponent<ActionBasedSnapTurnProvider>();
            if (snapTurn == null)
            {
                snapTurn = rig.AddComponent<ActionBasedSnapTurnProvider>();
            }

            AssignSnapTurnActions(snapTurn);
            AddTeleportationAreaToFloor();

            Debug.Log("[B-1] XR Origin 已配置：左手摇杆瞬移 + 45° 阶梯转向，右手保留抓取与射线点击。");
            return rig;
        }

        private static void EnsureInteractionManager()
        {
            if (Object.FindObjectOfType<XRInteractionManager>() != null)
            {
                return;
            }

            var managerGo = new GameObject("XR Interaction Manager");
            managerGo.AddComponent<XRInteractionManager>();
        }

        private static void AssignSnapTurnActions(ActionBasedSnapTurnProvider provider)
        {
            var left = FindActionReference("Snap Turn", "LeftHand");
            var right = FindActionReference("Snap Turn", "RightHand");

            if (left != null)
            {
                provider.leftHandSnapTurnAction = new InputActionProperty(left);
            }

            if (right != null)
            {
                provider.rightHandSnapTurnAction = new InputActionProperty(right);
            }

            if (left == null)
            {
                Debug.LogWarning(
                    "[B-1] 没读到 XRI 默认输入动作（Starter Assets 可能未导入）。" +
                    "请在 Inspector 里手动给 Snap Turn Provider 指定 Turn 动作。");
            }
        }

        private static InputActionReference FindActionReference(string actionName, string handKeyword)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(BSetupShared.DefaultInputActionsPath);
            if (assets == null || assets.Length == 0)
            {
                return null;
            }

            InputActionReference fallback = null;
            foreach (var asset in assets)
            {
                if (!(asset is InputActionReference reference) || reference.action == null)
                {
                    continue;
                }

                if (!reference.action.name.Equals(actionName, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var mapName = reference.action.actionMap != null ? reference.action.actionMap.name : string.Empty;
                if (mapName.IndexOf(handKeyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return reference;
                }

                if (fallback == null)
                {
                    fallback = reference;
                }
            }

            return fallback;
        }

        private static void AddTeleportationAreaToFloor()
        {
            var floor = GameObject.Find("Cabin_Floor");
            if (floor == null)
            {
                Debug.LogWarning("[B-1] 场景里没找到 Cabin_Floor，瞬移区域需要拖到舱内地面对象上。");
                return;
            }

            if (floor.GetComponent<Collider>() == null)
            {
                floor.AddComponent<BoxCollider>();
            }

            if (floor.GetComponent<TeleportationArea>() == null)
            {
                floor.AddComponent<TeleportationArea>();
            }
        }
    }
}
