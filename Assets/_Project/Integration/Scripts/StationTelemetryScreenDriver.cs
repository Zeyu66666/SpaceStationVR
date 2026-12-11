using System;
using System.Collections.Generic;
using StarPatrol.UI;
using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 航天遥测控制台屏幕动态驱动器（支持 EditMode + PlayMode，零 isReadable 依赖）：
    /// 1. 实时读取每个 Mat_Screen_* 渲染器的精确世界包围盒（_ScreenCenterWS / _ScreenSizeWS），
    ///    与片元着色器中的真实世界法线 N 联立解析解算出 100% 端正、零裁剪、零旋转的 [0,1]x[0,1] 屏面坐标；
    /// 2. 自动识别小型圆形压力/电压表盘（世界最大跨度 < 0.22m），切换为专属高精圆形指针仪表模式；
    /// 3. 通过 MaterialPropertyBlock 实时同步 StationMissionManager 故障/修复状态（不修改资产）。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class StationTelemetryScreenDriver : MonoBehaviour
    {
        private static readonly int HealthStateId = Shader.PropertyToID("_HealthState");
        private static readonly int SubStatesId = Shader.PropertyToID("_SubStates");
        private static readonly int ScreenCenterWsId = Shader.PropertyToID("_ScreenCenterWS");
        private static readonly int ScreenSizeWsId = Shader.PropertyToID("_ScreenSizeWS");
        private static readonly int UseWorldBoundsId = Shader.PropertyToID("_UseWorldBounds");
        private static readonly int IsCircularDialId = Shader.PropertyToID("_IsCircularDial");

        public enum ScreenRole
        {
            Main = 0,
            Power = 1,
            Life = 2,
            Bio = 3
        }

        [Serializable]
        public struct ScreenSlot
        {
            public Renderer renderer;
            public int materialIndex;
            public ScreenRole role;
            public bool isCircularDial;
            public bool isDynamic;
            public bool hasBakedBounds;
            public Vector3 bakedCenterWS;
            public Vector3 bakedSizeWS;
        }

        [SerializeField] private List<ScreenSlot> bakedSlots = new List<ScreenSlot>();

        private MaterialPropertyBlock mpb;
        private float powerBlend;
        private float lifeBlend;
        private float bioBlend;
        private float mainBlend;

        private void OnEnable()
        {
            mpb = new MaterialPropertyBlock();
            if (!Application.isPlaying || !HasValidBakedSlots())
            {
                CollectScreens();
            }
            SyncImmediate();
        }

        private bool HasValidBakedSlots()
        {
            if (bakedSlots == null || bakedSlots.Count == 0) return false;
            for (int i = 0; i < bakedSlots.Count; i++)
            {
                if (bakedSlots[i].renderer != null && bakedSlots[i].hasBakedBounds) return true;
            }
            return false;
        }

        public int BakeScreenSlotsInEditor()
        {
            CollectScreens();
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
            SyncImmediate();
            return bakedSlots.Count;
        }

        public void CollectScreens()
        {
            if (bakedSlots == null) bakedSlots = new List<ScreenSlot>();
            bakedSlots.Clear();

            var renderers = FindObjectsOfType<Renderer>(true);
            int dialCount = 0;

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;

                bool hasScreenMat = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null) continue;
                    if (!TryParseRole(mat.name, out ScreenRole role)) continue;

                    hasScreenMat = true;
                    Bounds wb = ComputeSubMeshWorldBounds(r, m);
                    float maxDim = Mathf.Max(wb.size.x, Mathf.Max(wb.size.y, wb.size.z));
                    bool isDial = (maxDim > 0.005f && maxDim < 0.22f && mats.Length == 1) ||
                                  r.name.IndexOf("Gauge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  r.name.IndexOf("Dial", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isDyn = IsDynamicScreenRenderer(r);

                    if (isDial) dialCount++;
                    bakedSlots.Add(new ScreenSlot
                    {
                        renderer = r,
                        materialIndex = m,
                        role = role,
                        isCircularDial = isDial,
                        isDynamic = isDyn,
                        hasBakedBounds = wb.size.sqrMagnitude > 1e-6f,
                        bakedCenterWS = wb.center,
                        bakedSizeWS = wb.size
                    });
                }

#if UNITY_EDITOR
                // 关键：为使用 MaterialPropertyBlock 的遥测屏移除 BatchingStatic，防止进入 PlayMode 后被合批进
                // Combined Mesh (root: scene) 导致多材质子网格包围盒失效或每屏 MPB 被干扰（仅影响 ~18 块屏，不影响 700+ 舱体静批）。
                if (hasScreenMat && !Application.isPlaying)
                {
                    var flags = UnityEditor.GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                    if ((flags & UnityEditor.StaticEditorFlags.BatchingStatic) != 0)
                    {
                        UnityEditor.GameObjectUtility.SetStaticEditorFlags(
                            r.gameObject,
                            flags & ~UnityEditor.StaticEditorFlags.BatchingStatic);
                        UnityEditor.EditorUtility.SetDirty(r.gameObject);
                    }
                }
#endif
            }

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Debug.Log($"[StationTelemetryScreenDriver] 已绑定 {bakedSlots.Count} 个动态遥测屏/仪表（其中圆形表盘 {dialCount} 个）。");
            }
