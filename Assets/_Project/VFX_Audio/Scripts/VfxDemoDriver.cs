using UnityEngine;

namespace SpaceStationVR.MemberD
{
    /// <summary>
    /// TestScene_D 专用测试驱动（只用于本地联调，正式场景可以删掉）。
    /// 因为成员 C 的 StationMissionManager 还没合入，先用键盘模拟任务状态，验证特效开关：
    ///   1 = 能源区故障/修复（火花熄）+ 震一下音效
    ///   2 = 生保区氧气气泡开/关
    ///   3 = 实验区植物补光开/关
    ///   4 = 全部修好（舷窗开启音 + BGM）
    ///   R = 整局重置
    /// </summary>
    public class VfxDemoDriver : MonoBehaviour
    {
        [Header("特效")]
        public VfxStateController powerSparks;
        public VfxStateController oxygenBubbles;
        public VfxStateController bioGrowLight;

        [Header("音效")]
        public StationAudioManager audioManager;

        [Header("开局状态")]
        public bool playAlertOnStart = true;

        void Start()
        {
            if (playAlertOnStart && audioManager != null) audioManager.PlayAlertLoop();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) Toggle(powerSparks, "能源区火花");
            if (Input.GetKeyDown(KeyCode.Alpha2)) Toggle(oxygenBubbles, "生保区氧气气泡");
            if (Input.GetKeyDown(KeyCode.Alpha3)) Toggle(bioGrowLight, "实验区植物补光");
            if (Input.GetKeyDown(KeyCode.Alpha4)) AllFixed();
            if (Input.GetKeyDown(KeyCode.R)) ResetAll();
        }

        void Toggle(VfxStateController target, string label)
        {
            if (target == null) return;
            target.Toggle();
            Debug.Log($"[VfxDemoDriver] {label} → {(target.IsActive ? "开启" : "关闭")}");
        }

        void AllFixed()
        {
            if (powerSparks != null) powerSparks.Deactivate();
            if (oxygenBubbles != null) oxygenBubbles.Activate();
            if (bioGrowLight != null) bioGrowLight.Activate();
            if (audioManager != null) audioManager.HandleAllFixed();
            Debug.Log("[VfxDemoDriver] 三系统全部修复：气泡 + 补光开启，舷窗音 + BGM 播放");
        }

        void ResetAll()
        {
            if (powerSparks != null) powerSparks.OnMissionReset();
            if (oxygenBubbles != null) oxygenBubbles.OnMissionReset();
            if (bioGrowLight != null) bioGrowLight.OnMissionReset();
            if (audioManager != null) audioManager.HandleMissionReset();
            Debug.Log("[VfxDemoDriver] 整局重置：火花恢复、气泡/补光关闭、警报音重播");
        }
    }
}
