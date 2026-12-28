using System;
using System.Collections.Generic;
using System.Linq;
using SpaceStationVR.EVA;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn
{
    [DefaultExecutionOrder(950)]
    public sealed class OrionEquipment : MonoBehaviour
    {
        sealed class Glove
        {
            public GameObject model;
            public AnimationClip curl;
            public float sampled = -1, lastWrap;
            Transform[] joints;
            Quaternion[] curled;
            float[] flex;

            // The short outer fingers reach the shaft sooner. Curl the two
            // longer fingers farther around it without closing the whole fist.
            public void PrepareRailGrip()
            {
                var weights=new Dictionary<string,float>{
                    {"Index_3",.84f}, {"Middle_2",.31f}, {"Middle_3",1f},
                    {"Ring_2",.20f}, {"Ring_3",1f}, {"Little_3",.15f}
                };
                joints=model.GetComponentsInChildren<Transform>(true).Where(t=>weights.ContainsKey(t.name)).ToArray();
                curl.SampleAnimation(model,curl.length);
                curled=joints.Select(t=>t.localRotation).ToArray();
                flex=joints.Select(t=>weights[t.name]).ToArray();
                curl.SampleAnimation(model,0);
            }

            public void Pose(float grip,float wrap)
            {
                if(Mathf.Abs(sampled-grip)<.002f && Mathf.Abs(lastWrap-wrap)<.002f) return;
                sampled=grip; lastWrap=wrap;
                curl.SampleAnimation(model,curl.length*grip);
                if(wrap<=0 || joints==null) return;
                for(int i=0;i<joints.Length;i++)
                    joints[i].localRotation=Quaternion.Slerp(joints[i].localRotation,curled[i],flex[i]*wrap);
            }
        }
        sealed class Hand
        {
            public Transform mount;
            public ActionBasedController controller;
            public XRBaseInteractor[] interactors;
            public Glove cabin, eva;
            public float grip;
            public int side;
        }

        readonly List<Hand> hands = new List<Hand>();
        EVASuitController suit;
        EVADesktopPreviewController desktop;
        DawnSequence wake;
        Material surface, handFabric;
        OrbitCrew body;

        GameObject Model(string id, Transform parent)
        {
            var go = Instantiate(Resources.Load<GameObject>("Orion/" + id), parent, false);
            go.name = "Orion_" + id;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterial = id.Contains("Glove") ? handFabric : surface;
            return go;
        }

        Glove LoadGlove(string id, Transform mount)
        {
            var go = Model(id, mount);
            // The imported glove FBX has no Animator. SampleAnimation of its non-legacy
            // curl clip needs a live Animator outside the Editor, so add an empty one.
            var animator = go.GetComponent<Animator>();
            if (animator == null) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.enabled = true;
            AddSleeve(go.transform,id.StartsWith("EVA"));
            var glove=new Glove { model = go, curl = Resources.LoadAll<AnimationClip>("Orion/" + id)
                .First(clip => !clip.name.StartsWith("__")) };
            if(id.StartsWith("EVA")) glove.PrepareRailGrip();
            go.SetActive(false);
            return glove;
        }

        bool useBody;
        readonly List<Mesh> sleeves = new List<Mesh>();
        void AddSleeve(Transform root, bool eva)
        {
            var sleeve = new GameObject("PressureCuff",typeof(MeshFilter),typeof(MeshRenderer));
            sleeve.transform.SetParent(root,false);
            var mesh = new Mesh { name = "Orion wrist seal" };
            sleeves.Add(mesh);
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            float[] depth = { .032f,.048f,.057f,.061f,.075f,.080f,.091f,.104f,.14f,.195f,.29f };
            float[] radius = { .031f,.036f,.039f,.042f,.042f,.045f,.046f,.05f,.057f,.066f,.074f };
            // The crew sleeve includes its own retaining rings. Stop before
            // the decorative bands so the two sets of rings cannot intersect.
            for(int j=0;j<(useBody?5:depth.Length);j++)
            {
                int tile=j<5?1:j==5?(eva?2:3):j==6?1:eva?0:4;
                for(int i=0;i<16;i++)
                {
                    float a = i*Mathf.PI/8;
                    points.Add(new Vector3(Mathf.Cos(a)*radius[j],-depth[j],Mathf.Sin(a)*radius[j]*.8f));
                    uv.Add(new Vector2((tile%4+.5f)/4,1-(tile/4+.5f)/4));
                    if(j==0) continue;
                    int k=j*16+i, next=j*16+(i+1)%16;
                    faces.AddRange(new[]{k-16,next-16,k,k,next-16,next});
                }
            }
            mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents();
            sleeve.GetComponent<MeshFilter>().sharedMesh=mesh;
            sleeve.GetComponent<MeshRenderer>().sharedMaterial=handFabric;
        }
        void OnDestroy() { foreach(var sleeve in sleeves) Destroy(sleeve); if(handFabric) Destroy(handFabric); }

        GameObject Fit(string id, Transform anchor)
        {
            foreach (var r in anchor.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            var go = Model(id, anchor);
            go.transform.SetPositionAndRotation(anchor.position, Quaternion.Euler(0, -43.35f, 0) * go.transform.localRotation);
            return go;
        }

        public void Install(Dictionary<string,Transform> nodes)
        {
            surface = Resources.Load<Material>("Orion/SuitSurface");
            handFabric=new Material(surface){name="Orion · textile glove"};
            // Match the neutral fabric of the pressure sleeve under white cabin
            // lamps and hard sunlight. Preserve the separate visor/suit material.
            handFabric.SetColor("_BaseColor",new Color(.865f,.858f,.847f,1));
            handFabric.SetFloat("_Smoothness",.36f);
            suit = nodes["EVA_SystemRoot"].GetComponent<EVASuitController>();
            desktop = suit.GetComponent<EVADesktopPreviewController>();
            wake = GetComponent<DawnSequence>();
            Fit("OrionSuit",nodes["EVA_Suit_Display"]);
            var helmet=Fit("OrionHelmet",nodes["EVA_Helmet_Prop"]);
            suit.FitHelmetHitVolume(helmet);
            HideLegacyHandsOnRig();
            useBody=Resources.Load<GameObject>("Orbit/Crew"+(FlightHardware.Lite?"Lite":""))!=null;
            foreach (var side in new[]{-1,1})
            {
                string suffix = side < 0 ? "L" : "R";
                var ctrl = nodes[side < 0 ? "Left Controller" : "Right Controller"];
                var mount = new GameObject("Orion_Wrist_" + suffix).transform;
                mount.SetParent(ctrl,false);
                // Hide the legacy controller/hand visuals; the Orion glove replaces them.
                // Wrist HUD props stay visible.
                foreach (var r in ctrl.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.transform.IsChildOf(mount)) continue;
                    if (IsLegacyHandVisual(r.name)) r.enabled = false;
                }
                hands.Add(new Hand { mount = mount, controller = ctrl.GetComponent<ActionBasedController>(),
                    side = side, interactors = ctrl.GetComponentsInChildren<XRBaseInteractor>(true),
                    cabin = LoadGlove("Glove_Indoor_" + suffix,mount),
                    eva = LoadGlove("EVA_Glove_" + suffix,mount) });
            }
            if(useBody)
            {
                nodes.TryGetValue("EVA_FP_ChestDCM_Root",out var mount);
                body=gameObject.AddComponent<OrbitCrew>();
                body.Install(GetComponentInChildren<Camera>().transform,hands[0].mount,hands[1].mount,suit,mount);
            }
        }

        static bool IsLegacyHandVisual(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.IndexOf("Wrist", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (name.IndexOf("Mirror", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (name.IndexOf("Checklist", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            foreach (var token in LegacyVisualTokens)
                if (name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static readonly string[] LegacyVisualTokens =
        { "Glove", "Controller", "Poke", "Cylinder", "Trigger", "TouchPad", "ThumbStick", "Bumper", "Hand", "Button" };

        static bool IsUnderOrion(Transform t)
        {
            while (t != null)
            {
                if (t.name.StartsWith("Orion_")) return true;
                t = t.parent;
            }
            return false;
        }

        void HideLegacyHandsOnRig()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || IsUnderOrion(r.transform)) continue;
                if (IsLegacyHandVisual(r.name)) r.enabled = false;
            }
        }
        void LateUpdate()
        {
            bool pc = desktop && desktop.IsDesktopPreviewActive;
            bool scriptedClimb = !pc && OrbitTraverse.HasControl;
            foreach (var hand in hands)
            {
                var model = hand.controller.model;
                if (model && model.gameObject.activeSelf && !hand.mount.IsChildOf(model)) model.gameObject.SetActive(false);
                // The desktop controller driver is paused while the berth opens. Pose only
                // the glove meshes here. Tracked hands always follow their real controllers,
                // except during scripted ladder/handrail climbs on Android where EVA gloves animate.
                var berth = wake.BerthView;
                bool visible = wake.HandsVisible && (Application.platform!=RuntimePlatform.Android || scriptedClimb);
                hand.cabin.model.SetActive(visible && !suit.IsSuitWorn);
                hand.eva.model.SetActive(visible && suit.IsSuitWorn);
                if (!visible) continue;
                int s = hand.side;
                // Desktop controller poses point back toward the camera. XR uses tracked grip space.
                var parent = (pc || scriptedClimb) ? transform : hand.controller.transform;
                if (hand.mount.parent != parent) hand.mount.SetParent(parent,false);
                if (scriptedClimb && Camera.main)
                {
                    var camTf = Camera.main.transform;
                    Quaternion flat = Quaternion.Euler(0f, camTf.eulerAngles.y, 0f);
                    hand.mount.position = camTf.position + flat * new Vector3(s * .28f, -.34f, .30f);
                    hand.mount.rotation = flat * Quaternion.Euler(14f, 180f - s * 8f, 180f - s * 7f) * Quaternion.Euler(90f, 0f, 0f);
                }
                else
                {
                    hand.mount.position = hand.controller.transform.TransformPoint(pc ? Vector3.zero : new Vector3(0,-.022f,-.087f));
                    hand.mount.rotation = hand.controller.transform.rotation * Quaternion.Euler(pc ? 8 : 0, (pc ? 180 : 0) - s * 5, 180 - s * (pc ? 7 : 27))
                        * Quaternion.Euler(90,0,0);
                }
                if (pc && berth)
                {
                    float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .94f, wake.Release));
                    hand.mount.position = berth.TransformPoint(new Vector3(
                        s * Mathf.Lerp(.24f, .18f, lift), Mathf.Lerp(-.36f, -.115f, lift), .39f));
                    hand.mount.rotation = berth.rotation * Quaternion.Euler(14f + 18f * lift, 180f - s * 8f, 0f)
                        * Quaternion.Euler(8f, 180f - s * 5f, 180f - s * 7f) * Quaternion.Euler(90f, 0f, 0f);
                }
                float grip = 0;
                if (pc || scriptedClimb) grip = pc && s > 0 && desktop.HeldProp ? .79f : .18f;
                else
                {
                    var device = InputDevices.GetDeviceAtXRNode(s < 0 ? XRNode.LeftHand : XRNode.RightHand);
                    device.TryGetFeatureValue(CommonUsages.grip,out grip);
                    foreach (var interactor in hand.interactors)
                        if (interactor && interactor.hasSelection) grip = Mathf.Max(grip,.84f);
                }
                if(body && (pc || scriptedClimb)) grip=body.PoseHand(s,hand.mount,grip);
                hand.grip = Mathf.MoveTowards(hand.grip,grip,Time.deltaTime * 8);
                var active = suit.IsSuitWorn ? hand.eva : hand.cabin;
                float wrap=(pc || scriptedClimb) && body && suit.IsSuitWorn ? body.RailLock(s)*Mathf.InverseLerp(.38f,.53f,hand.grip) : 0;
                active.Pose(hand.grip,wrap);
            }
        }
    }
}



