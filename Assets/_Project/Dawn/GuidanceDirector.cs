using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn
{
    // Layered guidance that follows the player's actual step: read screen -> fetch part -> insert ->
    // operate device -> restart. The target prefers the held part, then the station just touched or
    // read, then a station waiting on an operation, and only then the default first unfinished station.
    [DefaultExecutionOrder(975)]
    public sealed class GuidanceDirector : MonoBehaviour
    {
        const float RecentWindow = 6f;
        const float SwitchMargin = .25f;

        StationOps ops;
        StationMissionManager mission;
        Transform eye;
        GameObject beacon;
        GameObject arrow;
        TMP_Text arrowLabel;
        float lastProgressAt;
        float nextHintAt;
        float nextLookHintAt;
        int lastFixed = -1;
        int lastDiagnosed = -1;
        string lastStep = "";

        public string TargetId { get; private set; } = "";
        public string TargetStep { get; private set; } = "";
        public Vector3 TargetPoint { get; private set; }
        public float IdleSeconds => Time.time - lastProgressAt;
        public bool BeaconVisible => beacon && beacon.activeSelf;
        public bool ArrowVisible => arrow && arrow.activeSelf;

        public void Install(StationOps stationOps, StationMissionManager manager, Transform eyeTransform)
        {
            ops = stationOps;
            mission = manager;
            eye = eyeTransform;
            beacon = MakeMarker("Dawn_Beacon", new Color(1f, .68f, .22f), .045f);
            arrow = MakeMarker("Dawn_Arrow", new Color(.35f, .92f, 1f), .05f);
            arrowLabel = DawnFonts.Label(Place(arrow.transform.position, Quaternion.identity), "ArrowLabel", 420f, 70f, 26f);
            arrowLabel.text = "";
            lastProgressAt = Time.time;
            mission.OnMissionResetEvent.AddListener(HandleReset);
        }

        void OnDestroy()
        {
            if (mission) mission.OnMissionResetEvent.RemoveListener(HandleReset);
            if (beacon) Destroy(beacon);
            if (arrow) Destroy(arrow);
        }

        void HandleReset()
        {
            if (!string.IsNullOrEmpty(TargetId)) DropStationVoice(TargetId);
            ClearTarget();
            lastFixed = -1;
            lastDiagnosed = -1;
            lastProgressAt = Time.time;
            nextHintAt = 0f;
            nextLookHintAt = 0f;
        }

        GameObject MakeMarker(string name, Color color, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.color = color;
            material.SetColor("_BaseColor", color);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.localScale = new Vector3(size, size * 1.6f, size);
            go.transform.rotation = Quaternion.Euler(0f, 45f, 45f);
            go.SetActive(false);
            return go;
        }

        Transform Place(Vector3 worldPosition, Quaternion rotation)
        {
            var canvas = DawnFonts.WorldCanvas(transform, worldPosition, rotation, 420f, 70f);
            canvas.transform.localScale = Vector3.one * .0016f;
            return canvas.transform;
        }

        static void SetActive(GameObject go, bool state)
        {
            if (go && go.activeSelf != state) go.SetActive(state);
        }

        void ClearTarget()
        {
            TargetId = "";
            TargetStep = "";
            TargetPoint = Vector3.zero;
            lastStep = "";
            SetActive(beacon, false);
            SetActive(arrow, false);
            if (arrowLabel) arrowLabel.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!ops || !mission || !mission.IsMissionRunning)
            {
                ClearTarget();
                return;
            }

            var st = SelectTarget();
            if (st == null)
            {
                ClearTarget();
                return;
            }

            string step = StepFor(st);
            Vector3 point = PointFor(st, step);
            bool targetChanged = TargetId != st.id;
            bool stepChanged = lastStep != step;

            TargetId = st.id;
            TargetStep = step;
            TargetPoint = point;

            if (targetChanged || stepChanged)
            {
                // Switching stations must also drop the previous station's queued prompt,
                // even when the step itself stays the same (e.g. observe -> observe).
                if (targetChanged && !string.IsNullOrEmpty(lastStep) && lastTargetId != st.id)
                    DropStationVoice(lastTargetId);
                DropStaleVoice(st, step);
                lastStep = step;
                lastTargetId = st.id;
                lastProgressAt = Time.time;
                if (targetChanged)
                {
                    nextHintAt = 0f;
                    nextLookHintAt = 0f;
                }
            }

            int fixedCount = mission.FixedCount;
            int diagnosed = (mission.IsDiagnosed(0) ? 1 : 0) + (mission.IsDiagnosed(1) ? 1 : 0) + (mission.IsDiagnosed(2) ? 1 : 0);
            if (fixedCount != lastFixed || diagnosed != lastDiagnosed)
            {
                lastFixed = fixedCount;
                lastDiagnosed = diagnosed;
                lastProgressAt = Time.time;
            }

            bool showBeacon = IdleSeconds > 8f;
            SetActive(beacon, showBeacon);
            if (showBeacon)
            {
                float lift = step == "observe" ? .26f : .4f;
                var anchor = point + Vector3.up * lift;
                beacon.transform.position = anchor + Vector3.up * (Mathf.Sin(Time.time * 2f) * .03f);
                beacon.transform.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
            }

            bool showArrow = IdleSeconds > 22f && eye;
            SetActive(arrow, showArrow);
            if (arrowLabel) arrowLabel.gameObject.SetActive(false);
            if (showArrow)
            {
                var toTarget = (point - eye.position).normalized;
                arrow.transform.position = eye.position + toTarget * .55f - Vector3.up * .06f;
                arrow.transform.forward = toTarget;
                arrowLabel.transform.position = arrow.transform.position + Vector3.up * .07f;
                arrowLabel.transform.rotation = Quaternion.LookRotation(arrowLabel.transform.position - eye.position);
                if (arrowLabel) arrowLabel.text = "";
            }

            if (step == "observe" && eye && Time.time > nextLookHintAt)
            {
                var to = st.panel ? st.panel.transform.position - eye.position : Vector3.zero;
                if (to.sqrMagnitude < 7f && Vector3.Dot(eye.forward, to.normalized) > .8f)
                {
                    nextLookHintAt = Time.time + 20f;
                }
            }
        }

        string lastTargetId = "";

        StationOps.StationView SelectTarget()
        {
            var list = ops.Stations;
            // 1) The part in hand decides the station, even if it is not the default first one.
            foreach (var st in list)
                if (!st.completed && st.zeroG && st.zeroG.IsGrabbed) return st;

            var current = Find(s => s.id == TargetId && !s.completed);

            // 2) Station touched (insert/remove/operate) or read within the recent window.
            StationOps.StationView pick = null;
            float best = -1f;
            foreach (var st in list)
            {
                if (st.completed) continue;
                float t = Mathf.Max(st.lastTouchedAt, st.lastObservedAt);
                if (Time.time - t > RecentWindow) continue;
                if (t > best) { best = t; pick = st; }
            }
            if (pick != null)
            {
                if (current != null)
                {
                    float ct = Mathf.Max(current.lastTouchedAt, current.lastObservedAt);
                    if (ct >= best - SwitchMargin) return current;
                }
                return pick;
            }

            // 3) A station waiting on an operation (inserted or ready) keeps the guidance.
            pick = null;
            best = -1f;
            foreach (var st in list)
            {
                if (st.completed) continue;
                if (!st.standby && (st.extra == null || !st.extra.done)) continue;
                if (st.lastTouchedAt > best) { best = st.lastTouchedAt; pick = st; }
            }
            if (pick != null) return pick;

            // 4) Default: first unfinished station.
            return Find(s => !s.completed);
        }

        StationOps.StationView Find(System.Predicate<StationOps.StationView> match)
        {
            foreach (var st in ops.Stations) if (match(st)) return st;
            return null;
        }

        string StepFor(StationOps.StationView st)
        {
            if (st.completed) return "done";
            if (st.extra != null && st.extra.done) return "ready";
            if (st.standby) return "extra";
            var grab = st.prop ? st.prop.GetComponent<XRGrabInteractable>() : null;
            if (grab && grab.isSelected) return "insert";
            if (st.zeroG && st.zeroG.IsInserted) return "extra";
            if (mission.IsDiagnosed(st.index)) return "fetch";
            return "observe";
        }

        Vector3 PointFor(StationOps.StationView st, string step)
        {
            switch (step)
            {
                case "observe":
                    return st.panel ? st.panel.transform.position : SafeSocket(st);
                case "fetch":
                    return st.prop ? st.prop.position : SafeSocket(st);
                case "insert":
                    return SafeSocket(st);
                case "extra":
                    if (st.extra != null && st.extra.interactable) return st.extra.interactable.transform.position;
                    return SafeSocket(st);
                case "ready":
                    return st.restart ? st.restart.transform.position : SafeSocket(st);
                default:
                    return st.root.position;
            }
        }

        static Vector3 SafeSocket(StationOps.StationView st) => st.socket ? st.socket.transform.position : st.root.position;

        void DropStationVoice(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            FlightControlVoice.DropQueued(CodeLine(id));
            FlightControlVoice.DropQueued(FetchLine(id));
            FlightControlVoice.CancelCurrentIf(CodeLine(id));
            FlightControlVoice.CancelCurrentIf(FetchLine(id));
        }

        void DropStaleVoice(StationOps.StationView st, string step)
        {
            string code = CodeLine(st.id);
            string fetch = FetchLine(st.id);
            if (step != "observe")
            {
                FlightControlVoice.DropQueued(code);
                FlightControlVoice.CancelCurrentIf(code);
            }
            if (step != "fetch")
            {
                FlightControlVoice.DropQueued(fetch);
                FlightControlVoice.CancelCurrentIf(fetch);
            }
            if (step != "observe" && step != "fetch")
            {
                FlightControlVoice.DropQueued("guide_00");
                FlightControlVoice.CancelCurrentIf("guide_00");
            }
        }

        static string CodeLine(string id) => id == "Power" ? "power_00" : id == "LifeSupport" ? "life_00" : "bio_00";
        static string FetchLine(string id) => id == "Power" ? "power_01" : id == "LifeSupport" ? "life_01" : "bio_01";

        static string StepLabel(string step)
        {
            switch (step)
            {
                case "observe": return "读屏";
                case "fetch": return "取件";
                case "insert": return "装入";
                case "extra": return "操作设备";
                case "ready": return "按重启";
                default: return "目标";
            }
        }

        // Test hook: fast-forward the idle escalation without waiting half a minute.
        public void SetIdleForTests(float seconds) => lastProgressAt = Time.time - seconds;
    }
}
