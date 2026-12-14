using UnityEngine;

namespace SpaceStationVR.Interaction
{
    /// <summary>
    /// 人物物理触及范围：VR 手/桌面视点按“到目标最近有效接触点”的距离判定，
    /// 只限制抓取/插入/按键/扶手等物理操作；远程菜单、移动与安全返舱由调用方豁免。
    /// </summary>
    public static class PhysicalReach
    {
        /// <summary>VR 直接交互：手到物体最近点的臂长（含手掌/手柄长度）。</summary>
        /// <summary>VR 射线手柄到物体最近点的最大物理触及距离（菜单/移动不受限）。</summary>
        public const float ArmLength = .9f;

        /// <summary>VR 射线抓取物理零件的最大距离（射线仍可远点菜单/移动）。</summary>
        public const float RayReach = .9f;

        /// <summary>桌面视点：正常站位容差后的最大触及距离。</summary>
        public const float DesktopReach = 1.45f;


        public static float DistanceTo(Collider col, Vector3 point)
        {
            if (col == null) return float.MaxValue;
            return Vector3.Distance(point, col.ClosestPoint(point));
        }

        public static bool CanReach(Transform origin, Collider col, float maxDistance)
        {
            if (origin == null || col == null) return false;
            return DistanceTo(col, origin.position) <= maxDistance;
        }

        /// <summary>
        /// 只有真实舱壁参与遮挡：外舱壁 Wall_*、生活舱隔墙 Hab_*、测试壁；
        /// 柜体 Cabinet_*、斜顶储物 Core_*、餐桌/厨房家具明确排除，避免近距按柜面按钮被误挡。
        /// </summary>
        public static bool IsActualWall(Collider col)
        {
            if (col == null) return false;
            var n = col.name;
            if (n.StartsWith("Cabinet_") || n.StartsWith("Core_")) return false;
            if (n.StartsWith("Hab_Galley_")) return false;
            return n.StartsWith("Wall_") || n.Contains("Wall") || n.StartsWith("Hab_") || n.StartsWith("TestCabinWall");
        }

        public static bool BlockedByWall(Transform hand, Collider col)
        {
            if (hand == null || col == null) return false;
            var from = hand.position;
            var to = col.ClosestPoint(from);
            var delta = to - from;
            float dist = delta.magnitude;
            if (dist < .001f) return false;
            var hits = Physics.RaycastAll(from, delta / dist, dist, 1 << 2, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
                if (hit.collider != col && IsActualWall(hit.collider)) return true;
            return false;
        }

        public static bool HandCanReach(Transform hand, Collider col) => CanReach(hand, col, ArmLength);
        public static bool RayCanReach(Transform hand, Collider col) => CanReach(hand, col, RayReach);
        public static bool DesktopCanReach(Transform eye, Collider col) => CanReach(eye, col, DesktopReach);
    }
}
