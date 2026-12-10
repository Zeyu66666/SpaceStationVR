using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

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
            BSetupShared.EnsureInteractionLayers();

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildStationReference();
            BuildLighting();
            BuildRigInScene();
            AddTeleportationAreaToFloor();
            PlacePropsAndStations();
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

            // XRI 2.6.4 的 GameObject 菜单里没有 "XR Origin (VR)"，
            // 官方推荐做法是用 Starter Assets 里的 XR Origin (XR Rig) 预制体。
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BSetupShared.StarterRigPrefabPath);
            GameObject rig = null;

            if (rigPrefab != null)
            {
                rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
                if (PrefabUtility.IsPartOfPrefabInstance(rig))
                {
                    PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }

                rig.name = "XR Origin";
                rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Debug.Log("[B-1] 已实例化 Starter Assets 的 XR Origin (XR Rig)。");
            }
            else
            {
                // 兜底：老版本 XRI 的创建菜单
                EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (VR)");
                rig = GameObject.Find("XR Origin");
            }

            if (rig == null)
            {
                Debug.LogError(
                    "[B-1] 没找到 XR Origin，也没找到 " + BSetupShared.StarterRigPrefabPath +
                    "。请先导入 XR Interaction Toolkit 的 Starter Assets 样例，再执行本菜单。");
                return null;
            }

            EnsureInteractionManager();

            // Starter Assets 的底座把 Provider 挂在 Locomotion System 子节点上，
            // 先往下找，避免重复添加导致两套瞬移/转向同时生效。
            var teleportProvider = rig.GetComponentInChildren<TeleportationProvider>(true);
            if (teleportProvider == null)
            {
                teleportProvider = rig.AddComponent<TeleportationProvider>();
                Debug.LogWarning("[B-1] 底座里没有 TeleportationProvider，已在根节点补一个。");
            }

            var snapTurn = rig.GetComponentInChildren<ActionBasedSnapTurnProvider>(true);
            if (snapTurn == null)
            {
                snapTurn = rig.AddComponent<ActionBasedSnapTurnProvider>();
                Debug.LogWarning("[B-1] 底座里没有 ActionBasedSnapTurnProvider，已在根节点补一个。");
            }

            AssignSnapTurnActions(snapTurn);
            snapTurn.turnAmount = 45f;
            ConfigureHandInteractors(rig);

            foreach (var controller in rig.GetComponentsInChildren<ActionBasedControllerManager>(true))
            {
                controller.smoothMotionEnabled = false;
                controller.smoothTurnEnabled = false;
            }

            Debug.Log("[B-1] XR Origin 已配置：左手摇杆瞬移 + 45° 阶梯转向，右手保留抓取与射线点击。");
            return rig;
        }

        private static void ConfigureHandInteractors(GameObject rig)
        {
            int propLayers = 0;
            foreach (var layer in BSetupShared.RequiredInteractionLayers)
            {
                propLayers |= BSetupShared.MaskOf(layer).value;
            }

            foreach (var interactor in rig.GetComponentsInChildren<XRBaseControllerInteractor>(true))
            {
                if (interactor is XRDirectInteractor ||
                    interactor is XRRayInteractor ray && !(ray is XRGazeInteractor) && ray.enableUIInteraction)
                {
                    interactor.interactionLayers = interactor.interactionLayers.value | propLayers;
                    interactor.allowHoveredActivate = true;
                }
            }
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
            }

            return null;
        }

        private static void AddTeleportationAreaToFloor()
        {
            var floor = GameObject.Find("Cabin_Floor");
            if (floor == null)
            {
                // 没有舱内模型时给一块临时地面，保证 Play 时瞬移能用
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Plane);
                fallback.name = "TestFloor_Fallback";
                fallback.transform.position = Vector3.zero;
                fallback.transform.localScale = new Vector3(2f, 1f, 2f);
                floor = fallback;
                Debug.LogWarning("[B-1] 场景里没找到 Cabin_Floor，已用 TestFloor_Fallback 临时地面承载瞬移区域。");
            }

            if (floor.GetComponent<Collider>() == null)
            {
                var mesh = floor.GetComponent<MeshFilter>();
                if (mesh != null && mesh.sharedMesh != null)
                {
                    floor.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
                }
                else
                {
                    floor.AddComponent<BoxCollider>();
                }
            }

            var area = floor.GetComponent<TeleportationArea>();
            if (area == null)
            {
                area = floor.AddComponent<TeleportationArea>();
            }
            area.interactionLayers = BSetupShared.TeleportationLayer;
        }

        /// <summary>
        /// 把 B-2 的三个道具与 B-3 的三个工位摆进测试场景，
        /// 这样打开 TestScene_B 按 Play 就能直接验插槽吸附与震动。
        /// </summary>
        private static void PlacePropsAndStations()
        {
            var propNames = new[] { "Prop_BatteryCell", "Prop_O2Filter", "Prop_SpacePlantBox" };
            var propPositions = new[]
            {
                new Vector3(-0.6f, 1.35f, 0.9f),
                new Vector3(0f, 1.35f, 0.9f),
                new Vector3(0.6f, 1.35f, 0.9f),
            };

            for (var i = 0; i < propNames.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BSetupShared.PrefabDir + "/" + propNames[i] + ".prefab");
                if (prefab == null)
                {
                    Debug.LogWarning("[B-1] 缺少道具预制体 " + propNames[i] + "，请先生成 B-2。");
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.transform.position = propPositions[i];
            }

            var stationNames = new[] { "Station_Power", "Station_LifeSupport", "Station_BioLab" };
            foreach (var stationName in stationNames)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BSetupShared.PrefabDir + "/" + stationName + ".prefab");
                if (prefab == null)
                {
                    Debug.LogWarning("[B-1] 缺少工位预制体 " + stationName + "，请先生成 B-3。");
                    continue;
                }

                PrefabUtility.InstantiatePrefab(prefab);
            }
        }
    }
}
