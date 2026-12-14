using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 舱外 3 处极简巡检打卡点控制器：
    ///   0: 天和机械臂状态检查（EVA_ArmFootRestraint）
    ///   1: 太阳翼供电根部核查（Solar_Gimbal_Port / EVA_Handrail_09）
    ///   2: 穹顶背侧隔热盖板检查（EVA_ExtInspect_Thermal，翻开盖板并点亮状态）
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAInspectController : MonoBehaviour
    {
        [Serializable]
        public class Checkpoint
        {
            public string id;
            public string title;
            public Transform targetTransform;
            public XRSimpleInteractable interactable;
            public float proximityRadius = 1.85f;
            public bool flipHatchOnComplete;
            public Vector3 hatchOpenEulerOffset = new Vector3(-75f, 0f, 0f);
            [HideInInspector] public bool completed;
            [HideInInspector] public Quaternion closedLocalRot;
            [HideInInspector] public bool capturedRot;
        }

        [SerializeField] private Checkpoint[] checkpoints = new Checkpoint[3];
        [SerializeField] private Transform playerHead;
        [SerializeField] private EVAAudioAtmosphere audioAtmosphere;

        private bool inspectionActive;

        public int TotalCount => checkpoints != null ? checkpoints.Length : 0;
        public int CompletedCount
        {
            get
            {
                int c = 0;
                if (checkpoints != null)
                {
                    for (int i = 0; i < checkpoints.Length; i++)
                    {
                        if (checkpoints[i] != null && checkpoints[i].completed) c++;
                    }
                }
                return c;
            }
        }
        public bool AllCompleted => TotalCount > 0 && CompletedCount >= TotalCount;

        public event Action<int> CheckpointCompleted;
        public event Action InspectionStateChanged;

        public Checkpoint[] Checkpoints => checkpoints;
        public Transform PlayerHead => playerHead;
        public Func<int, bool> CompletionGate;

        public void Bind(Checkpoint[] list, Transform head, EVAAudioAtmosphere audio)
        {
            checkpoints = list;
            playerHead = head;
            audioAtmosphere = audio;
        }

        public bool IsCompleted(int index)
        {
            return checkpoints != null && index >= 0 && index < checkpoints.Length && checkpoints[index] != null && checkpoints[index].completed;
        }

        public string GetTitle(int index)
        {
            if (checkpoints == null || index < 0 || index >= checkpoints.Length || checkpoints[index] == null) return "";
            return checkpoints[index].title;
        }

        private void Awake()
        {
            if (playerHead == null && Camera.main != null) playerHead = Camera.main.transform;
            // Stage 4: no proximity completion and no interactable auto-completion.
            // Completion is owned by EVAStage4Controller after the manual operation.
        }

        public void SetInspectionActive(bool active)
        {
            inspectionActive = active;
            InspectionStateChanged?.Invoke();
        }

        public bool CompleteCheckpoint(int index)
        {
            if (checkpoints == null || index < 0 || index >= checkpoints.Length) return false;
            if (CompletionGate == null || !CompletionGate(index)) return false;
            var cp = checkpoints[index];
            if (cp == null || cp.completed) return false;

            cp.completed = true;

            audioAtmosphere?.PlayBoneConductionTap(null, 0.5f, 0.16f);
            Debug.Log($"[EVAInspect] 舱外打卡完成 ({CompletedCount}/{TotalCount})：{cp.title}");
            CheckpointCompleted?.Invoke(index);
            InspectionStateChanged?.Invoke();
            return true;
        }

        public void ResetAllCheckpoints()
        {
            if (checkpoints == null) return;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                var cp = checkpoints[i];
                if (cp == null) continue;
                cp.completed = false;
            }
            FindObjectOfType<EVAStage4Controller>()?.ResetStage();
            InspectionStateChanged?.Invoke();
        }
    }
}
