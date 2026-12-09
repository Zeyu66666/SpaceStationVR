using UnityEngine;

namespace SpaceStationVR.MemberD
{
    /// <summary>
    /// 让窗外地球以恒定角速度优雅自转（成员 D / Prompt D-1 第 4 条）。
    /// 用法：挂在 Exterior_Earth 上，degreesPerSecond 默认 1.5（每秒 1.5 度）。
    /// </summary>
    [DisallowMultipleComponent]
    public class EarthRotator : MonoBehaviour
    {
        [Tooltip("自转轴（本地空间），默认绕自身 Y 轴转动")]
        public Vector3 localAxis = Vector3.up;

        [Tooltip("自转速度：度/秒。文档要求 1.5")]
        public float degreesPerSecond = 1.5f;

        [Tooltip("自转开始前的轴倾角（度），模拟地轴倾斜，0 = 不倾斜")]
        public float axisTilt = 23.4f;

        [Tooltip("勾选后随游戏暂停/恢复一起启停（VR 里一般保持勾选）")]
        public bool respectTimeScale = true;

        [Tooltip("游戏开始时是否自动开始自转")]
        public bool autoStart = true;

        bool _running;
        Quaternion _baseRotation;

        void Awake()
        {
            _baseRotation = transform.rotation;
            _running = autoStart;
        }

        void OnEnable()
        {
            if (autoStart) _running = true;
        }

        void Update()
        {
            if (!_running) return;
            float dt = respectTimeScale ? Time.deltaTime : Time.unscaledDeltaTime;
            Vector3 axis = localAxis.sqrMagnitude < 0.0001f ? Vector3.up : localAxis.normalized;
            transform.Rotate(axis, degreesPerSecond * dt, Space.Self);
        }

        /// <summary>供按钮 / UnityEvent 调用：开始自转。</summary>
        public void StartRotation() => _running = true;

        /// <summary>供按钮 / UnityEvent 调用：暂停自转。</summary>
        public void StopRotation() => _running = false;

        /// <summary>整局重置用：回到初始朝向并恢复自转。</summary>
        public void ResetRotation()
        {
            transform.rotation = _baseRotation;
            _running = autoStart;
        }

        /// <summary>运行时修改转速（例如结算时放慢）。</summary>
        public void SetSpeed(float d)
        {
            degreesPerSecond = d;
        }
    }
}
