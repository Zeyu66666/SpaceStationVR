using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using UnityEngine;

namespace SpaceStationVR.Stage5
{
    [DefaultExecutionOrder(1001)]
    public sealed class Stage5ArtDirector : MonoBehaviour
    {
        Transform kit;
        bool built;

        IEnumerator Start()
        {
            yield return null;
            yield return new WaitForSeconds(.35f);
            Build();
        }

        void Build()
        {
            if (built) return;
            built = true;
            kit = new GameObject("Stage5_DetailKit").transform;
            bool hasHabitat = FindObjectOfType<OrbitHabitat>() != null;
            if (!hasHabitat) BuildSleepCabin();
            if (!FindObjectOfType<OrbitHardware>()) BuildPowerCabinet();
            BuildCupola();
            if (!hasHabitat) BuildAirlock();
            BuildExteriorConsoles();
            Debug.Log("[Stage5] detail kit built: five views, exterior consoles, contact wear.");
        }

        void BuildSleepCabin()
        {
            var bag = Find("SleepCabin1_SleepBag");
            var pillow = Find("SleepCabin1_Pillow");
            var liner = Find("SleepCabin1_InnerLiner");
            var lamp = Find("SleepCabin1_ReadLamp");
            if (bag == null) return;

            Bounds b = Stage5Kit.Bounds(bag);
            Debug.Log("[Stage5] sleep bag bounds c=" + b.center.ToString("F2") + " s=" + b.size.ToString("F2"));
            Quaternion front = Quaternion.LookRotation(Vector3.left, Vector3.up);
            float frontX = b.min.x - .035f;
            var straps = new Stage5Mesh();
            for (int i = -1; i <= 1; i += 2)
            {
                straps.Box(new Vector3(frontX, b.center.y + i * b.extents.y * .24f, b.center.z),
                    Quaternion.identity, new Vector3(.028f, .060f, b.size.z * .82f), new Rect(0, 0, 1, 1));
                straps.Box(new Vector3(frontX - .018f, b.center.y + i * b.extents.y * .24f, b.center.z + b.extents.z * .22f),
                    front, new Vector3(.044f, .074f, .026f), new Rect(0, 0, 1, 1));
            }
            straps.Build("Sleep_Straps", Stage5Surface.Rubber, kit, false);

            var pocket = new Stage5Mesh();
            pocket.Box(new Vector3(frontX - .018f, b.center.y - .28f, b.center.z + .10f), front,
                new Vector3(.030f, .22f, .26f), new Rect(0, 0, 1, 1));
            pocket.Box(new Vector3(frontX - .040f, b.center.y - .18f, b.center.z + .10f), front,
                new Vector3(.020f, .026f, .28f), new Rect(0, 0, 1, 1));
            pocket.Build("Sleep_UtilityPocket", Stage5Surface.WhiteCloth, kit, false);

            var seams = new Stage5Mesh();
            for (int i = -1; i <= 1; i += 2)
                seams.Cylinder(new Vector3(frontX, b.min.y + .12f, b.center.z + i * b.extents.z * .72f),
                    new Vector3(frontX, b.max.y - .12f, b.center.z + i * b.extents.z * .72f), .005f, 6);
            seams.Cylinder(new Vector3(frontX, b.center.y - b.extents.y * .48f, b.center.z - b.extents.z * .65f),
                new Vector3(frontX, b.center.y - b.extents.y * .48f, b.center.z + b.extents.z * .65f), .0045f, 6);
            seams.Build("Sleep_Seams", Stage5Surface.WhiteCloth, kit, false);

            var folded = new Stage5Mesh();
            folded.Box(new Vector3(frontX - .035f, b.min.y + .18f, b.center.z + b.extents.z * .18f),
                front, new Vector3(.075f, .20f, b.size.z * .48f), new Rect(0, 0, 1, 1));
            folded.Build("Sleep_FoldedBlanket", Stage5Surface.Fabric, kit, false);

            if (lamp)
            {
                var lampRenderer = lamp.GetComponent<Renderer>();
                if (lampRenderer) lampRenderer.sharedMaterial = Stage5Surface.LampLens;
                Bounds lb = Stage5Kit.Bounds(lamp);
                var fixture = new Stage5Mesh();
                Vector3 wall = new Vector3(1.78f, lb.center.y, lb.center.z);
                fixture.Cylinder(wall, wall + Vector3.left * .20f, .010f, 8);
                fixture.Cylinder(lb.center + Vector3.up * .06f, lb.center + Vector3.up * .012f, .014f, 8);
                fixture.Cylinder(lb.center + Vector3.left * .04f, lb.center + Vector3.left * .04f + Vector3.down * .016f, .030f, 16);
                fixture.Build("Sleep_LampArm", Stage5Surface.Brushed, kit, true);
                var glow = new Stage5Mesh();
                glow.Cylinder(lb.center + Vector3.left * .04f + Vector3.down * .019f,
                    lb.center + Vector3.left * .04f + Vector3.down * .022f, .019f, 16);
                glow.Build("Sleep_LampLens", Stage5Surface.LampLens, kit, false, false);

                var go = new GameObject("S5_Sleep_ReadingLight");
                go.transform.SetParent(kit, false);
                go.transform.position = lb.center + Vector3.left * .24f + Vector3.down * .22f;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, .72f, .44f);
                light.range = 1.55f;
                light.intensity = .30f;
                light.shadows = LightShadows.None;
                light.renderMode = LightRenderMode.Auto;
                go.AddComponent<Stage5PracticalLight>().Configure(.20f, .75f, 1.40f);
            }

