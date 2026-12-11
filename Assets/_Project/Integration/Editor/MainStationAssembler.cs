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

            // 8b. 舱内全段八角形+隔墙防穿模物理碰撞体 + 失重零件守卫 + 全舱 30+ 蓝色扶手真实微重力系统 + 14 件周边失重物品群 + 环控微尘
            var boundariesGo = BuildCabinBoundaryColliders(systemsRoot.transform);
            var containment = systemsRoot.AddComponent<StationPropContainment>();
            containment.Bind(rig.transform, boundariesGo.transform);

            var ambientPropsGo = BuildAmbientZeroGProps(systemsRoot.transform, xrManager);
            var interiorHandrails = WireInteriorHandrails(interior.transform, xrManager);
            var microGrav = systemsRoot.AddComponent<StationMicroGravityPlayer>();
            microGrav.Bind(rig.transform, vrMainCamera.transform.parent, interior, interiorHandrails, boundariesGo, ambientPropsGo);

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

            // 1. 生成 2048x1024 无接缝球面高精地球纹理（RGB=海陆地形色彩不含糊云，Alpha=精确陆地/海洋掩码）
            GenerateEarthTexturePng(texPath, 2048, 1024);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 16;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = 2048;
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

            // 2. 创建或更新 P1 博物馆级 4K 轨道地球材质（GPU 无限分形微细节 + 双层自转云系 + 云影 + 洋面高光 + 晨昏线夜景灯火）
            var earthMat = LoadOrCreateMaterial(earthMatPath, earthShader);
            earthMat.SetTexture("_BaseMap", earthTex);
            earthMat.SetColor("_BaseColor", new Color(0.96f, 0.98f, 1.0f, 1f));
            earthMat.SetVector("_PoleAxis", new Vector4(localPole.x, localPole.y, localPole.z, 0f));
            earthMat.SetFloat("_LonOffset", 0.30f);
            earthMat.SetColor("_RimColor", new Color(0.24f, 0.62f, 1.0f, 1f));
            earthMat.SetFloat("_RimStrength", 0.58f);
            earthMat.SetFloat("_CloudCoverage", 0.48f);
            earthMat.SetFloat("_CloudSpeed", 0.014f);
            earthMat.SetFloat("_OceanSpecStrength", 0.72f);
            earthMat.SetFloat("_CityLightStrength", 1.35f);
            EditorUtility.SetDirty(earthMat);

            // 3. 创建或更新物理瑞利散射大气边缘光晕材质（柔和双峰自然衰减，彻底消除硬蓝套壳边）
            var atmoMat = LoadOrCreateMaterial(atmoMatPath, atmoShader);
            atmoMat.SetColor("_RimColor", new Color(0.24f, 0.62f, 1.0f, 1f));
            atmoMat.SetColor("_SunsetColor", new Color(1.0f, 0.46f, 0.16f, 1f));
            atmoMat.SetFloat("_RimPower", 3.2f);
            atmoMat.SetFloat("_RimIntensity", 0.92f);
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
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];

            Color abyssOcean = new Color(0.012f, 0.065f, 0.22f);
            Color deepOcean = new Color(0.022f, 0.14f, 0.40f);
            Color shallowOcean = new Color(0.045f, 0.36f, 0.62f);
            Color coastalTurq = new Color(0.10f, 0.50f, 0.64f);
            Color denseForest = new Color(0.075f, 0.25f, 0.095f);
            Color temperateGreen = new Color(0.16f, 0.34f, 0.14f);
            Color savanna = new Color(0.42f, 0.40f, 0.21f);
            Color desert = new Color(0.64f, 0.53f, 0.34f);
            Color mountainRock = new Color(0.38f, 0.35f, 0.32f);
            Color snowPeak = new Color(0.88f, 0.92f, 0.97f);

            System.Threading.Tasks.Parallel.For(0, height, y =>
            {
                float v = (y + 0.5f) / height;
                float theta = (v - 0.5f) * Mathf.PI;
                float cosT = Mathf.Cos(theta);
                float ny = Mathf.Sin(theta);
                float absLat = Mathf.Abs(ny);

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float phi = u * Mathf.PI * 2f;
                    float nx = cosT * Mathf.Cos(phi);
                    float nz = cosT * Mathf.Sin(phi);

                    // 领域扭曲（Domain Warping）构造高精自然大陆板块与锯齿海岸线
                    float wx = Fbm3D(nx * 2.4f + 4.1f, ny * 2.4f - 2.2f, nz * 2.4f + 1.3f, 4) - 0.5f;
                    float wy = Fbm3D(nx * 2.4f - 1.7f, ny * 2.4f + 3.5f, nz * 2.4f - 2.9f, 4) - 0.5f;
                    float wz = Fbm3D(nx * 2.4f + 0.9f, ny * 2.4f + 1.1f, nz * 2.4f + 5.2f, 4) - 0.5f;

                    float qx = nx * 2.05f + wx * 0.65f;
                    float qy = ny * 2.05f + wy * 0.65f;
                    float qz = nz * 2.05f + wz * 0.65f;

                    float macro = Fbm3D(qx + 3.1f, qy - 1.4f, qz + 0.7f, 6);
                    float micro = Fbm3D(nx * 14.0f - 2.3f, ny * 14.0f + 6.1f, nz * 14.0f + 3.8f, 4) - 0.5f;
                    float cont = Mathf.Clamp01((macro - 0.5f) * 2.75f + 0.5f + micro * 0.16f);

                    // 脊状山脉噪声
                    float ridgeRaw = 1f - Mathf.Abs(Fbm3D(nx * 6.5f + 7.2f, ny * 6.5f - 3.4f, nz * 6.5f + 2.1f, 5) * 2f - 1f);
                    float ridge = ridgeRaw * ridgeRaw;
                    float humidity = Mathf.Clamp01((Fbm3D(nx * 3.8f - 5.2f, ny * 3.8f + 2.3f, nz * 3.8f - 1.9f, 4) - 0.5f) * 2.4f + 0.5f);

                    const float seaLevel = 0.535f;
                    float landMask = SmoothRange(seaLevel - 0.012f, seaLevel + 0.012f, cont);

                    // 海洋深浅过渡 + 大陆架碧蓝浅海
                    float depthT = SmoothRange(0.18f, seaLevel, cont);
                    Color oceanCol = Color.Lerp(abyssOcean, deepOcean, SmoothRange(0.0f, 0.72f, depthT));
                    oceanCol = Color.Lerp(oceanCol, shallowOcean, SmoothRange(0.68f, 0.96f, depthT));
                    oceanCol = Color.Lerp(oceanCol, coastalTurq, SmoothRange(0.92f, 1.0f, depthT) * 0.75f);

                    // 陆地生态带（热带雨林 / 温带森林 / 副热带沙漠带 / 褶皱山脉与雪线）
                    float elev = Mathf.Clamp01((cont - seaLevel) / 0.34f);
                    float desertBelt = Mathf.Exp(-Mathf.Pow((absLat - 0.42f) / 0.22f, 2f));
                    float aridity = Mathf.Clamp01((1f - humidity) * 0.75f + desertBelt * 0.52f - elev * 0.18f);

                    Color landCol = Color.Lerp(denseForest, temperateGreen, SmoothRange(0.15f, 0.65f, absLat + humidity * 0.2f));
                    landCol = Color.Lerp(landCol, savanna, SmoothRange(0.38f, 0.62f, aridity));
                    landCol = Color.Lerp(landCol, desert, SmoothRange(0.56f, 0.82f, aridity));

                    float mountainMask = SmoothRange(0.42f, 0.85f, elev * 0.75f + ridge * 0.65f);
                    landCol = Color.Lerp(landCol, mountainRock, mountainMask * 0.72f);
                    landCol = Color.Lerp(landCol, snowPeak, SmoothRange(0.68f, 0.94f, elev + ridge * 0.45f) * 0.85f);

                    Color c = Color.Lerp(oceanCol, landCol, landMask);

                    // 极地冰盖（清晰自然边缘，不混云）
                    float polar = SmoothRange(0.83f, 0.93f, absLat + micro * 0.09f + (cont - 0.5f) * 0.06f);
                    c = Color.Lerp(c, snowPeak, polar);

                    // Alpha 严格存储陆地掩码（冰盖也抑制洋面高光）
                    float finalLandMask = Mathf.Clamp01(Mathf.Max(landMask, polar * 0.9f));
                    pixels[y * width + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(finalLandMask * 255f), 0, 255));
                }
            });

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
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2147483647u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0x00FFFFFFu) * (1f / 16777216f);
            }
        }

        // ------------------------------------------------------------------
        // 真实空间站沉浸增强：舱内防穿墙边界、20 根扶手交互、7 组空间站声景、微重力微尘
        // ------------------------------------------------------------------

        private static GameObject BuildCabinBoundaryColliders(Transform parent)
        {
            var root = new GameObject("Cabin_BoundaryColliders");
            root.transform.SetParent(parent, false);
            root.layer = 2; // Ignore Raycast：拦截玩家头部球体与失重道具防穿墙，绝不干扰 XR 瞬移射线

            var pMat = new PhysicMaterial("CabinBoundary_LowBounce")
            {
                bounciness = 0.25f,
                dynamicFriction = 0.08f,
                staticFriction = 0.08f,
                bounceCombine = PhysicMaterialCombine.Minimum,
                frictionCombine = PhysicMaterialCombine.Minimum
            };

            void AddWall(string wallName, Vector3 center, Vector3 size, Vector3 euler = default)
            {
                var go = new GameObject(wallName);
                go.layer = 2;
                go.transform.SetParent(root.transform, false);
                go.transform.position = center;
                if (euler != default) go.transform.rotation = Quaternion.Euler(euler);
                var box = go.AddComponent<BoxCollider>();
                box.size = size;
                box.sharedMaterial = pMat;
            }

            // 1. 四舱外轮廓主边界（左右侧壁、地板、顶棚、前后端壁）
            AddWall("Wall_Port", new Vector3(-1.74f, 0.15f, 1.2f), new Vector3(0.24f, 4.0f, 19.2f));
            AddWall("Wall_Starboard", new Vector3(1.74f, 0.15f, 1.2f), new Vector3(0.24f, 4.0f, 19.2f));
            AddWall("Wall_Floor", new Vector3(0.0f, -1.66f, 1.2f), new Vector3(3.8f, 0.24f, 19.2f));
            AddWall("Wall_Ceiling_Core", new Vector3(0.0f, 1.88f, -1.4f), new Vector3(3.8f, 0.24f, 13.5f));
            AddWall("Wall_Ceiling_Hab", new Vector3(0.0f, 1.56f, 4.6f), new Vector3(3.4f, 0.24f, 4.7f));
            AddWall("Wall_Ceiling_Node", new Vector3(0.0f, 1.72f, 8.6f), new Vector3(3.4f, 0.24f, 3.6f));
            AddWall("Wall_Aft", new Vector3(0.0f, 0.15f, 10.22f), new Vector3(3.6f, 4.0f, 0.24f));
            AddWall("Wall_ForwardCupola", new Vector3(0.0f, 0.15f, -7.82f), new Vector3(3.6f, 4.0f, 0.24f));

            // 2. 核心大厅 & 穹顶八角斜顶储物柜与斜踢脚板（彻底根治抬头/斜飞穿进斜顶与吊柜）
            AddWall("Core_UpperBevel_L", new Vector3(1.48f, 1.56f, -1.4f), new Vector3(0.75f, 0.55f, 7.6f), new Vector3(0f, 0f, -42f));
            AddWall("Core_UpperBevel_R", new Vector3(-1.48f, 1.56f, -1.4f), new Vector3(0.75f, 0.55f, 7.6f), new Vector3(0f, 0f, 42f));
            AddWall("Core_LowerKick_L", new Vector3(1.56f, -1.24f, -1.4f), new Vector3(0.68f, 0.62f, 7.6f), new Vector3(0f, 0f, 42f));
            AddWall("Core_LowerKick_R", new Vector3(-1.56f, -1.24f, -1.4f), new Vector3(0.68f, 0.62f, 7.6f), new Vector3(0f, 0f, -42f));

            // 3. 核心大厅四大机柜实心防穿模碰撞体
            AddWall("Cabinet_Power", new Vector3(1.58f, -0.35f, 0.35f), new Vector3(0.36f, 2.25f, 1.66f));
            AddWall("Cabinet_LifeSupport", new Vector3(-1.58f, -0.35f, -2.35f), new Vector3(0.36f, 2.25f, 1.66f));
            AddWall("Cabinet_PayloadStowage", new Vector3(1.58f, -0.42f, -2.35f), new Vector3(0.36f, 2.05f, 1.56f));
            AddWall("Cabinet_FlightControl", new Vector3(-1.80f, -0.45f, 0.35f), new Vector3(0.38f, 2.15f, 1.68f));
            AddWall("Cabinet_FlightDesk", new Vector3(-1.58f, -0.62f, 0.35f), new Vector3(0.46f, 0.14f, 1.56f));

            // 4. 生活起居舱隔墙与家具（彻底根治穿进左右睡眠舱/卫生间/餐桌，同时阻断隔墙点击宇航服）
            AddWall("Hab_SleepCabin2_Block", new Vector3(1.34f, -0.05f, 4.40f), new Vector3(0.76f, 2.25f, 1.38f));
            AddWall("Hab_SleepCabin1_WallMid", new Vector3(1.32f, -0.05f, 5.05f), new Vector3(0.74f, 2.15f, 0.14f));
            AddWall("Hab_SleepCabin1_WallBack", new Vector3(1.32f, -0.05f, 6.36f), new Vector3(0.74f, 2.15f, 0.14f));
            AddWall("Hab_SleepCabin1_DoorOpen", new Vector3(1.00f, -0.10f, 6.12f), new Vector3(0.10f, 1.95f, 0.48f));
            AddWall("Hab_SleepCabin1_Inner", new Vector3(1.56f, -0.05f, 5.70f), new Vector3(0.24f, 2.05f, 1.32f));
            AddWall("Hab_SleepCabin1_Header", new Vector3(1.02f, 1.05f, 5.70f), new Vector3(0.22f, 0.55f, 1.38f));
            AddWall("Hab_Hygiene_Block", new Vector3(-1.34f, -0.05f, 4.40f), new Vector3(0.80f, 2.25f, 1.38f));
            AddWall("Hab_Galley_Table", new Vector3(-0.98f, -0.42f, 5.70f), new Vector3(0.56f, 0.14f, 1.16f));
            AddWall("Hab_Galley_Unit", new Vector3(-1.38f, 0.15f, 5.70f), new Vector3(0.56f, 1.95f, 1.36f));
            AddWall("Hab_MedBay_Side", new Vector3(1.54f, -0.05f, 3.02f), new Vector3(0.30f, 1.95f, 1.32f));
            AddWall("Hab_Exercise_Side", new Vector3(-1.54f, -0.05f, 3.02f), new Vector3(0.30f, 1.95f, 1.32f));
            AddWall("Hab_UpperBevel_L", new Vector3(1.30f, 1.35f, 4.60f), new Vector3(0.70f, 0.50f, 4.65f), new Vector3(0f, 0f, -40f));
            AddWall("Hab_UpperBevel_R", new Vector3(-1.30f, 1.35f, 4.60f), new Vector3(0.70f, 0.50f, 4.65f), new Vector3(0f, 0f, 40f));

            // 5. 舱间过道隔墙边框（起居↔核心 z=2.28、起居↔节点气闸 z=6.95、核心↔穹顶 z=-5.08）
            //    留出中央净空圆形通道，四周封严以防穿模与隔墙射线误点
            void AddArchFrame(string prefix, float z, float openHalfW, float openMinY, float openMaxY)
            {
                AddWall(prefix + "_Left", new Vector3(openHalfW + 0.55f, 0.10f, z), new Vector3(1.10f, 3.4f, 0.24f));
                AddWall(prefix + "_Right", new Vector3(-(openHalfW + 0.55f), 0.10f, z), new Vector3(1.10f, 3.4f, 0.24f));
                AddWall(prefix + "_Top", new Vector3(0f, openMaxY + 0.50f, z), new Vector3(3.4f, 1.00f, 0.24f));
                AddWall(prefix + "_Bot", new Vector3(0f, openMinY - 0.50f, z), new Vector3(3.4f, 1.00f, 0.24f));
            }
            AddArchFrame("Arch_CoreToCupola", -5.08f, 1.06f, -1.25f, 1.25f);
            AddArchFrame("Arch_HabToCore", 2.28f, 0.96f, -1.25f, 1.20f);
            AddArchFrame("Arch_HabToNode", 6.95f, 0.96f, -1.15f, 1.10f);

            // 6. 穹顶生物实验台与节点气闸控制台/斜顶
            AddWall("Cupola_BioDesk", new Vector3(0.0f, -0.82f, -6.70f), new Vector3(1.86f, 0.44f, 0.72f));
            AddWall("Cupola_GrowHood", new Vector3(0.45f, -0.32f, -6.70f), new Vector3(0.56f, 0.52f, 0.50f));
            AddWall("Node_AirlockConsole", new Vector3(-1.22f, -0.78f, 7.45f), new Vector3(0.56f, 1.48f, 0.56f));
            AddWall("Node_UpperBevel_L", new Vector3(1.42f, 1.44f, 8.60f), new Vector3(0.70f, 0.50f, 3.30f), new Vector3(0f, 0f, -42f));
            AddWall("Node_UpperBevel_R", new Vector3(-1.42f, 1.44f, 8.60f), new Vector3(0.70f, 0.50f, 3.30f), new Vector3(0f, 0f, 42f));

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
                string n = tr.name;
                if (n.IndexOf("Mount", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (n.StartsWith("EVA_", StringComparison.Ordinal)) continue;

                bool isRail =
                    n.StartsWith("Handrail_", StringComparison.Ordinal) ||
                    n.StartsWith("Node_Handrail", StringComparison.Ordinal) ||
                    n.StartsWith("Node_CeilingRail", StringComparison.Ordinal) ||
                    n.StartsWith("Window_Handrail", StringComparison.Ordinal) ||
                    n.EndsWith("_GrabBar", StringComparison.Ordinal) ||
                    n.EndsWith("_FrontGrabRail", StringComparison.Ordinal) ||
                    n.EndsWith("_DoorHandle", StringComparison.Ordinal);

                if (!isRail) continue;
                if (tr.GetComponentInChildren<Renderer>(true) == null) continue;

                var boxes = tr.GetComponents<BoxCollider>();
                BoxCollider box = boxes.Length > 0 ? boxes[0] : tr.gameObject.AddComponent<BoxCollider>();
                for (int i = 1; i < boxes.Length; i++) UnityEngine.Object.DestroyImmediate(boxes[i]);
                FitBoxColliderToRenderers(tr, box, minWorldSize: 0.16f);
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
                string label =
                    n.Contains("Ceil") ? "顶棚天和扶手" :
                    n.Contains("Node_") ? "节点气闸蓝扶手" :
                    n.Contains("Window_") ? "穹顶观景窗扶手" :
                    n.Contains("FlightCtrl") ? "飞控台天和扶手" :
                    n.Contains("BioLab") ? "生物实验台扶手" :
                    n.Contains("MedBay") || n.Contains("SleepCabin") ? "起居舱天和扶手" :
                    n.Contains("Rib") ? "核心大厅舱壁扶手" : "穹顶通道扶手";
                rail.Bind(simple, label);
                MarkDirty(rail);

                result.Add(rail);
            }

            Debug.Log($"[MainStationAssembler] 已挂载全舱 {result.Count} 根天和蓝扶手微重力交互锚点。");
            return result;
        }

        /// <summary>
        /// 按老师建议生成 14 件"周边失重物品群"（天宫光学水球、航天签字笔、饮水软袋、扳手、相机、漂浮柑橘与飘带）：
        /// 仅挂载 StationAmbientZeroGProp + XRSimpleInteractable（绝不挂 ZeroGProp，零干扰主线 3 个任务零件）。
        /// </summary>
        private static GameObject BuildAmbientZeroGProps(Transform parent, XRInteractionManager xrManager)
        {
            var root = new GameObject("Station_AmbientZeroGProps");
            root.transform.SetParent(parent, false);

            Material waterMat = EnsureWaterDropletMaterial();
            Material matTi = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Titanium.mat");
            Material matBlue = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Tianhe_Blue.mat");
            Material matDark = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Dark_Metal.mat");
            Material matChrome = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Chrome.mat");
            Material matAmber = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Hazard_Amber.mat");
            Material matRed = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_ChinaRed.mat");
            Material matWhite = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Hull_White.mat");
            Material matCyan = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Glow_Cyan.mat");
            Material matOrange = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Pipe_Orange.mat");
            Material matLeaf = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art_Blender/Materials/Mat_Seedling.mat");

            int defaultMask = InteractionLayerMask.GetMask("Default");
            if (defaultMask == 0) defaultMask = 1;

            GameObject CreatePart(Transform p, PrimitiveType type, string n, Vector3 lp, Vector3 le, Vector3 ls, Material mat)
            {
                var g = GameObject.CreatePrimitive(type);
                g.name = n;
                var c = g.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
                g.transform.SetParent(p, false);
                g.transform.localPosition = lp;
                g.transform.localRotation = Quaternion.Euler(le);
                g.transform.localScale = ls;
                if (mat != null) g.GetComponent<Renderer>().sharedMaterial = mat;
                return g;
            }

            GameObject CreateAmbientHost(
                string goName,
                string label,
                Vector3 pos,
                Vector3 euler,
                StationAmbientZeroGProp.AmbientKind kind,
                float colliderRadius,
                float wander,
                float spinDeg,
                float phase)
            {
                var host = new GameObject(goName);
                host.transform.SetParent(root.transform, false);
                host.transform.position = pos;
                host.transform.rotation = Quaternion.Euler(euler);

                var col = host.AddComponent<SphereCollider>();
                col.radius = Mathf.Max(0.07f, colliderRadius);
                col.isTrigger = true;

                var simple = host.AddComponent<XRSimpleInteractable>();
                simple.interactionManager = xrManager;
                simple.interactionLayers = defaultMask;
                simple.colliders.Clear();
                simple.colliders.Add(col);

                var prop = host.AddComponent<StationAmbientZeroGProp>();
                prop.Configure(label, kind, colliderRadius, wander, spinDeg, phase);
                return host;
            }

            void SpawnWaterDrop(string n, string label, Vector3 pos, float diameter, float phase, float wander = 0.34f)
            {
                var host = CreateAmbientHost(n, label, pos, Vector3.zero,
                    StationAmbientZeroGProp.AmbientKind.WaterDroplet, diameter * 0.55f, wander, 10f, phase);
                CreatePart(host.transform, PrimitiveType.Sphere, "DropletMesh", Vector3.zero, Vector3.zero, Vector3.one * diameter, waterMat);
            }

            // 1. 核心实验大厅（5 件：双光学水球 + 航天签字笔 + 太空饮水软袋 + 微重力扳手）
            SpawnWaterDrop("Ambient_WaterDrop_CoreMain", "天宫光学水球（核心大厅）", new Vector3(-0.42f, 0.14f, -0.75f), 0.088f, 0.7f);
            SpawnWaterDrop("Ambient_WaterDrop_CoreSub", "伴飞微水珠（核心大厅）", new Vector3(-0.24f, 0.28f, -0.58f), 0.044f, 2.3f);

            var pen = CreateAmbientHost("Ambient_AerospacePen_Core", "失重航天签字笔", new Vector3(-0.82f, -0.04f, 0.62f),
                new Vector3(24f, 35f, -48f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.08f, 0.36f, 22f, 1.4f);
            CreatePart(pen.transform, PrimitiveType.Cylinder, "Barrel", Vector3.zero, Vector3.zero, new Vector3(0.015f, 0.082f, 0.015f), matChrome);
            CreatePart(pen.transform, PrimitiveType.Cylinder, "Grip", new Vector3(0f, -0.025f, 0f), Vector3.zero, new Vector3(0.017f, 0.032f, 0.017f), matBlue);
            CreatePart(pen.transform, PrimitiveType.Cube, "Clip", new Vector3(0.012f, 0.035f, 0f), Vector3.zero, new Vector3(0.005f, 0.048f, 0.006f), matDark);
            CreatePart(pen.transform, PrimitiveType.Sphere, "Tip", new Vector3(0f, -0.082f, 0f), Vector3.zero, new Vector3(0.010f, 0.016f, 0.010f), matTi);

            var pouch = CreateAmbientHost("Ambient_DrinkPouch_Core", "太空饮水软袋", new Vector3(0.72f, 0.16f, -1.68f),
                new Vector3(-16f, 42f, 22f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.09f, 0.40f, 14f, 3.1f);
            CreatePart(pouch.transform, PrimitiveType.Cube, "FoilBody", Vector3.zero, Vector3.zero, new Vector3(0.11f, 0.16f, 0.036f), matChrome);
            CreatePart(pouch.transform, PrimitiveType.Cube, "LabelBand", new Vector3(0f, 0.01f, 0f), Vector3.zero, new Vector3(0.114f, 0.045f, 0.039f), matBlue);
            CreatePart(pouch.transform, PrimitiveType.Cylinder, "Straw", new Vector3(0f, 0.115f, 0f), new Vector3(0f, 0f, -14f), new Vector3(0.009f, 0.045f, 0.009f), matWhite);

            var wrench = CreateAmbientHost("Ambient_Wrench_Power", "失重钛合金扳手", new Vector3(0.72f, -0.14f, 0.72f),
                new Vector3(38f, -20f, 55f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.095f, 0.36f, 19f, 4.6f);
            CreatePart(wrench.transform, PrimitiveType.Cube, "Shaft", Vector3.zero, Vector3.zero, new Vector3(0.022f, 0.19f, 0.010f), matTi);
            CreatePart(wrench.transform, PrimitiveType.Cube, "HeadTop", new Vector3(0f, 0.105f, 0f), Vector3.zero, new Vector3(0.052f, 0.038f, 0.014f), matChrome);
            CreatePart(wrench.transform, PrimitiveType.Cube, "GripBand", new Vector3(0f, -0.02f, 0f), Vector3.zero, new Vector3(0.026f, 0.055f, 0.014f), matAmber);

            // 2. 穹顶观景舱（3 件：穹顶大窗前双折射水球低幅缓漂稳居地球明亮盘面上方，完全避开生物罩顶 + 轨道观测相机）
            SpawnWaterDrop("Ambient_WaterDrop_CupolaLarge", "穹顶天宫水球（折射地球）", new Vector3(-0.14f, 0.16f, -6.16f), 0.092f, 1.9f, wander: 0.09f);
            SpawnWaterDrop("Ambient_WaterDrop_CupolaSmall", "穹顶伴飞水珠", new Vector3(-0.26f, 0.24f, -6.12f), 0.048f, 3.7f, wander: 0.09f);

            var camProp = CreateAmbientHost("Ambient_OrbitalCamera_Cupola", "航天员轨道相机", new Vector3(0.56f, 0.24f, -5.82f),
                new Vector3(12f, -145f, -18f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.095f, 0.34f, 11f, 5.2f);
            CreatePart(camProp.transform, PrimitiveType.Cube, "CamBody", Vector3.zero, Vector3.zero, new Vector3(0.13f, 0.088f, 0.068f), matDark);
            CreatePart(camProp.transform, PrimitiveType.Cylinder, "LensBarrel", new Vector3(0f, 0f, 0.055f), new Vector3(90f, 0f, 0f), new Vector3(0.058f, 0.042f, 0.058f), matTi);
            CreatePart(camProp.transform, PrimitiveType.Cylinder, "LensGlass", new Vector3(0f, 0f, 0.096f), new Vector3(90f, 0f, 0f), new Vector3(0.048f, 0.006f, 0.048f), waterMat);
            CreatePart(camProp.transform, PrimitiveType.Cube, "RedRing", new Vector3(0f, 0f, 0.072f), Vector3.zero, new Vector3(0.060f, 0.060f, 0.008f), matRed);

            // 3. 生活起居舱（4 件：餐桌水球 + 漂浮太空柑橘 + 巡检记事板 + 通风飘动挂绳）
            SpawnWaterDrop("Ambient_WaterDrop_Galley", "餐桌悬浮水球", new Vector3(-0.34f, -0.06f, 5.52f), 0.068f, 2.8f);

            var fruit = CreateAmbientHost("Ambient_FloatingCitrus_Hab", "失重太空柑橘", new Vector3(-0.46f, -0.15f, 5.84f),
                new Vector3(15f, 25f, 10f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.06f, 0.30f, 16f, 6.1f);
            CreatePart(fruit.transform, PrimitiveType.Sphere, "FruitBody", Vector3.zero, Vector3.zero, new Vector3(0.078f, 0.072f, 0.078f), matOrange);
            CreatePart(fruit.transform, PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.040f, 0f), new Vector3(10f, 0f, 8f), new Vector3(0.008f, 0.012f, 0.008f), matLeaf);

            var slate = CreateAmbientHost("Ambient_Clipboard_Hab", "失重巡检手账板", new Vector3(0.32f, 0.02f, 4.78f),
                new Vector3(-18f, 28f, 14f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.11f, 0.30f, 12f, 0.9f);
            CreatePart(slate.transform, PrimitiveType.Cube, "Board", Vector3.zero, Vector3.zero, new Vector3(0.18f, 0.24f, 0.012f), matDark);
            CreatePart(slate.transform, PrimitiveType.Cube, "Page", new Vector3(0f, -0.01f, 0.008f), Vector3.zero, new Vector3(0.15f, 0.19f, 0.004f), matWhite);
            CreatePart(slate.transform, PrimitiveType.Cube, "GlowHeader", new Vector3(0f, 0.095f, 0.009f), Vector3.zero, new Vector3(0.14f, 0.018f, 0.005f), matCyan);

            var strapHab = CreateAmbientHost("Ambient_Strap_Habitation", "失重通风飘动挂绳（起居舱）", new Vector3(0.84f, 0.30f, 5.95f),
                new Vector3(0f, -20f, 18f), StationAmbientZeroGProp.AmbientKind.TetheredStrap, 0.09f, 0.12f, 0f, 1.2f);
            CreatePart(strapHab.transform, PrimitiveType.Cube, "StrapRibbon", new Vector3(0f, -0.15f, 0f), Vector3.zero, new Vector3(0.024f, 0.30f, 0.005f), matBlue);
            CreatePart(strapHab.transform, PrimitiveType.Cube, "StrapTip", new Vector3(0f, -0.31f, 0f), Vector3.zero, new Vector3(0.032f, 0.036f, 0.012f), matAmber);

            // 4. 节点气闸舱（2 件：安全挂绳飘带 + 微重力标定魔方）
            var strapNode = CreateAmbientHost("Ambient_Strap_NodeHub", "失重安全挂绳（节点气闸）", new Vector3(1.12f, 0.18f, 7.18f),
                new Vector3(6f, 15f, -16f), StationAmbientZeroGProp.AmbientKind.TetheredStrap, 0.09f, 0.12f, 0f, 3.5f);
            CreatePart(strapNode.transform, PrimitiveType.Cube, "StrapRibbon", new Vector3(0f, -0.16f, 0f), Vector3.zero, new Vector3(0.026f, 0.32f, 0.006f), matAmber);
            CreatePart(strapNode.transform, PrimitiveType.Cube, "Hook", new Vector3(0f, -0.33f, 0f), Vector3.zero, new Vector3(0.028f, 0.036f, 0.014f), matChrome);

            var cube = CreateAmbientHost("Ambient_CalibCube_NodeHub", "失重姿态标定块", new Vector3(0.45f, 0.18f, 8.22f),
                new Vector3(32f, 45f, 18f), StationAmbientZeroGProp.AmbientKind.FreeFloatingProp, 0.075f, 0.35f, 18f, 4.1f);
            CreatePart(cube.transform, PrimitiveType.Cube, "CoreCube", Vector3.zero, Vector3.zero, Vector3.one * 0.078f, matTi);
            CreatePart(cube.transform, PrimitiveType.Cube, "RedBandX", Vector3.zero, Vector3.zero, new Vector3(0.082f, 0.022f, 0.082f), matRed);
            CreatePart(cube.transform, PrimitiveType.Cube, "BlueBandY", Vector3.zero, Vector3.zero, new Vector3(0.022f, 0.082f, 0.082f), matBlue);

            return root;
        }

        private static Material EnsureWaterDropletMaterial()
        {
            const string path = "Assets/_Project/Integration/Materials/Mat_ZeroG_WaterDroplet.mat";
            Shader glassSh = Shader.Find("StarInspector/MuseumAerospaceGlass");
            if (glassSh == null) glassSh = Shader.Find("Universal Render Pipeline/Lit");
            var mat = LoadOrCreateMaterial(path, glassSh);
            mat.SetColor("_BaseColor", new Color(0.90f, 0.98f, 1.0f, 0.07f));
            mat.SetColor("_CoatingColor", new Color(0.68f, 0.94f, 1.0f, 1.0f));
            mat.SetFloat("_CoatingStrength", 0.85f);
            mat.SetFloat("_Metallic", 0.01f);
            mat.SetFloat("_Smoothness", 0.99f);
            mat.SetFloat("_FresnelPower", 3.4f);
            mat.SetFloat("_FresnelBias", 0.03f);
            mat.SetFloat("_RefractionStrength", 0.074f);
            mat.SetFloat("_ReflectionIntensity", 0.55f);
            mat.SetFloat("_DirectSpecIntensity", 1.25f);
            mat.SetFloat("_Cull", 2f);
            mat.renderQueue = 3020;
            EditorUtility.SetDirty(mat);
            return mat;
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
