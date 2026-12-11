using System;
using System.Collections.Generic;
using System.IO;
using SpaceStationVR.Interaction;
using SpaceStationVR.MemberD;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace SpaceStationVR.Integration.EditorTools
{
    /// <summary>
    /// 《星穹巡检官》主场景总装器：
    /// 把成员 A（18.8m 实景空间站）、成员 B（VR 底座 + 失重交互）、
    /// 成员 C（全息终端 + 唯一状态机）、成员 D（特效 + 音效 + 地球自转 + 性能基线）
    /// 幂等地整合进 Assets/_Project/Scenes/MainStation.unity。
    /// </summary>
    public static class MainStationAssembler
    {
        public const string MainScenePath = "Assets/_Project/Scenes/MainStation.unity";
        private const string RigPrefabPath = "Assets/_Project/Interaction/Prefabs/VR_Player_Rig.prefab";
        private const string TerminalPrefabPath = "Assets/_Project/UI_GameFlow/Prefabs/Station_HoloTerminal.prefab";
        private const string SparksPrefabPath = "Assets/_Project/VFX_Audio/Prefabs/VFX_PowerSparks.prefab";
        private const string BubblesPrefabPath = "Assets/_Project/VFX_Audio/Prefabs/VFX_OxygenBubbles.prefab";
        private const string GrowPrefabPath = "Assets/_Project/VFX_Audio/Prefabs/VFX_BioGrowLight.prefab";
        private const string AudioPrefabPath = "Assets/_Project/VFX_Audio/Prefabs/StationAudioManager.prefab";
        private const string InteractionLayerSettingsPath = "Assets/XRI/Settings/Resources/InteractionLayerSettings.asset";

        private static readonly string[] RequiredLayers = { "PowerPart", "LifePart", "BioPart" };
        private const int TeleportationLayerBits = 1 << 31;

        [MenuItem("Tools/星穹巡检官/总装/① 一键整合主场景 MainStation", false, 10)]
        public static void AssembleMainStationMenu()
        {
            AssembleMainStation();
        }

        public static void BatchAssemble()
        {
            try
            {
                AssembleMainStation();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[MainStationAssembler] 总装失败：\n" + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void AssembleMainStation()
        {
            EnsureInteractionLayersExist();

            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("无法打开主场景：" + MainScenePath);
            }

            // 1. 校验核心美术根节点与舱内灯光
            var interior = FindSceneRoot("SpaceStation_Interior");
            if (interior == null)
            {
                throw new InvalidOperationException("MainStation 中缺少 SpaceStation_Interior。");
            }
            interior.SetActive(true);

            var exterior = FindSceneRoot("SpaceStation_Exterior");
            if (exterior != null)
            {
                exterior.SetActive(false);
                EditorUtility.SetDirty(exterior);
            }

            var cabinLightsRoot = FindSceneRoot("Cabin_Lights");
            if (cabinLightsRoot == null)
            {
                throw new InvalidOperationException("MainStation 中缺少 Cabin_Lights。");
            }
            var cabinLights = CollectCabinLights(cabinLightsRoot.transform);
            if (cabinLights.Count != 4)
            {
                throw new InvalidOperationException($"Cabin_Lights 下应为 4 盏舱灯，实际为 {cabinLights.Count} 盏。");
            }

            // 2. XRInteractionManager 与 EventSystem（去重并保持唯一）
            var xrManager = EnsureUniqueXRInteractionManager();
            EnsureUniqueEventSystem();

            // 3. 移除独立 Main Camera / 旧 Rig，实例化并对齐 VR_Player_Rig
            RemoveStandaloneMainCamerasAndOldRigs();
            var rig = InstantiateAndConfigureRig(xrManager, out Camera vrMainCamera, out TeleportationProvider teleportProvider);

            // 4. 给真实地板 Cabin_Floor 配置 MeshCollider + TeleportationArea
            ConfigureCabinFloorTeleport(interior.transform, teleportProvider);

            // 5. 为 3 个真实失重道具挂载物理与抓取（悬空于舱室中上层空间，错开各自插槽增强 3D 失重探索感）
            WireProp(interior.transform, "Prop_BatteryCell", "BatteryCell_Grab_Attach", "PowerPart", xrManager,
                new Vector3(-0.45f, 0.72f, -1.15f), Quaternion.Euler(14f, 38f, -11f));
            WireProp(interior.transform, "Prop_O2Filter", "O2Filter_Grab_Attach", "LifePart", xrManager,
                new Vector3(0.55f, 0.88f, 1.05f), Quaternion.Euler(-16f, -42f, 12f));
            WireProp(interior.transform, "Prop_SpacePlantBox", "SpacePlantBox_Grab_Attach", "BioPart", xrManager,
                new Vector3(-0.48f, 0.58f, -5.85f), Quaternion.Euler(11f, 24f, 15f));

            // 6. 为 3 个真实工位配置插槽、按钮与 RepairStation
            var powerStation = WireStation(
                interior.transform, "Station_Power", "Power", "PowerPart",
                "Power_Socket_Attach", "Power_Restart_Button", "Socket_Power", xrManager,
                out var powerSocket, out var powerButton);

            var lifeStation = WireStation(
                interior.transform, "Station_LifeSupport", "LifeSupport", "LifePart",
                "LifeSupport_Socket_Attach", "LifeSupport_Restart_Button", "Socket_LifeSupport", xrManager,
                out var lifeSocket, out var lifeButton);

            var bioStation = WireStation(
                interior.transform, "Station_BioLab", "BioLab", "BioPart",
                "BioLab_Socket_Attach", "BioLab_Launch_Button", "Socket_BioLab", xrManager,
                out var bioSocket, out var bioButton);

            // 7. 实例化 Station_HoloTerminal 并配置唯一 StationMissionManager
            var mission = InstantiateAndConfigureTerminal(vrMainCamera, interior.transform, cabinLights);

            // 工位修复事件 → 状态机
            WireSingleVoidListener(powerStation.OnStationRepaired, mission.CompletePowerRepair);
            WireSingleVoidListener(lifeStation.OnStationRepaired, mission.CompleteLifeRepair);
            WireSingleVoidListener(bioStation.OnStationRepaired, mission.CompleteBioRepair);
            MarkDirty(powerStation);
            MarkDirty(lifeStation);
            MarkDirty(bioStation);

            // 8. 搭建 Station_Systems 容器：D 的 3 套特效、音效、性能基线与音效桥接
            var systemsRoot = RecreateCleanRoot("Station_Systems");

            var sparks = InstantiateSystemPrefab(SparksPrefabPath, "VFX_PowerSparks", systemsRoot.transform,
                new Vector3(1.44f, -0.36f, 0.58f), Quaternion.Euler(0f, -90f, 0f));
            var sparksCtl = sparks.GetComponent<VfxStateController>();

            var bubbles = InstantiateSystemPrefab(BubblesPrefabPath, "VFX_OxygenBubbles", systemsRoot.transform,
                new Vector3(-1.38f, -0.78f, -2.91f), Quaternion.Euler(-90f, 0f, 0f));
            FitBubblesToTube(bubbles, interior.transform);
            var bubblesCtl = bubbles.GetComponent<VfxStateController>();

            var grow = InstantiateSystemPrefab(GrowPrefabPath, "VFX_BioGrowLight", systemsRoot.transform,
                new Vector3(0.45f, -0.22f, -6.70f), Quaternion.identity);
            var growCtl = grow.GetComponent<VfxStateController>();

            var audioGo = InstantiateSystemPrefab(AudioPrefabPath, "StationAudioManager", systemsRoot.transform,
                Vector3.zero, Quaternion.identity);
            var audioMgr = audioGo.GetComponent<StationAudioManager>();
            EnsureAndBindStationAudioClips(audioMgr, systemsRoot.transform);

            // 8b. 舱内隐形防穿墙边界 + 失重零件防撞飞守卫 + 20 根蓝色扶手 3D 微重力悬浮系统 + 环控微尘粒子
            var boundariesGo = BuildCabinBoundaryColliders(systemsRoot.transform);
            var containment = systemsRoot.AddComponent<StationPropContainment>();
            containment.Bind(rig.transform, boundariesGo.transform);

            var interiorHandrails = WireInteriorHandrails(interior.transform, xrManager);
            var microGrav = systemsRoot.AddComponent<StationMicroGravityPlayer>();
            microGrav.Bind(rig.transform, vrMainCamera.transform.parent, interior, interiorHandrails);

            BuildCabinAirMotes(systemsRoot.transform);

            var perf = systemsRoot.AddComponent<StationPerformanceSettings>();
            // PCVR 博物馆旗舰画质优先（不限制 PC 帧数上限；Android 一体机由 StationQualityProfile 自动兜底回落 72Hz）
            perf.targetFrameRate = -1;
            perf.disableVSync = true;
            perf.shadowDistance = 60f;
            perf.pixelLightCount = 8;
            perf.eyeTextureResolutionScale = 1.25f;
            perf.useOcclusionMesh = true;
            perf.neverSleep = true;
            perf.applyOnAwake = true;

            systemsRoot.AddComponent<StationQualityProfile>();
            var screenDriver = systemsRoot.AddComponent<StationTelemetryScreenDriver>();
            screenDriver.BakeScreenSlotsInEditor();

            var bridge = systemsRoot.AddComponent<StationAudioBridge>();
            bridge.Bind(
                new[] { powerSocket, lifeSocket, bioSocket },
                new[] { powerButton, lifeButton, bioButton },
                audioMgr);

            // 9. 给窗外地球挂载 EarthRotator（1.5°/s）
            var earthTf = FindDescendant(interior.transform, "Exterior_Earth");
            if (earthTf == null)
            {
                throw new InvalidOperationException("SpaceStation_Interior 下找不到 Exterior_Earth。");
            }
            var earthRotator = earthTf.GetComponent<EarthRotator>();
            if (earthRotator == null)
            {
                earthRotator = earthTf.gameObject.AddComponent<EarthRotator>();
            }
            Vector3 localPole = earthTf.InverseTransformDirection(Vector3.up).normalized;
            earthRotator.localAxis = localPole;
            earthRotator.degreesPerSecond = 1.5f;
            earthRotator.axisTilt = 23.4f;
            earthRotator.respectTimeScale = true;
            earthRotator.autoStart = true;
            MarkDirty(earthRotator);

            ApplyIntegratedEarthMaterials(earthTf, localPole);

            // 10. 绑定 StationMissionManager 的 5 个持久化 UnityEvent
            WireMissionEvents(mission, sparksCtl, bubblesCtl, growCtl, audioMgr, earthRotator);
            MarkDirty(mission);

            // 11. 同步博物馆展陈级色温补光、全舱 LightProbeGroup 与 5 枚反射探针（复用已烘焙 cubemap）
            MuseumVisualUpgrader.SetupMuseumLightingAndProbesInOpenScene(isMainStation: true, bakeProbes: false);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("保存主场景失败：" + MainScenePath);
            }

            AssetDatabase.SaveAssets();
            Debug.Log(
                "[MainStationAssembler] 主场景总装完成：\n" +
                $"  • VR_Player_Rig: {rig.transform.position}, Cam={vrMainCamera.name}\n" +
                $"  • Station_HoloTerminal: {mission.transform.position}, rot={mission.transform.eulerAngles}, 舱灯={cabinLights.Count}, 遮光板={mission.shutters.Length}\n" +
                "  • 道具与工位：Power / LifeSupport / BioLab 均已挂载在真实 FBX 节点上\n" +
                "  • VFX/Audio/EarthRotator/PerformanceSettings 已接入 Station_Systems 与状态机事件");
        }

        // ------------------------------------------------------------------
        // 环境与基础设施
        // ------------------------------------------------------------------

        private static void EnsureInteractionLayersExist()
        {
            bool allPresent = true;
            foreach (var name in RequiredLayers)
            {
                if (InteractionLayerMask.NameToLayer(name) < 0)
                {
                    allPresent = false;
                    break;
                }
            }
            if (allPresent) return;

            var settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(InteractionLayerSettingsPath);
            if (settings == null)
            {
                throw new InvalidOperationException("缺少 XR 交互层配置：" + InteractionLayerSettingsPath);
            }

            var so = new SerializedObject(settings);
            var names = so.FindProperty("m_LayerNames");
            if (names == null || !names.isArray)
            {
                throw new InvalidOperationException("InteractionLayerSettings 中没有 m_LayerNames。");
            }

            bool dirty = false;
            foreach (var layerName in RequiredLayers)
            {
                if (InteractionLayerMask.NameToLayer(layerName) >= 0) continue;

                int slot = -1;
                for (int i = 1; i < names.arraySize; i++)
                {
                    if (string.IsNullOrEmpty(names.GetArrayElementAtIndex(i).stringValue))
                    {
                        slot = i;
                        break;
                    }
                }
                if (slot < 0)
                {
                    throw new InvalidOperationException("交互层已满 32 个，无法新建 " + layerName);
                }

                names.GetArrayElementAtIndex(slot).stringValue = layerName;
                dirty = true;
            }

            if (dirty)
            {
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(InteractionLayerSettingsPath, ImportAssetOptions.ForceUpdate);
            }

            foreach (var layerName in RequiredLayers)
            {
                if (InteractionLayerMask.NameToLayer(layerName) < 0)
                {
                    throw new InvalidOperationException("未能创建交互层：" + layerName);
                }
            }
        }

        private static int RequireLayerMask(string layerName)
        {
            int idx = InteractionLayerMask.NameToLayer(layerName);
            if (idx < 0)
            {
                throw new InvalidOperationException("交互层不存在：" + layerName);
            }
            return 1 << idx;
        }

        private static XRInteractionManager EnsureUniqueXRInteractionManager()
        {
            var all = UnityEngine.Object.FindObjectsOfType<XRInteractionManager>(true);
            XRInteractionManager keep = null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (keep == null)
                {
                    keep = all[i];
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(all[i].gameObject);
                }
            }

            if (keep == null)
            {
                var go = new GameObject("XR Interaction Manager");
                keep = go.AddComponent<XRInteractionManager>();
            }
            else
            {
                keep.gameObject.name = "XR Interaction Manager";
                keep.transform.SetParent(null, false);
            }

            EditorUtility.SetDirty(keep.gameObject);
            return keep;
        }

        private static void EnsureUniqueEventSystem()
        {
            var all = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
            EventSystem keep = null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (keep == null)
                {
                    keep = all[i];
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(all[i].gameObject);
                }
            }

            if (keep == null)
            {
                var go = new GameObject("EventSystem");
                keep = go.AddComponent<EventSystem>();
            }
            else
            {
                keep.gameObject.name = "EventSystem";
                keep.transform.SetParent(null, false);
            }

            var xrModule = keep.GetComponent<XRUIInputModule>();
            if (xrModule == null) xrModule = keep.gameObject.AddComponent<XRUIInputModule>();
            xrModule.enableXRInput = true;
            xrModule.enableMouseInput = true;
            xrModule.enableTouchInput = true;

            var legacy = keep.GetComponent<StandaloneInputModule>();
            if (legacy != null)
            {
                UnityEngine.Object.DestroyImmediate(legacy);
            }

            EditorUtility.SetDirty(keep.gameObject);
        }

        private static void RemoveStandaloneMainCamerasAndOldRigs()
        {
            var cams = UnityEngine.Object.FindObjectsOfType<Camera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null) continue;
                var go = cams[i].gameObject;
                // 清理独立的主相机或旧 Rig 残留
                if (go.transform.parent == null && go.name == "Main Camera")
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }

            foreach (var rootName in new[] { "VR_Player_Rig", "XR Origin" })
            {
                while (true)
                {
                    var oldRig = FindSceneRoot(rootName);
                    if (oldRig == null) break;
                    UnityEngine.Object.DestroyImmediate(oldRig);
                }
            }
        }

        private static GameObject InstantiateAndConfigureRig(
            XRInteractionManager xrManager,
            out Camera vrMainCamera,
            out TeleportationProvider teleportProvider)
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null)
            {
                throw new InvalidOperationException("找不到 VR_Player_Rig 预制体：" + RigPrefabPath);
            }

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.name = "VR_Player_Rig";
            rig.transform.position = new Vector3(0f, -1.55f, 2.20f);
            rig.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            vrMainCamera = rig.GetComponentInChildren<Camera>(true);
            if (vrMainCamera == null)
            {
                throw new InvalidOperationException("VR_Player_Rig 内缺少 Camera。");
            }

            vrMainCamera.tag = "MainCamera";
            vrMainCamera.clearFlags = CameraClearFlags.Skybox;
            vrMainCamera.nearClipPlane = 0.05f;
            vrMainCamera.farClipPlane = 500f;
            vrMainCamera.allowHDR = true;
            vrMainCamera.allowMSAA = true;

            var camData = vrMainCamera.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null)
            {
                camData = vrMainCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }
            camData.renderPostProcessing = true;
            camData.renderShadows = true;
            camData.allowXRRendering = true;
            MarkDirty(vrMainCamera);
            MarkDirty(camData);

            teleportProvider = rig.GetComponentInChildren<TeleportationProvider>(true);
            if (teleportProvider == null)
            {
                teleportProvider = rig.AddComponent<TeleportationProvider>();
            }

            var snapTurn = rig.GetComponentInChildren<ActionBasedSnapTurnProvider>(true);
            if (snapTurn != null)
            {
                snapTurn.turnAmount = 45f;
                MarkDirty(snapTurn);
            }

            foreach (var controller in rig.GetComponentsInChildren<ActionBasedControllerManager>(true))
            {
                controller.smoothMotionEnabled = false;
                controller.smoothTurnEnabled = false;
                MarkDirty(controller);
            }

            int propLayers = 0;
            foreach (var layerName in RequiredLayers)
            {
                propLayers |= RequireLayerMask(layerName);
            }

            foreach (var interactor in rig.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (interactor == null) continue;
                interactor.interactionManager = xrManager;
                if (interactor is XRDirectInteractor ||
                    (interactor is XRRayInteractor ray && !(ray is XRGazeInteractor) && ray.enableUIInteraction))
                {
                    interactor.interactionLayers = interactor.interactionLayers.value | propLayers;
                    if (interactor is XRBaseControllerInteractor ci)
                    {
                        ci.allowHoveredActivate = true;
                    }
                }
                MarkDirty(interactor);
            }

            MarkDirty(rig);
            return rig;
        }

        private static void ConfigureCabinFloorTeleport(Transform interiorRoot, TeleportationProvider teleportProvider)
        {
            var floorTf = FindDescendant(interiorRoot, "Cabin_Floor");
            if (floorTf == null)
            {
                throw new InvalidOperationException("SpaceStation_Interior 下找不到 Cabin_Floor。");
            }

            if (floorTf.GetComponent<Collider>() == null)
            {
                var mf = floorTf.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var mc = floorTf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    MarkDirty(mc);
                }
                else
                {
                    var bc = floorTf.gameObject.AddComponent<BoxCollider>();
                    MarkDirty(bc);
                }
            }

            var area = floorTf.GetComponent<TeleportationArea>();
            if (area == null)
            {
                area = floorTf.gameObject.AddComponent<TeleportationArea>();
            }
            area.interactionLayers = TeleportationLayerBits;
            area.teleportationProvider = teleportProvider;
            MarkDirty(area);
        }

        // ------------------------------------------------------------------
        // 真实道具与工位接线
        // ------------------------------------------------------------------

        private static void WireProp(
            Transform interiorRoot,
            string propName,
            string attachChildName,
            string layerName,
            XRInteractionManager xrManager,
            Vector3 elevatedWorldPos,
            Quaternion elevatedWorldRot)
        {
            var propTf = FindDescendant(interiorRoot, propName);
            if (propTf == null)
            {
                throw new InvalidOperationException("找不到失重道具节点：" + propName);
            }

            // 悬空于舱室中上层自由空间，模拟真实失重散落漂浮
            propTf.SetPositionAndRotation(elevatedWorldPos, elevatedWorldRot);
            MarkDirty(propTf);

            var attachTf = FindDescendant(propTf, attachChildName);
            if (attachTf == null)
            {
                throw new InvalidOperationException($"道具 {propName} 下找不到锚点：{attachChildName}");
            }

            int layerMask = RequireLayerMask(layerName);

            // 碰撞体：清理根节点多余 BoxCollider，仅保留一个紧致包围盒
            var existingBoxes = propTf.GetComponents<BoxCollider>();
            BoxCollider box = existingBoxes.Length > 0 ? existingBoxes[0] : propTf.gameObject.AddComponent<BoxCollider>();
            for (int i = 1; i < existingBoxes.Length; i++)
            {
                UnityEngine.Object.DestroyImmediate(existingBoxes[i]);
            }
            FitBoxColliderToRenderers(propTf, box, minWorldSize: 0.14f);
            box.isTrigger = false;
            MarkDirty(box);

            var rb = propTf.GetComponent<Rigidbody>();
            if (rb == null) rb = propTf.gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.useGravity = false;
            rb.drag = 1.2f;
            rb.angularDrag = 0.8f;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            MarkDirty(rb);

            var grab = propTf.GetComponent<XRGrabInteractable>();
            if (grab == null) grab = propTf.gameObject.AddComponent<XRGrabInteractable>();
            grab.interactionManager = xrManager;
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            grab.attachTransform = attachTf;
            grab.interactionLayers = layerMask;
            grab.colliders.Clear();
            grab.colliders.Add(box);
            MarkDirty(grab);

            var zg = propTf.GetComponent<ZeroGProp>();
            if (zg == null) zg = propTf.gameObject.AddComponent<ZeroGProp>();
            var so = new SerializedObject(zg);
            so.FindProperty("linearDamping").floatValue = 1.2f;
            so.FindProperty("angularDamping").floatValue = 0.8f;
            so.FindProperty("recallTriggerDistance").floatValue = 3.0f;
            so.FindProperty("recallSpeed").floatValue = 2.5f;
            so.FindProperty("recallArriveThreshold").floatValue = 0.05f;
            var layersProp = so.FindProperty("interactionLayers");
            if (layersProp != null)
            {
                var bitsProp = layersProp.FindPropertyRelative("m_Bits");
                if (bitsProp != null) bitsProp.intValue = layerMask;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            MarkDirty(zg);
        }

        private static RepairStation WireStation(
            Transform interiorRoot,
            string stationName,
            string stationId,
            string layerName,
            string attachNodeName,
            string buttonNodeName,
            string socketChildName,
            XRInteractionManager xrManager,
            out XRSocketInteractor socket,
            out XRBaseInteractable buttonInteractable)
        {
            var stationTf = FindDescendant(interiorRoot, stationName);
            if (stationTf == null)
            {
                throw new InvalidOperationException("找不到维修工位节点：" + stationName);
            }

            var attachTf = FindDescendant(stationTf, attachNodeName);
            if (attachTf == null)
            {
                throw new InvalidOperationException($"工位 {stationName} 下找不到插槽锚点：{attachNodeName}");
            }

            var buttonTf = FindDescendant(stationTf, buttonNodeName);
            if (buttonTf == null)
            {
                throw new InvalidOperationException($"工位 {stationName} 下找不到重启按钮：{buttonNodeName}");
            }

            int layerMask = RequireLayerMask(layerName);

            // 创建或复用 Socket 子物体，世界位姿精确对齐 attachTf
            var existingSocketTf = stationTf.Find(socketChildName);
            GameObject socketGo;
            if (existingSocketTf != null)
            {
                socketGo = existingSocketTf.gameObject;
            }
            else
            {
                socketGo = new GameObject(socketChildName);
                socketGo.transform.SetParent(stationTf, false);
            }
            socketGo.transform.SetPositionAndRotation(attachTf.position, attachTf.rotation);

            var sphere = socketGo.GetComponent<SphereCollider>();
            if (sphere == null) sphere = socketGo.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.center = Vector3.zero;
            Vector3 ls = socketGo.transform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
            if (maxScale < 1e-4f) maxScale = 1f;
            sphere.radius = 0.25f / maxScale;
            MarkDirty(sphere);

            socket = socketGo.GetComponent<XRSocketInteractor>();
            if (socket == null) socket = socketGo.AddComponent<XRSocketInteractor>();
            socket.interactionManager = xrManager;
            socket.interactionLayers = layerMask;
            socket.attachTransform = attachTf;
            socket.socketActive = true;
            MarkDirty(socket);

            // 真实按钮碰撞体 + XRSimpleInteractable
            var existingBtnBoxes = buttonTf.GetComponents<BoxCollider>();
            BoxCollider btnBox = existingBtnBoxes.Length > 0 ? existingBtnBoxes[0] : buttonTf.gameObject.AddComponent<BoxCollider>();
            for (int i = 1; i < existingBtnBoxes.Length; i++)
            {
                UnityEngine.Object.DestroyImmediate(existingBtnBoxes[i]);
            }
            FitBoxColliderToRenderers(buttonTf, btnBox, minWorldSize: 0.16f);
            btnBox.isTrigger = false;
            MarkDirty(btnBox);

            var simpleBtn = buttonTf.GetComponent<XRSimpleInteractable>();
            if (simpleBtn == null) simpleBtn = buttonTf.gameObject.AddComponent<XRSimpleInteractable>();
            simpleBtn.interactionManager = xrManager;
            simpleBtn.interactionLayers = InteractionLayerMask.GetMask("Default");
            simpleBtn.colliders.Clear();
            simpleBtn.colliders.Add(btnBox);
            MarkDirty(simpleBtn);
            buttonInteractable = simpleBtn;

            // 工位主控脚本 RepairStation
            var station = stationTf.GetComponent<RepairStation>();
            if (station == null) station = stationTf.gameObject.AddComponent<RepairStation>();
            station.Bind(socket, simpleBtn, stationId, layerMask, attachTf);
            MarkDirty(station);
            return station;
        }

        // ------------------------------------------------------------------
        // 全息终端、状态机与 D 系统接入
        // ------------------------------------------------------------------

        private static StationMissionManager InstantiateAndConfigureTerminal(
            Camera vrMainCamera,
            Transform interiorRoot,
            List<Light> cabinLights)
        {
            while (true)
            {
                var old = FindSceneRoot("Station_HoloTerminal");
                if (old == null) break;
                UnityEngine.Object.DestroyImmediate(old);
            }

            foreach (var leftover in UnityEngine.Object.FindObjectsOfType<StationMissionManager>(true))
            {
                if (leftover != null)
                {
                    UnityEngine.Object.DestroyImmediate(leftover.gameObject);
                }
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TerminalPrefabPath);
            if (prefab == null)
            {
                throw new InvalidOperationException("找不到 Station_HoloTerminal 预制体：" + TerminalPrefabPath);
            }

            var terminal = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            terminal.name = "Station_HoloTerminal";
            var rt = terminal.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchoredPosition3D = new Vector3(0f, 0.00f, -0.25f);
                rt.position = new Vector3(0f, 0.00f, -0.25f);
                rt.localRotation = Quaternion.Euler(0f, 180f, 0f);
                rt.localScale = Vector3.one * 0.00165f;
                MarkDirty(rt);
            }
            else
            {
                terminal.transform.SetPositionAndRotation(
                    new Vector3(0f, 0.00f, -0.25f),
                    Quaternion.Euler(0f, 180f, 0f));
                terminal.transform.localScale = Vector3.one * 0.00165f;
                MarkDirty(terminal.transform);
            }
            MarkDirty(terminal);

            // 主场景实例页脚文案覆盖（全部使用 simhei SDF 静态字库已烘焙字符）
            var footerTf = terminal.transform.Find("Text_Footer");
            if (footerTf != null)
            {
                var footerTmp = footerTf.GetComponent<TMPro.TMP_Text>();
                if (footerTmp != null)
                {
                    footerTmp.text = "星穹巡检官 · MainStation 主场景";
                    MarkDirty(footerTmp);
                }
            }

            // 润色主场景全息终端实例的面板玻璃质感与防重影守卫（不修改成员 C 预制体/脚本）
            StyleHoloTerminalGlassInstance(terminal.transform);
            if (terminal.GetComponent<StationHoloTerminalPolish>() == null)
            {
                terminal.AddComponent<StationHoloTerminalPolish>();
            }

            var canvas = terminal.GetComponent<Canvas>();
            if (canvas == null)
            {
                throw new InvalidOperationException("Station_HoloTerminal 上缺少 Canvas 组件。");
            }
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = vrMainCamera;
            MarkDirty(canvas);

            var trackedRc = terminal.GetComponent<TrackedDeviceGraphicRaycaster>();
            if (trackedRc == null) trackedRc = terminal.AddComponent<TrackedDeviceGraphicRaycaster>();
            trackedRc.enabled = true;
            trackedRc.ignoreReversedGraphics = false;
            MarkDirty(trackedRc);

            var mouseRc = terminal.GetComponent<UnityEngine.UI.GraphicRaycaster>();
            if (mouseRc == null) mouseRc = terminal.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            mouseRc.enabled = true;
            mouseRc.ignoreReversedGraphics = false;
            MarkDirty(mouseRc);

            var manager = terminal.GetComponent<StationMissionManager>();
            if (manager == null)
            {
                throw new InvalidOperationException("Station_HoloTerminal 上缺少 StationMissionManager。");
            }
            manager.autoStartOnPlay = false;
            manager.cabinLights = new List<Light>(cabinLights);

            var topShutter = FindDescendant(interiorRoot, "Window_Shutter_Top");
            var bottomShutter = FindDescendant(interiorRoot, "Window_Shutter_Bottom");
            if (topShutter == null || bottomShutter == null)
            {
                throw new InvalidOperationException("找不到 Window_Shutter_Top 或 Window_Shutter_Bottom。");
            }

            var topSetup = HoloBoardBuilder.ReadShutterSetup(topShutter);
            var bottomSetup = HoloBoardBuilder.ReadShutterSetup(bottomShutter);
            if (topSetup.board == null || topSetup.closedMarker == null || topSetup.openMarker == null ||
                bottomSetup.board == null || bottomSetup.closedMarker == null || bottomSetup.openMarker == null)
            {
                throw new InvalidOperationException("遮光板 Top/Bottom 的 Closed 或 Open 标记绑定不完整。");
            }

            manager.SetShutters(topSetup, bottomSetup);
            MarkDirty(manager);
            return manager;
        }

        /// <summary>
        /// 仅在 MainStation 场景实例上把成员 C 的全息终端润色为深海半透明玻璃 + 发光青边框
        /// （原 Border 子节点为实心青块且在父级之上绘制，替换为空心 9-Slice 边框精灵即可立刻恢复高对比可读性）。
        /// </summary>
        private static void StyleHoloTerminalGlassInstance(Transform terminalRoot)
        {
            if (terminalRoot == null) return;
            var borderSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MuseumPBRTextureGenerator.HoloBorderSpritePath);

            foreach (var img in terminalRoot.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            {
                if (img == null) continue;
                string n = img.gameObject.name;
                if (n == "Border")
                {
                    if (borderSprite != null)
                    {
                        img.sprite = borderSprite;
                        img.type = UnityEngine.UI.Image.Type.Sliced;
                        img.fillCenter = false;
                        img.color = new Color(0.24f, 0.88f, 1.0f, 0.92f);
                    }
                    else
                    {
                        img.color = new Color(0.24f, 0.88f, 1.0f, 0.08f);
                    }
                    MarkDirty(img);
                }
                else if (n.StartsWith("Panel_", StringComparison.Ordinal))
                {
                    // 结算页叠在 HUD 上方时采用更高不透明度，避免底层绿色文字透字干扰
                    float alpha = (n == "Panel_Result" || n.StartsWith("Panel_Science", StringComparison.Ordinal)) ? 0.96f : 0.86f;
                    img.color = new Color(0.014f, 0.048f, 0.098f, alpha);
                    MarkDirty(img);
                }
                else if (n.StartsWith("Btn_", StringComparison.Ordinal))
                {
                    img.color = new Color(0.06f, 0.36f, 0.62f, 0.92f);
                    MarkDirty(img);
                }
            }
        }

        private static void WireMissionEvents(
            StationMissionManager mission,
            VfxStateController sparks,
            VfxStateController bubbles,
            VfxStateController grow,
            StationAudioManager audio,
            EarthRotator earth)
        {
            ClearPersistentListeners(mission.OnPowerFixedEvent);
            // 关键：能源修好 = 熄灭故障火花！
            UnityEventTools.AddVoidPersistentListener(mission.OnPowerFixedEvent, sparks.Deactivate);
            UnityEventTools.AddVoidPersistentListener(mission.OnPowerFixedEvent, audio.HandlePowerFixed);

            ClearPersistentListeners(mission.OnLifeFixedEvent);
            UnityEventTools.AddVoidPersistentListener(mission.OnLifeFixedEvent, bubbles.OnSystemFixed);
            UnityEventTools.AddVoidPersistentListener(mission.OnLifeFixedEvent, audio.HandleLifeFixed);

            ClearPersistentListeners(mission.OnBioFixedEvent);
            UnityEventTools.AddVoidPersistentListener(mission.OnBioFixedEvent, grow.OnSystemFixed);
            UnityEventTools.AddVoidPersistentListener(mission.OnBioFixedEvent, audio.HandleBioFixed);

            ClearPersistentListeners(mission.OnAllFixedEvent);
            UnityEventTools.AddVoidPersistentListener(mission.OnAllFixedEvent, audio.HandleAllFixed);

            ClearPersistentListeners(mission.OnMissionResetEvent);
            UnityEventTools.AddVoidPersistentListener(mission.OnMissionResetEvent, sparks.OnMissionReset);
            UnityEventTools.AddVoidPersistentListener(mission.OnMissionResetEvent, bubbles.OnMissionReset);
            UnityEventTools.AddVoidPersistentListener(mission.OnMissionResetEvent, grow.OnMissionReset);
            UnityEventTools.AddVoidPersistentListener(mission.OnMissionResetEvent, audio.HandleMissionReset);
            UnityEventTools.AddVoidPersistentListener(mission.OnMissionResetEvent, earth.ResetRotation);
        }

        // ------------------------------------------------------------------
        // 小工具
        // ------------------------------------------------------------------

        private static GameObject RecreateCleanRoot(string name)
        {
            while (true)
            {
                var existing = FindSceneRoot(name);
                if (existing == null) break;
                UnityEngine.Object.DestroyImmediate(existing);
            }
            return new GameObject(name);
        }

        private static GameObject InstantiateSystemPrefab(
            string assetPath,
            string instanceName,
            Transform parent,
            Vector3 worldPos,
            Quaternion worldRot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                throw new InvalidOperationException("找不到系统 Prefab：" + assetPath);
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = instanceName;
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            EditorUtility.SetDirty(go);
            return go;
        }

        private static void FitBubblesToTube(GameObject bubbles, Transform interiorRoot)
        {
            // 自动定位环控生保工位真实玻璃柱（Mat_Glass_Tube）的精确三维包围盒，
            // 并沿 -90° X 旋转粒子系统使 Box 发射方向(+Z)竖直向上，确保气泡 100% 在玻璃柱内部垂直上浮！
            Renderer tubeRenderer = null;
            if (interiorRoot != null)
            {
                var lifeStation = FindDescendant(interiorRoot, "Station_LifeSupport");
                Transform searchRoot = lifeStation != null ? lifeStation : interiorRoot;
                foreach (var r in searchRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] != null && mats[i].name.StartsWith("Mat_Glass_Tube", StringComparison.Ordinal))
                        {
                            tubeRenderer = r;
                            break;
                        }
                    }
                    if (tubeRenderer != null) break;
                }
            }

            float tubeRadius = 0.075f;
            float tubeHeight = 0.88f;
            if (tubeRenderer != null)
            {
                Bounds b = tubeRenderer.bounds;
                bubbles.transform.position = new Vector3(b.center.x, b.min.y + 0.06f, b.center.z);
                bubbles.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                tubeRadius = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z) * 0.58f, 0.04f, 0.14f);
                tubeHeight = Mathf.Clamp(b.size.y * 0.84f, 0.45f, 1.40f);
            }
            else
            {
                bubbles.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            }

            var ps = bubbles.GetComponent<ParticleSystem>();
            if (ps == null) return;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = tubeRadius;
            shape.radiusThickness = 0.85f;
            shape.scale = Vector3.one;

            float speedMin = 0.26f;
            float speedMax = 0.32f;
            float maxSafeLife = Mathf.Clamp((tubeHeight * 0.78f) / speedMax, 0.8f, 2.2f);
            float minSafeLife = maxSafeLife * 0.72f;
            var main = ps.main;
            main.gravityModifier = 0f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startLifetime = new ParticleSystem.MinMaxCurve(minSafeLife, maxSafeLife);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.028f);

            var emission = ps.emission;
            emission.rateOverTime = 28f;

            EditorUtility.SetDirty(ps);
            EditorUtility.SetDirty(bubbles.transform);
        }

        private static void FitBoxColliderToRenderers(Transform target, BoxCollider box, float minWorldSize)
        {
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds localBounds = default;

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                Bounds wb = r.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;

                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 worldCorner = c + new Vector3(e.x * sx, e.y * sy, e.z * sz);
                    Vector3 localCorner = target.InverseTransformPoint(worldCorner);
                    if (!hasBounds)
                    {
                        localBounds = new Bounds(localCorner, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(localCorner);
                    }
                }
            }

            if (!hasBounds)
            {
                box.center = Vector3.zero;
                localBounds = new Bounds(Vector3.zero, Vector3.zero);
            }

            Vector3 ls = target.lossyScale;
            float scaleX = Mathf.Abs(ls.x) > 1e-4f ? Mathf.Abs(ls.x) : 1f;
            float scaleY = Mathf.Abs(ls.y) > 1e-4f ? Mathf.Abs(ls.y) : 1f;
            float scaleZ = Mathf.Abs(ls.z) > 1e-4f ? Mathf.Abs(ls.z) : 1f;

            Vector3 size = localBounds.size;
            size.x = Mathf.Max(size.x, minWorldSize / scaleX);
            size.y = Mathf.Max(size.y, minWorldSize / scaleY);
            size.z = Mathf.Max(size.z, minWorldSize / scaleZ);

            box.center = localBounds.center;
            box.size = size;
        }

        private static List<Light> CollectCabinLights(Transform lightsRoot)
        {
            var result = new List<Light>();
            foreach (var l in lightsRoot.GetComponentsInChildren<Light>(true))
            {
                if (l == null || l.type == LightType.Directional) continue;
                result.Add(l);
            }
            return result;
        }

        private static void WireSingleVoidListener(UnityEvent evt, UnityAction action)
        {
            ClearPersistentListeners(evt);
            UnityEventTools.AddVoidPersistentListener(evt, action);
        }

        private static void ClearPersistentListeners(UnityEventBase evt)
        {
            if (evt == null) return;
            while (evt.GetPersistentEventCount() > 0)
            {
                UnityEventTools.RemovePersistentListener(evt, 0);
            }
        }

        private static GameObject FindSceneRoot(string name)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid()) return null;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name == name)
                {
                    return roots[i];
                }
            }
            return null;
        }

        private static Transform FindDescendant(Transform root, string exactName)
        {
            if (root == null) return null;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == exactName)
                {
                    return all[i];
                }
            }
            return null;
        }

        private static void MarkDirty(UnityEngine.Object obj)
        {
            if (obj == null) return;
            EditorUtility.SetDirty(obj);
            if (PrefabUtility.IsPartOfPrefabInstance(obj))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }
        }

        // ------------------------------------------------------------------
        // Integration 隔离蓝色地球材质（不修改 Art_Blender 原始资产）
        // ------------------------------------------------------------------

        private static void ApplyIntegratedEarthMaterials(Transform earthTf, Vector3 localPole)
        {
            const string matDir = "Assets/_Project/Integration/Materials";
            const string texPath = matDir + "/Tex_Earth_DeepBlue.png";
            const string earthMatPath = matDir + "/Mat_Earth_Integrated.mat";
            const string atmoMatPath = matDir + "/Mat_Earth_Atmosphere_Subtle.mat";

            Directory.CreateDirectory(matDir);

            // 1. 生成 512x256 无接缝球面 FBM 地球纹理（深海蓝 + 绿褐大陆 + 稀薄白云）
            GenerateEarthTexturePng(texPath, 512, 256);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = 512;
                ti.SaveAndReimport();
            }
            var earthTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (earthTex == null)
            {
                throw new InvalidOperationException("加载地球纹理失败：" + texPath);
            }

            Shader earthShader = Shader.Find("StarInspector/EarthOrbitalSphere");
            if (earthShader == null)
            {
                throw new InvalidOperationException("找不到着色器：StarInspector/EarthOrbitalSphere");
            }
            Shader atmoShader = Shader.Find("StarInspector/EarthAtmosphereRim");
            if (atmoShader == null)
            {
                throw new InvalidOperationException("找不到着色器：StarInspector/EarthAtmosphereRim");
            }

            // 2. 创建或更新无 UV 球面投影地球地表材质
            var earthMat = LoadOrCreateMaterial(earthMatPath, earthShader);
            earthMat.SetTexture("_BaseMap", earthTex);
            earthMat.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1.0f, 1f));
            earthMat.SetVector("_PoleAxis", new Vector4(localPole.x, localPole.y, localPole.z, 0f));
            earthMat.SetFloat("_LonOffset", 0.30f);
            earthMat.SetColor("_RimColor", new Color(0.20f, 0.56f, 1.0f, 1f));
            earthMat.SetFloat("_RimStrength", 0.42f);
            EditorUtility.SetDirty(earthMat);

            // 3. 创建或更新掠射角菲涅尔大气边缘光晕材质，中心完全透明不洗白地球
            var atmoMat = LoadOrCreateMaterial(atmoMatPath, atmoShader);
            atmoMat.SetColor("_RimColor", new Color(0.26f, 0.64f, 1.0f, 1f));
            atmoMat.SetFloat("_RimPower", 3.6f);
            atmoMat.SetFloat("_RimIntensity", 0.85f);
            EditorUtility.SetDirty(atmoMat);

            AssetDatabase.SaveAssets();

            // 4. 收集 Exterior_Earth 子节点及同级 Exterior_Earth* 渲染器，替换材质槽
            var renderers = new List<Renderer>(earthTf.GetComponentsInChildren<Renderer>(true));
            if (earthTf.parent != null)
            {
                for (int i = 0; i < earthTf.parent.childCount; i++)
                {
                    var sibling = earthTf.parent.GetChild(i);
                    if (sibling == null || sibling == earthTf) continue;
                    if (!sibling.name.StartsWith("Exterior_Earth", StringComparison.Ordinal)) continue;
                    foreach (var r in sibling.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!renderers.Contains(r)) renderers.Add(r);
                    }
                }
            }

            int replacedSlots = 0;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (m.name.IndexOf("Mat_Earth_Atmosphere", StringComparison.Ordinal) >= 0)
                    {
                        mats[i] = atmoMat;
                        changed = true;
                        replacedSlots++;
                    }
                    else if (m.name.IndexOf("Mat_Earth_Blue", StringComparison.Ordinal) >= 0 ||
                             m.name.IndexOf("Mat_Earth_Integrated", StringComparison.Ordinal) >= 0)
                    {
                        mats[i] = earthMat;
                        changed = true;
                        replacedSlots++;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = mats;
                    MarkDirty(r);
                }
            }

            Debug.Log($"[MainStationAssembler] 已应用蓝色地球材质：替换 {replacedSlots} 个材质槽。");
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void GenerateEarthTexturePng(string assetPath, int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            var pixels = new Color32[width * height];

            Color deepOcean = new Color(0.02f, 0.12f, 0.38f);
            Color shallowOcean = new Color(0.05f, 0.30f, 0.62f);
            Color forest = new Color(0.11f, 0.36f, 0.14f);
            Color desert = new Color(0.50f, 0.43f, 0.24f);
            Color ice = new Color(0.84f, 0.90f, 0.96f);
            Color cloudWhite = new Color(0.96f, 0.98f, 1.00f);

            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                float theta = (v - 0.5f) * Mathf.PI; // -pi/2 .. +pi/2
                float cosT = Mathf.Cos(theta);
                float ny = Mathf.Sin(theta);

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float phi = u * Mathf.PI * 2f;
                    float nx = cosT * Mathf.Cos(phi);
                    float nz = cosT * Mathf.Sin(phi);

                    // FBM 输出集中在 [0.35, 0.65]，用线性增益拉开大陆与海洋反差
                    float cont = Mathf.Clamp01((Fbm3D(nx * 2.1f + 3.1f, ny * 2.1f - 1.4f, nz * 2.1f + 0.7f, 5) - 0.5f) * 2.6f + 0.5f);
                    float biome = Mathf.Clamp01((Fbm3D(nx * 4.2f - 5.2f, ny * 4.2f + 2.3f, nz * 4.2f - 1.9f, 4) - 0.5f) * 2.6f + 0.5f);

                    Color c;
                    if (cont < 0.54f)
                    {
                        float shelf = SmoothRange(0.28f, 0.54f, cont);
                        c = Color.Lerp(deepOcean, shallowOcean, shelf);
                    }
                    else
                    {
                        float elev = Mathf.Clamp01((cont - 0.54f) / 0.32f);
                        float arid = SmoothRange(0.32f, 0.72f, biome + elev * 0.22f);
                        c = Color.Lerp(forest, desert, arid);
                    }

                    // 极冠冰雪：仅南北极高纬区（注意用 SmoothRange 而非 Unity 的 Mathf.SmoothStep(from,to,t)）
                    float polar = SmoothRange(0.84f, 0.95f, Mathf.Abs(ny) + (cont - 0.5f) * 0.08f);
                    c = Color.Lerp(c, ice, polar);

                    // 絮状白云带：留出大片清晰蓝海与绿褐大陆
                    float warpX = nx * 3.0f + biome * 0.9f;
                    float warpY = ny * 3.8f + cont * 0.7f;
                    float warpZ = nz * 3.0f - biome * 0.8f;
                    float cloudRaw = Fbm3D(warpX + 11.3f, warpY + 4.7f, warpZ - 8.2f, 4);
                    float cloudVal = Mathf.Clamp01((cloudRaw - 0.5f) * 2.8f + 0.5f);
                    if (cloudVal > 0.58f)
                    {
                        float cloudAlpha = Mathf.Clamp(SmoothRange(0.58f, 0.86f, cloudVal) * 0.75f, 0f, 0.75f);
                        c = Color.Lerp(c, cloudWhite, cloudAlpha);
                    }

                    pixels[y * width + x] = (Color32)c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static float SmoothRange(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Fbm3D(float x, float y, float z, int octaves)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            float freq = 1f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise3D(x * freq, y * freq, z * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.05f;
            }
            return sum / norm;
        }

        private static float ValueNoise3D(float x, float y, float z)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            int iz = Mathf.FloorToInt(z);
            float fx = x - ix;
            float fy = y - iy;
            float fz = z - iz;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);
            float uz = fz * fz * (3f - 2f * fz);

            float c000 = Hash3(ix, iy, iz);
            float c100 = Hash3(ix + 1, iy, iz);
            float c010 = Hash3(ix, iy + 1, iz);
            float c110 = Hash3(ix + 1, iy + 1, iz);
            float c001 = Hash3(ix, iy, iz + 1);
            float c101 = Hash3(ix + 1, iy, iz + 1);
            float c011 = Hash3(ix, iy + 1, iz + 1);
            float c111 = Hash3(ix + 1, iy + 1, iz + 1);

            float x00 = Mathf.Lerp(c000, c100, ux);
            float x10 = Mathf.Lerp(c010, c110, ux);
            float x01 = Mathf.Lerp(c001, c101, ux);
            float x11 = Mathf.Lerp(c011, c111, ux);
            float y0 = Mathf.Lerp(x00, x10, uy);
            float y1 = Mathf.Lerp(x01, x11, uy);
            return Mathf.Lerp(y0, y1, uz);
        }

        private static float Hash3(int x, int y, int z)
        {
            float n = Mathf.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453123f;
            return n - Mathf.Floor(n);
        }

        // ------------------------------------------------------------------
        // 真实空间站沉浸增强：舱内防穿墙边界、20 根扶手交互、7 组空间站声景、微重力微尘
        // ------------------------------------------------------------------

        private static GameObject BuildCabinBoundaryColliders(Transform parent)
        {
            var root = new GameObject("Cabin_BoundaryColliders");
            root.transform.SetParent(parent, false);
            root.layer = 2; // Ignore Raycast：拦截刚体防穿墙，绝不挡住 VR 瞬移射线与鼠标点击

            var pMat = new PhysicMaterial("CabinBoundary_LowBounce")
            {
                bounciness = 0.25f,
                dynamicFriction = 0.08f,
                staticFriction = 0.08f,
                bounceCombine = PhysicMaterialCombine.Minimum,
                frictionCombine = PhysicMaterialCombine.Minimum
            };

            void AddWall(string wallName, Vector3 center, Vector3 size)
            {
                var go = new GameObject(wallName);
                go.layer = 2;
                go.transform.SetParent(root.transform, false);
                go.transform.position = center;
                var box = go.AddComponent<BoxCollider>();
                box.size = size;
                box.sharedMaterial = pMat;
            }

            // 左右舱壁、顶棚与前后舱壁，将飘飞零件柔和兜在四舱内部
            AddWall("Wall_Port", new Vector3(-1.72f, 0.20f, 1.0f), new Vector3(0.24f, 4.2f, 18.6f));
            AddWall("Wall_Starboard", new Vector3(1.72f, 0.20f, 1.0f), new Vector3(0.24f, 4.2f, 18.6f));
            AddWall("Wall_Ceiling", new Vector3(0.0f, 1.88f, 1.0f), new Vector3(3.8f, 0.24f, 18.6f));
            AddWall("Wall_Aft", new Vector3(0.0f, 0.20f, 9.75f), new Vector3(3.6f, 4.2f, 0.24f));
            AddWall("Wall_ForwardCupola", new Vector3(0.0f, 0.20f, -7.75f), new Vector3(3.6f, 4.2f, 0.24f));

            return root;
        }

        private static List<StationInteriorHandrail> WireInteriorHandrails(Transform interiorRoot, XRInteractionManager xrManager)
        {
            var result = new List<StationInteriorHandrail>();
            int defaultMask = InteractionLayerMask.GetMask("Default");
            if (defaultMask == 0) defaultMask = 1;

            foreach (var tr in interiorRoot.GetComponentsInChildren<Transform>(true))
            {
                if (tr == null) continue;
                if (!tr.name.StartsWith("Handrail_", StringComparison.Ordinal)) continue;
                if (tr.name.IndexOf("Mount", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tr.GetComponentInChildren<Renderer>(true) == null) continue;

                var boxes = tr.GetComponents<BoxCollider>();
                BoxCollider box = boxes.Length > 0 ? boxes[0] : tr.gameObject.AddComponent<BoxCollider>();
                for (int i = 1; i < boxes.Length; i++) UnityEngine.Object.DestroyImmediate(boxes[i]);
                FitBoxColliderToRenderers(tr, box, minWorldSize: 0.14f);
                box.isTrigger = true; // Trigger 避免阻挡失重零件，同时支持 XR/鼠标精准点选抓拉
                MarkDirty(box);

                var simple = tr.GetComponent<XRSimpleInteractable>();
                if (simple == null) simple = tr.gameObject.AddComponent<XRSimpleInteractable>();
                simple.interactionManager = xrManager;
                simple.interactionLayers = defaultMask;
                simple.colliders.Clear();
                simple.colliders.Add(box);
                MarkDirty(simple);

                var rail = tr.GetComponent<StationInteriorHandrail>();
                if (rail == null) rail = tr.gameObject.AddComponent<StationInteriorHandrail>();
                string label = tr.name.Contains("Ceil") ? "顶棚天和扶手" :
                               tr.name.Contains("Rib") ? "核心大厅舱壁扶手" : "穹顶通道扶手";
                rail.Bind(simple, label);
                MarkDirty(rail);

                result.Add(rail);
            }

            return result;
        }

        private static void BuildCabinAirMotes(Transform parent)
        {
            const string matPath = "Assets/_Project/Integration/Materials/Mat_CabinAirMotes.mat";
            Directory.CreateDirectory(Path.GetDirectoryName(matPath));

            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader moteSh = Shader.Find("StarInspector/CabinAirMote");
            if (moteSh == null) moteSh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (mat == null)
            {
                mat = new Material(moteSh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (moteSh != null && mat.shader != moteSh)
            {
                mat.shader = moteSh;
            }

            // 使用程序化高斯柔光圆点着色器，100% 消除硬边方块粒子
            mat.SetColor("_BaseColor", new Color(0.75f, 0.90f, 1f, 0.28f));
            if (mat.HasProperty("_Softness")) mat.SetFloat("_Softness", 7.8f);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);

            var go = new GameObject("VFX_CabinAirMotes");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, 0.15f, 0.6f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.70f, 0.88f, 1.0f, 0.20f),
                new Color(1.0f, 0.96f, 0.86f, 0.28f));
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 9f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.5f, 2.6f, 15.5f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.012f, 0.012f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.008f, 0.010f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.035f, -0.010f); // 模拟天和环控系统轻微轴向层流通风

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.sharedMaterial = mat;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }

        private static void EnsureAndBindStationAudioClips(StationAudioManager audioMgr, Transform systemsRoot)
        {
            const string audioDir = "Assets/_Project/Integration/Audio";
            Directory.CreateDirectory(audioDir);

            string humPath = audioDir + "/Station_ECLSS_Hum.wav";
            string alertPath = audioDir + "/Station_AlertLoop.wav";
            string snapPath = audioDir + "/Station_SocketSnap.wav";
            string btnPath = audioDir + "/Station_ButtonClick.wav";
            string onlinePath = audioDir + "/Station_SystemOnline.wav";
            string shutterPath = audioDir + "/Station_ShutterOpen.wav";
            string bgmPath = audioDir + "/Station_SpaceBGM.wav";

            WriteWavIfMissing(humPath, SynthCabinEclssHum(4.0f));
            WriteWavIfMissing(alertPath, SynthStationAlert(2.4f));
            WriteWavIfMissing(snapPath, SynthSocketSnap(0.22f));
            WriteWavIfMissing(btnPath, SynthButtonClick(0.11f));
            WriteWavIfMissing(onlinePath, SynthSystemOnline(0.75f));
            WriteWavIfMissing(shutterPath, SynthShutterMotor(2.4f));
            WriteWavIfMissing(bgmPath, SynthSpaceAmbientPad(6.0f));

            AssetDatabase.Refresh();

            var humClip = AssetDatabase.LoadAssetAtPath<AudioClip>(humPath);
            var alertClip = AssetDatabase.LoadAssetAtPath<AudioClip>(alertPath);
            var snapClip = AssetDatabase.LoadAssetAtPath<AudioClip>(snapPath);
            var btnClip = AssetDatabase.LoadAssetAtPath<AudioClip>(btnPath);
            var onlineClip = AssetDatabase.LoadAssetAtPath<AudioClip>(onlinePath);
            var shutterClip = AssetDatabase.LoadAssetAtPath<AudioClip>(shutterPath);
            var bgmClip = AssetDatabase.LoadAssetAtPath<AudioClip>(bgmPath);

            if (audioMgr != null)
            {
                audioMgr.alertLoop = alertClip;
                audioMgr.socketSnap = snapClip;
                audioMgr.buttonClick = btnClip;
                audioMgr.systemOnline = onlineClip;
                audioMgr.shutterOpen = shutterClip;
                audioMgr.spaceBGM = bgmClip;
                audioMgr.alertVolume = 0.24f;
                audioMgr.bgmVolume = 0.30f;
                audioMgr.sfxVolume = 0.72f;
                MarkDirty(audioMgr);
            }

            // 真实空间站常驻环控生保风机低频嗡鸣（出舱进入真空时会被 EVAAudioAtmosphere 自动渐弱至绝对静音）
            var humGo = new GameObject("AudioSource_CabinECLSSHum");
            humGo.transform.SetParent(systemsRoot, false);
            var humSrc = humGo.AddComponent<AudioSource>();
            humSrc.clip = humClip;
            humSrc.loop = true;
            humSrc.playOnAwake = true;
            humSrc.spatialBlend = 0f;
            humSrc.volume = 0.22f;
            MarkDirty(humSrc);
        }

        private static void WriteWavIfMissing(string assetPath, float[] samples)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (File.Exists(fullPath)) return;

            const int sampleRate = 22050;
            using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                int dataLen = samples.Length * 2;
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataLen);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(dataLen);

                for (int i = 0; i < samples.Length; i++)
                {
                    short pcm = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767);
                    bw.Write(pcm);
                }
            }
        }

        private static float[] SynthCabinEclssHum(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            var rng = new System.Random(101);
            float lp = 0f;
            float lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // 整数周期频率确保 4.0s 无缝循环
                float hum = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.24f
                          + Mathf.Sin(2f * Mathf.PI * 116f * t) * 0.11f
                          + Mathf.Sin(2f * Mathf.PI * 174f * t) * 0.04f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.94f + white * 0.06f;
                lp2 = lp2 * 0.88f + lp * 0.12f;
                float mod = 0.92f + 0.08f * Mathf.Sin(2f * Mathf.PI * 0.25f * t);
                s[i] = Mathf.Clamp((hum + lp2 * 0.45f) * 0.42f * mod, -0.9f, 0.9f);
            }
            // 首尾 30ms 交叉平滑消除循环接缝
            int xf = Mathf.Min(660, n / 8);
            for (int i = 0; i < xf; i++)
            {
                float a = i / (float)xf;
                s[i] = Mathf.Lerp(s[n - xf + i], s[i], a);
            }
            return s;
        }

        private static float[] SynthStationAlert(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = 0f;
                float freq = 420f;
                if (t < 0.22f) { env = Mathf.Sin(Mathf.PI * t / 0.22f); freq = 440f; }
                else if (t >= 0.30f && t < 0.52f) { env = Mathf.Sin(Mathf.PI * (t - 0.30f) / 0.22f); freq = 350f; }
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.15f;
                s[i] = wave * env * 0.38f;
            }
            return s;
        }

        private static float[] SynthSocketSnap(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            var rng = new System.Random(202);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float click1 = Mathf.Exp(-t * 48f) * (Mathf.Sin(2f * Mathf.PI * 780f * t) * 0.6f + (float)(rng.NextDouble() * 2 - 1) * 0.25f);
                float click2 = t > 0.055f ? Mathf.Exp(-(t - 0.055f) * 35f) * Mathf.Sin(2f * Mathf.PI * 1180f * (t - 0.055f)) * 0.55f : 0f;
                s[i] = Mathf.Clamp((click1 + click2) * 0.75f, -0.95f, 0.95f);
            }
            return s;
        }

        private static float[] SynthButtonClick(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 55f);
                s[i] = (Mathf.Sin(2f * Mathf.PI * 920f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 1420f * t) * 0.35f) * env * 0.65f;
            }
            return s;
        }

        private static float[] SynthSystemOnline(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float sum = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float start = k * 0.14f;
                    if (t >= start)
                    {
                        float lt = t - start;
                        float env = Mathf.Min(1f, lt / 0.015f) * Mathf.Exp(-lt * 4.5f);
                        sum += (Mathf.Sin(2f * Mathf.PI * notes[k] * lt) * 0.75f + Mathf.Sin(2f * Mathf.PI * notes[k] * 2f * lt) * 0.18f) * env;
                    }
                }
                s[i] = Mathf.Clamp(sum * 0.32f, -0.9f, 0.9f);
            }
            return s;
        }

        private static float[] SynthShutterMotor(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            var rng = new System.Random(303);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((seconds - t) / 0.35f);
                float pitch = 95f + 22f * Mathf.Sin(Mathf.PI * t / seconds);
                float motor = Mathf.Sin(2f * Mathf.PI * pitch * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * pitch * 2.02f * t) * 0.18f;
                lp = lp * 0.90f + (float)(rng.NextDouble() * 2 - 1) * 0.10f;
                s[i] = (motor + lp * 0.25f) * env * 0.50f;
            }
            return s;
        }

        private static float[] SynthSpaceAmbientPad(float seconds)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(seconds * sr);
            var s = new float[n];
            // 整数倍循环周期，构造温暖空灵的太空 Cmaj9 和弦
            float[] freqs = { 131f, 196f, 247f, 294f, 330f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float sum = 0f;
                for (int k = 0; k < freqs.Length; k++)
                {
                    float slow = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * ((k + 1) / seconds) * t);
                    sum += Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * (0.20f / (1f + k * 0.2f)) * slow;
                }
                s[i] = Mathf.Clamp(sum * 0.75f, -0.85f, 0.85f);
            }
            return s;
        }
    }
}