            if (liner)
            {
                Bounds lb = Stage5Kit.Bounds(liner);
                var trim = new Stage5Mesh();
                Vector3 c = lb.center + Vector3.left * (lb.extents.x + .012f);
                trim.Box(c, Quaternion.LookRotation(Vector3.left, Vector3.up), new Vector3(lb.size.z * .92f, .018f, .018f), new Rect(0, 0, 1, 1));
                trim.Build("Sleep_LinerPiping", Stage5Surface.WhiteCloth, kit, false);
            }

            foreach (var r in FindObjectsOfType<Renderer>(true))
            {
                if (!r || !r.sharedMaterial) continue;
                string n = r.sharedMaterial.name;
                if (n == "Mat_Quilted_Pad" || n == "Mat_Hab_Warm") r.sharedMaterial = Stage5Surface.SoftWall;
            }

        }

        void BuildPowerCabinet()
        {
            var glass = Find("Power_Cabinet_ScreenGlass");
            var socket = Find("Socket_Power");
            if (glass == null || socket == null) return;

            Bounds gb = Stage5Kit.Bounds(glass);
            float faceX = gb.min.x - .004f;
            Quaternion face = Quaternion.LookRotation(Vector3.left, Vector3.up);
            var copper = new Stage5Mesh();

            // The recessed socket and red button are original interaction anchors; keep their
            // geometry untouched and add only off-axis service detail around them.
            copper.Cylinder(new Vector3(faceX - .045f, -.57f, .36f), new Vector3(faceX - .045f, -.57f, .30f), .018f, 10);

            // A service cable runs down the outboard edge instead of across the controls.
            var cable = new Stage5Mesh();
            cable.Tube(new[]
            {
                new Vector3(faceX - .01f, -.55f, 1.02f),
                new Vector3(faceX - .035f, -.82f, 1.04f),
                new Vector3(faceX - .035f, -1.16f, 1.02f),
                new Vector3(faceX - .06f, -1.40f, .96f)
            }, .012f, 7);
            cable.Build("Power_ServiceCable", Stage5Surface.Rubber, kit, false);

            var clamps = new Stage5Mesh();
            for (int i = 0; i < 3; i++)
                clamps.Box(new Vector3(faceX - .055f, -.78f - i * .18f, 1.035f), face,
                    new Vector3(.030f, .014f, .042f), new Rect(0, 0, 1, 1));
            clamps.Build("Power_CableClamps", Stage5Surface.Brushed, kit, false);

            var wear = new Stage5Mesh();
            wear.Quad(new Vector3(faceX - .003f, -.82f, .31f), face, new Vector2(.30f, .14f), new Rect(0, .5f, .5f, .5f));
            wear.Quad(new Vector3(faceX - .003f, -.53f, -.24f), face, new Vector2(.15f, .08f), new Rect(0, 0, .5f, .5f));
            wear.Build("Power_WearDecals", Stage5Surface.WearDecal, kit, false, false);

            var warm = new GameObject("S5_Power_TaskLight");
            warm.transform.SetParent(kit, false);
            warm.transform.position = new Vector3(faceX - .24f, .44f, .20f);
            var light = warm.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, .78f, .52f);
            light.intensity = .55f;
            light.range = 2.0f;
            light.spotAngle = 48f;
            light.shadows = LightShadows.None;
            warm.transform.rotation = Quaternion.LookRotation((new Vector3(faceX, -.12f, .15f) - warm.transform.position).normalized, Vector3.up);
            warm.AddComponent<Stage5PracticalLight>().Configure(.22f, 1.0f, 1.55f);

