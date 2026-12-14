using System.Collections.Generic;
using SpaceStationVR.Interaction;
using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 空间站舱内失重零件防撞飞与防穿墙物理守卫（同时生效于 PC 桌面与 Pico VR 真机）：
    /// 1. 自动忽略玩家 CharacterController 与所有 ZeroGProp 零件的刚体碰撞，彻底杜绝"人走近把零件撞飞"；
    /// 2. 未抓取/未入槽时模拟真实空间站环控微气流：围绕各自高空悬停点柔和漂浮与缓慢三轴翻滚；
    /// 3. 限制最大飘移速度并对舱内三维包络做柔和弹性限位，哪怕用力扔出也只会碰壁轻弹，绝不穿模飞出太空；
    /// 4. 完全保留 ZeroGProp 原有 drag / angularDrag / useGravity 参数，不干扰成员 B/C/D 与自动化测试。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationPropContainment : MonoBehaviour
    {
        [Header("关联引用（留空时运行时自动查找）")]
        [SerializeField] private Transform playerRig;
        [SerializeField] private Transform boundaryCollidersRoot;

        [Header("防穿墙与微气流参数")]
        [Tooltip("零件自由飘移时的最大线速度（米/秒），防止高速穿隧")]
        [SerializeField] private float maxLinearSpeed = 2.0f;

        [Tooltip("未抓取零件在出生悬空点附近随环控微气流轻柔晃动的半径（米）")]
        [SerializeField] private float ambientFloatRadius = 0.14f;

        [Tooltip("当零件速度低于该阈值且距悬空点较近时，施加温和微气流悬停力")]
        [SerializeField] private float ambientHoldSpeedThreshold = 0.28f;

        [Tooltip("轻微三轴微重力自转角速度（度/秒）")]
        [SerializeField] private float ambientSpinDegPerSec = 7.5f;

        [Tooltip("碰触舱内软边界时的反弹衰减系数")]
        [SerializeField] private float wallBounceDamping = 0.35f;

        private readonly List<PropEntry> trackedProps = new List<PropEntry>();
        private float collisionRefreshTimer;

        private class PropEntry
        {
            public ZeroGProp prop;
            public Rigidbody rb;
            public Collider[] colliders;
            public float phaseOffset;
            public Vector3 spinAxis;
        }

        public void Bind(Transform rig, Transform boundaries)
        {
            playerRig = rig;
            boundaryCollidersRoot = boundaries;
        }

        private void Start()
        {
            CollectAndConfigure();
        }

        private void CollectAndConfigure()
        {
            if (playerRig == null)
            {
                var rigGo = GameObject.Find("VR_Player_Rig");
                if (rigGo != null) playerRig = rigGo.transform;
            }

            trackedProps.Clear();
            var props = FindObjectsOfType<ZeroGProp>(true);
            for (int i = 0; i < props.Length; i++)
            {
                var p = props[i];
                if (p == null) continue;
                var rb = p.GetComponent<Rigidbody>();
                if (rb == null) continue;

                Vector3 axis = new Vector3(
                    Mathf.Sin((i + 1) * 1.7f),
                    0.85f,
                    Mathf.Cos((i + 1) * 2.3f)).normalized;

                trackedProps.Add(new PropEntry
                {
                    prop = p,
                    rb = rb,
                    colliders = p.GetComponentsInChildren<Collider>(true),
                    phaseOffset = i * 2.15f,
                    spinAxis = axis
                });
            }

            ApplyPlayerCollisionIgnores();
        }

        private void ApplyPlayerCollisionIgnores()
        {
            if (playerRig == null) return;

            var playerColliders = playerRig.GetComponentsInChildren<Collider>(true);
            for (int p = 0; p < playerColliders.Length; p++)
            {
                var pc = playerColliders[p];
                if (pc == null || pc.isTrigger) continue;

                // 忽略玩家身体碰撞体与失重零件之间的实体挤压弹飞
                for (int i = 0; i < trackedProps.Count; i++)
                {
                    var cols = trackedProps[i].colliders;
                    if (cols == null) continue;
                    for (int c = 0; c < cols.Length; c++)
                    {
                        if (cols[c] != null && !cols[c].isTrigger)
                        {
                            Physics.IgnoreCollision(pc, cols[c], true);
                        }
                    }
                }

                // 玩家也忽略隐形零件边界盒，避免瞬移或扶手飘行被隐形墙卡顿
                if (boundaryCollidersRoot != null)
                {
                    var wallCols = boundaryCollidersRoot.GetComponentsInChildren<Collider>(true);
                    for (int w = 0; w < wallCols.Length; w++)
                    {
                        if (wallCols[w] != null)
                        {
                            Physics.IgnoreCollision(pc, wallCols[w], true);
                        }
                    }
                }
            }
        }

        private void FixedUpdate()
        {
            collisionRefreshTimer += Time.fixedDeltaTime;
            if (collisionRefreshTimer >= 3.0f)
            {
                collisionRefreshTimer = 0f;
                ApplyPlayerCollisionIgnores();
            }

            float t = Time.fixedTime;
            float dt = Time.fixedDeltaTime;

            for (int i = 0; i < trackedProps.Count; i++)
            {
                var entry = trackedProps[i];
                if (entry.prop == null || entry.rb == null) continue;
                if (!entry.prop.gameObject.activeInHierarchy) continue;

                // 被手柄/桌面抓取、已插入插槽、或正在召回时不干预物理
                if (entry.prop.IsGrabbed || entry.prop.IsInserted || entry.prop.IsRecalling) continue;
                if (entry.rb.isKinematic) continue;

                // 1. 限制最大线速度，彻底杜绝穿隧
                Vector3 vel = entry.rb.velocity;
                if (vel.sqrMagnitude > maxLinearSpeed * maxLinearSpeed)
                {
                    vel = vel.normalized * maxLinearSpeed;
                    entry.rb.velocity = vel;
                }

                // 2. 舱内柔和微气流悬停（仅在低速且靠近出生高空点时维持自然失重漂浮感）
                Vector3 spawn = entry.prop.SpawnPosition;
                if (spawn.sqrMagnitude > 1e-4f || Vector3.Distance(entry.rb.position, Vector3.zero) < 20f)
                {
                    Vector3 targetFloatPos = spawn + new Vector3(
                        Mathf.Sin(t * 0.55f + entry.phaseOffset) * ambientFloatRadius * 0.55f,
                        Mathf.Sin(t * 0.72f + entry.phaseOffset * 1.3f) * ambientFloatRadius,
                        Mathf.Cos(t * 0.48f + entry.phaseOffset * 0.8f) * ambientFloatRadius * 0.55f);

                    Vector3 toPocket = targetFloatPos - entry.rb.position;
                    if (vel.magnitude < ambientHoldSpeedThreshold && toPocket.magnitude < 1.15f)
                    {
                        entry.rb.AddForce(toPocket * 0.65f, ForceMode.Acceleration);
                    }

                    // 维持非常轻柔的三轴微重力慢翻滚（避免完全静止像钉在空中）
                    float targetAngRad = ambientSpinDegPerSec * Mathf.Deg2Rad;
                    if (entry.rb.angularVelocity.magnitude < targetAngRad * 0.75f)
                    {
                        entry.rb.angularVelocity = Vector3.Lerp(
                            entry.rb.angularVelocity,
                            entry.spinAxis * targetAngRad,
                            dt * 1.2f);
                    }
                }

                // 3. 舱内三维包络软边界约束（按大柱段 / 小柱段 / 穹顶真实半径自适应）
                EnforceCabinEnvelope(entry.rb);
            }
        }

        private void EnforceCabinEnvelope(Rigidbody rb)
        {
            Vector3 pos = rb.position;
            Vector3 vel = rb.velocity;
            bool clamped = false;

            // Z 范围：穹顶前端 (-7.35) 到节点气闸后端 (+9.35)
            float minZ = -7.35f;
            float maxZ = 9.35f;
            if (pos.z < minZ) { pos.z = minZ; if (vel.z < 0f) vel.z = -vel.z * wallBounceDamping; clamped = true; }
            else if (pos.z > maxZ) { pos.z = maxZ; if (vel.z > 0f) vel.z = -vel.z * wallBounceDamping; clamped = true; }

            // 根据所在舱段自适应内径（大柱段 Z∈[-5.25, +1.45] 更宽，小柱段/穹顶稍窄）
            bool inCoreHall = pos.z >= -5.25f && pos.z <= 1.45f;
            float halfX = inCoreHall ? 1.45f : 1.12f;
            float minY = -1.32f;
            float maxY = inCoreHall ? 1.55f : 1.08f;

            if (pos.x < -halfX) { pos.x = -halfX; if (vel.x < 0f) vel.x = -vel.x * wallBounceDamping; clamped = true; }
            else if (pos.x > halfX) { pos.x = halfX; if (vel.x > 0f) vel.x = -vel.x * wallBounceDamping; clamped = true; }

            if (pos.y < minY) { pos.y = minY; if (vel.y < 0f) vel.y = -vel.y * wallBounceDamping; clamped = true; }
            else if (pos.y > maxY) { pos.y = maxY; if (vel.y > 0f) vel.y = -vel.y * wallBounceDamping; clamped = true; }

            if (clamped)
            {
                rb.position = pos;
                rb.velocity = vel;
            }
        }
    }
}