#endif
        }

        private static bool IsDynamicScreenRenderer(Renderer r)
        {
            if (r == null) return false;
            Transform t = r.transform;
            while (t != null)
            {
                string n = t.name;
                if (n.IndexOf("EVA_FirstPersonRig", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("XR Origin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("EVA_Wrist", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("EVA_Chest", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                t = t.parent;
            }
            return false;
        }

        private static bool TryParseRole(string matName, out ScreenRole role)
        {
            if (matName.StartsWith("Mat_Screen_Main", StringComparison.Ordinal)) { role = ScreenRole.Main; return true; }
            if (matName.StartsWith("Mat_Screen_Power", StringComparison.Ordinal)) { role = ScreenRole.Power; return true; }
            if (matName.StartsWith("Mat_Screen_Life", StringComparison.Ordinal)) { role = ScreenRole.Life; return true; }
            if (matName.StartsWith("Mat_Screen_Bio", StringComparison.Ordinal)) { role = ScreenRole.Bio; return true; }
            role = ScreenRole.Main;
            return false;
        }

        private void SyncImmediate()
        {
            GetTargetStates(out powerBlend, out lifeBlend, out bioBlend, out mainBlend);
            PushToRenderers();
        }

        private void Update()
        {
            if (bakedSlots == null || bakedSlots.Count == 0) CollectScreens();
            if (bakedSlots.Count == 0) return;

            GetTargetStates(out float targetPower, out float targetLife, out float targetBio, out float targetMain);
            if (!Application.isPlaying)
            {
                powerBlend = targetPower;
                lifeBlend = targetLife;
                bioBlend = targetBio;
                mainBlend = targetMain;
            }
            else
            {
                float step = Time.deltaTime * 3.5f;
                powerBlend = Mathf.MoveTowards(powerBlend, targetPower, step);
                lifeBlend = Mathf.MoveTowards(lifeBlend, targetLife, step);
                bioBlend = Mathf.MoveTowards(bioBlend, targetBio, step);
                mainBlend = Mathf.MoveTowards(mainBlend, targetMain, step);
            }

            PushToRenderers();
        }

        private static void GetTargetStates(out float p, out float l, out float b, out float m)
        {
            var mission = StationMissionManager.Instance;
            if (mission == null)
            {
                p = 1f;
                l = 1f;
                b = 1f;
                m = 1f;
                return;
            }

            p = mission.IsPowerFixed ? 1f : 0f;
            l = mission.IsLifeFixed ? 1f : 0f;
            b = mission.IsBioFixed ? 1f : 0f;
            m = mission.IsAllFixed ? 1f : (p + l + b) / 3f;
        }

        private void PushToRenderers()
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            Vector4 sub = new Vector4(powerBlend, lifeBlend, bioBlend, mainBlend >= 0.99f ? 1f : 0f);

            for (int i = 0; i < bakedSlots.Count; i++)
            {
                var slot = bakedSlots[i];
                if (slot.renderer == null) continue;

                Vector3 center;
                Vector3 size;
                if (slot.hasBakedBounds && !slot.isDynamic && Application.isPlaying)
                {
                    center = slot.bakedCenterWS;
                    size = slot.bakedSizeWS;
                }
                else
                {
                    Bounds wb = ComputeSubMeshWorldBounds(slot.renderer, slot.materialIndex);
                    center = wb.center;
                    size = wb.size;
                }
                if (size.sqrMagnitude < 1e-6f) continue;

                mpb.Clear();
                float state = slot.role == ScreenRole.Power ? powerBlend
                            : slot.role == ScreenRole.Life ? lifeBlend
                            : slot.role == ScreenRole.Bio ? bioBlend
                            : mainBlend;
                mpb.SetFloat(HealthStateId, state);
                mpb.SetVector(SubStatesId, sub);
                mpb.SetVector(ScreenCenterWsId, new Vector4(center.x, center.y, center.z, 0f));
                mpb.SetVector(ScreenSizeWsId, new Vector4(size.x, size.y, size.z, 0f));
                mpb.SetFloat(UseWorldBoundsId, 1f);
                mpb.SetFloat(IsCircularDialId, slot.isCircularDial ? 1f : 0f);
                var mats = slot.renderer.sharedMaterials;
                if (mats != null && mats.Length == 1)
                {
                    slot.renderer.SetPropertyBlock(mpb);
                }
                else
                {
                    slot.renderer.SetPropertyBlock(mpb, slot.materialIndex);
                }
            }
        }

        /// <summary>
        /// 精确计算指定子网格（materialIndex）的世界包围盒：
        /// 对多材质合批网格（如 EVA_AirlockConsole 底座+屏、EVA_ChestDCM_FP），在未静态合批前提下
        /// 通过 Mesh.GetSubMesh(m).bounds（无需 isReadable=1）剔除底座体积，仅保留屏幕子网格紧致包围盒。
        /// </summary>
        private static Bounds ComputeSubMeshWorldBounds(Renderer r, int subMeshIndex)
        {
            if (r == null) return default;

            if (!r.isPartOfStaticBatch)
            {
                Mesh mesh = null;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
                else if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;

                if (mesh != null && subMeshIndex >= 0 && subMeshIndex < mesh.subMeshCount && mesh.subMeshCount > 1)
                {
                    var desc = mesh.GetSubMesh(subMeshIndex);
                    Bounds lb = desc.bounds;
                    if (lb.size.sqrMagnitude > 1e-6f)
                    {
                        return TransformBoundsToWorld(lb, r.transform);
                    }
                }
            }

            return r.bounds;
        }

        private static Bounds TransformBoundsToWorld(Bounds localBounds, Transform tf)
        {
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;
            Vector3 first = tf.TransformPoint(c + new Vector3(-e.x, -e.y, -e.z));
            var wb = new Bounds(first, Vector3.zero);
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                wb.Encapsulate(tf.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz)));
            }
            return wb;
        }
    }
}