            copper.Build("Power_Contacts", Stage5Surface.Copper, kit, false);
        }

        void BuildCupola()
        {
            // The round port includes its own frame and attached fasteners.
            if (GameObject.Find("Orbit_PortRing")) return;
            var frame = Find("Window_Cupola_OuterRing");
            if (frame == null) return;

            Bounds fb = Stage5Kit.Bounds(frame);
            var metal = new Stage5Mesh();
            // Inner sill, latch covers and four fasteners around the cupola aperture.
            metal.Box(new Vector3(0f, fb.min.y + .055f, -7.94f), Quaternion.identity,
                new Vector3(2.64f, .055f, .14f), new Rect(0, 0, 1, 1));
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 1.24f, .12f + Mathf.Sin(a) * .94f, -7.98f);
                metal.Cylinder(p + Vector3.forward * .02f, p + Vector3.back * .02f, .018f, 8);
            }
            metal.Build("Cupola_Sill", Stage5Surface.DarkMetal, kit, true);

            var smudge = new Stage5Mesh();
            smudge.Quad(new Vector3(-1.02f, .20f, -8.125f), Quaternion.identity, new Vector2(.55f, .05f), new Rect(.5f, 0f, .5f, .5f));
            smudge.Quad(new Vector3(.95f, -.10f, -8.122f), Quaternion.identity, new Vector2(.34f, .035f), new Rect(0f, .5f, .5f, .5f));
            smudge.Build("Cupola_GlassSmudges", Stage5Surface.WearDecal, kit, false, false);

        }

        void BuildAirlock()
        {
            if (Find("EVA_Airlock_Ladder") == null) return;

            var metal = new Stage5Mesh();
            var hazard = new Stage5Mesh();
            float z = 7.82f;
            metal.Box(new Vector3(0f, -1.515f, z), Quaternion.identity, new Vector3(2.25f, .045f, .34f), new Rect(0, 0, 1, 1));
            for (int i = -2; i <= 2; i++)
            {
                hazard.Box(new Vector3(i * .38f, -1.486f, z - .13f), Quaternion.identity,
                    new Vector3(.30f, .008f, .07f), new Rect(0, 0, 1, 1));
            }
            metal.Box(new Vector3(-1.06f, -1.43f, 8.47f), Quaternion.identity, new Vector3(.18f, .08f, .22f), new Rect(0, 0, 1, 1));
            metal.Box(new Vector3(1.06f, -1.43f, 8.47f), Quaternion.identity, new Vector3(.18f, .08f, .22f), new Rect(0, 0, 1, 1));

            metal.Build("Airlock_Threshold", Stage5Surface.DarkMetal, kit, true);
            hazard.Build("Airlock_Hazard", Stage5Surface.AmberGlow, kit, false);

            var lipLight = new GameObject("S5_Airlock_ThresholdLight");
            lipLight.transform.SetParent(kit, false);
            lipLight.transform.position = new Vector3(0f, -.95f, 8.02f);
            var ll = lipLight.AddComponent<Light>();
            ll.type = LightType.Point;
            ll.color = new Color(1f, .68f, .36f);
            ll.range = 1.5f;
            ll.intensity = .34f;
            ll.shadows = LightShadows.None;

        }

        void BuildExteriorConsoles()
        {
            var groups = new[]
            {
                Find("Stage4_SolarGroup"),
                Find("Stage4_ThermalGroup"),
                Find("Stage4_ArmDockGroup")
            };
            foreach (var group in groups)
            {
                if (!group || group.GetComponent<SpaceStationVR.Dawn.OrbitArray>() || group.GetComponent<SpaceStationVR.Dawn.OrbitField>() || group.Find("Orbit_FootBoard")) continue;
                var bracket = group.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name.Contains("Bracket") || t.name.Contains("Panel") || t.name.Contains("Mast"));
                if (!bracket) continue;
                var r = bracket.GetComponentInChildren<Renderer>(true);
                if (!r) continue;
                r.sharedMaterial = Stage5Surface.PaintCool;
                Bounds b = new Bounds(r.transform.position, r.transform.localScale);
                Quaternion face = group.rotation;
                var back = new Stage5Mesh();
                Vector3 center = b.center - group.forward * .035f;
                back.Box(center, face, new Vector3(b.size.x * 1.045f, b.size.y * 1.08f, .065f), new Rect(0, 0, 1, 1));
                back.ToLocal(group.worldToLocalMatrix);
                back.Build(group.name + "_Enclosure", Stage5Surface.PaintCool, group, true);
                var trim = new Stage5Mesh();
                Vector3 front = b.center + group.forward * .004f;
                trim.Box(front + group.up * (b.extents.y + .015f), face,
                    new Vector3(b.size.x + .02f, .018f, .022f), new Rect(0, 0, 1, 1));
                trim.Box(front - group.up * (b.extents.y + .015f), face,
                    new Vector3(b.size.x + .02f, .018f, .022f), new Rect(0, 0, 1, 1));
                for (int i = -1; i <= 1; i += 2)
                    Stage5Kit.Screw(trim, front + group.right * i * (b.extents.x + .008f), face, .006f);
                trim.ToLocal(group.worldToLocalMatrix);
                trim.Build(group.name + "_Bevel", Stage5Surface.DarkMetal, group, false);

                Transform root = group.name.Contains("Solar") ? Find("Solar_Gimbal_Port")
                    : group.name.Contains("Thermal") ? Find("EVA_ExtInspect_Thermal") : Find("EVA_ArmFootRestraint");
                if (root)
                {
                    var strutGo = new GameObject("S5_ConsoleStruts");
                    strutGo.transform.SetParent(group, false);
                    var fromA = new GameObject("A").transform;
                    fromA.SetParent(group, false);
                    fromA.position = center - group.right * b.extents.x * .72f - group.up * b.extents.y * .55f;
                    var fromB = new GameObject("B").transform;
                    fromB.SetParent(group, false);
                    fromB.position = center + group.right * b.extents.x * .72f - group.up * b.extents.y * .55f;
                    var to = new GameObject("Root").transform;
                    to.SetParent(kit, true);
                    to.position = root.position;
                    var s1 = strutGo.AddComponent<Stage5Strut>();
                    s1.from = fromA; s1.to = to; s1.radius = .011f;
                    var s2 = strutGo.AddComponent<Stage5Strut>();
                    s2.from = fromB; s2.to = to; s2.radius = .011f;
                }

                if (group.name.Contains("Solar"))
                {
                    var buttons = group.GetComponentsInChildren<Transform>(true)
                        .Where(t => t.name == "Stage4_Solar_A" || t.name == "Stage4_Solar_B").ToArray();
                    foreach (var btn in buttons)
                    {
                        var br = btn.GetComponentInChildren<Renderer>(true);
                        if (!br) continue;
                        var frame = new Stage5Mesh();
                        Bounds bb = new Bounds(btn.position, btn.localScale);
                        frame.Box(bb.center - group.forward * .028f, group.rotation,
                            new Vector3(bb.size.x * 1.16f, bb.size.y * 1.20f, .018f), new Rect(0, 0, 1, 1));
                        for (int sx = -1; sx <= 1; sx += 2)
                            for (int sy = -1; sy <= 1; sy += 2)
                                Stage5Kit.Screw(frame, bb.center + group.right * sx * bb.extents.x * .53f
                                    + group.up * sy * bb.extents.y * .54f - group.forward * .038f, group.rotation, .0055f);
                        frame.ToLocal(btn.worldToLocalMatrix);
                        frame.Build(btn.name + "_Inset", Stage5Surface.Brushed, btn, false);

                        var lip = new Stage5Mesh();
                        Vector3 fc = bb.center + group.forward * .022f;
                        lip.Box(fc + group.up * (bb.extents.y + .012f), group.rotation,
                            new Vector3(bb.size.x + .03f, .014f, .022f), new Rect(0, 0, 1, 1));
                        lip.Box(fc - group.up * (bb.extents.y + .012f), group.rotation,
                            new Vector3(bb.size.x + .03f, .014f, .022f), new Rect(0, 0, 1, 1));
                        lip.ToLocal(btn.worldToLocalMatrix);
                        lip.Build(btn.name + "_FaceTrim", Stage5Surface.Ceramic, btn, false);
                    }

                    var edge = new Stage5Mesh();
                    edge.Box(b.center + group.forward * .018f + group.up * (b.extents.y + .022f), group.rotation,
                        new Vector3(b.size.x * .94f, .008f, .012f), new Rect(0, 0, 1, 1));
                    edge.ToLocal(group.worldToLocalMatrix);
                    edge.Build("S5_Solar_EdgeLight", Stage5Surface.CyanGlow, group, false, false);

                    var lampGo = new GameObject("S5_SolarConsoleLight");
                    lampGo.transform.SetParent(group, false);
                    lampGo.transform.position = b.center + group.forward * .55f + group.up * .35f;
                    var lamp = lampGo.AddComponent<Light>();
                    lamp.type = LightType.Point;
                    lamp.color = new Color(.63f, .81f, 1f);
                    lamp.intensity = .70f;
                    lamp.range = 2.0f;
                    lamp.shadows = LightShadows.None;

                    var solarPort = Find("Solar_Gimbal_Port");
                    if (solarPort)
                    {
                        var cable = new Stage5Mesh();
                        Stage5Kit.Cable(cable, b.center - group.up * b.extents.y * .8f - group.right * b.extents.x * .4f,
                            solarPort.position + group.up * .1f, .05f, .012f);
                        cable.Build("S5_Solar_ServiceCable", Stage5Surface.Rubber, kit, false);
                    }
                }
            }
        }

        static Transform Find(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static Material FindMaterial(string name)
        {
            foreach (var r in FindObjectsOfType<Renderer>(true))
                if (r.sharedMaterial && r.sharedMaterial.name == name) return r.sharedMaterial;
            return null;
        }
    }

    internal sealed class Stage5PracticalLight : MonoBehaviour
    {
        Light lamp;
        float baseIntensity = 1f;

        public void Configure(float onIntensity, float offIntensity, float range)
        {
            lamp = GetComponent<Light>();
            baseIntensity = onIntensity;
            if (lamp) { lamp.range = range; lamp.intensity = offIntensity; }
        }

        void Update()
        {
            var mission = StarPatrol.UI.StationMissionManager.Instance;
            if (lamp && mission)
            {
                float target = mission.IsPowerFixed ? baseIntensity : baseIntensity * .45f;
                lamp.intensity = Mathf.MoveTowards(lamp.intensity, target, Time.deltaTime * .55f);
            }
        }
    }
}


