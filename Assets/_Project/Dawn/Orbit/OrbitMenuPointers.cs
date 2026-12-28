using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.EventSystems;

namespace SpaceStationVR.Dawn
{
    public sealed partial class OrbitMenu
    {
        readonly List<Button> menuButtons=new List<Button>();
        readonly LineRenderer[] grips=new LineRenderer[2], beams=new LineRenderer[2];
        readonly LineRenderer[] tips=new LineRenderer[2];
        readonly LineRenderer[] rings=new LineRenderer[2];
        readonly XRRayInteractor[] handRays=new XRRayInteractor[2];
        readonly GameObject[] models=new GameObject[2];
        readonly Dictionary<Material,Material> gripMaterials=new Dictionary<Material,Material>();
        Material flightMaterial;
        readonly bool[] held=new bool[2], connected=new bool[2];
        LineRenderer centreDot;
        Material pointerMaterial;
        XRRayInteractor[] menuRays;
        bool anchored;

        LineRenderer Indicator(string label,float width,Color color)
        {
            var go=new GameObject(label){layer=StageLayer};
            go.transform.SetParent(transform,false);
            var line=go.AddComponent<LineRenderer>();
            line.sharedMaterial=pointerMaterial;
            // World-space UI sorting takes precedence over material render queue.
            line.sortingOrder=shell.sortingOrder+2;
            line.useWorldSpace=true;
            line.positionCount=2;
            line.numCapVertices=6;
            line.startWidth=line.endWidth=width;
            line.startColor=line.endColor=color;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;
            line.enabled=false;
            return line;
        }

        void StartPointers()
        {
            menuRays=rig.GetComponentsInChildren<XRRayInteractor>(true);
            foreach(var ray in menuRays)
            {
                if(ray is XRGazeInteractor || !ray.enableUIInteraction) continue;
                var controller=ray.GetComponentInParent<ActionBasedController>(true);
                if(!controller) continue;
                int side=controller.name=="Left Controller"?0:controller.name=="Right Controller"?1:-1;
                if(side<0) continue;
                handRays[side]=ray;
                if(Application.platform==RuntimePlatform.Android)
                {
                    if(ray.TryGetComponent<XRInteractorLineVisual>(out var stock)) stock.enabled=false;
                    if(!models[side]) InstallGrip(side,controller.transform);
                }
            }
            if(!centreDot)
            {
                pointerMaterial=new Material(Resources.Load<Shader>("Orbit/VisorUIOverlay"));
                flightMaterial=new Material(pointerMaterial);
                flightMaterial.SetInt("_DepthTest",(int)UnityEngine.Rendering.CompareFunction.LessEqual);
                centreDot=Indicator("Menu gaze",.012f,Color.white);
                for(int i=0;i<2;i++)
                {
                    Color c=i==0?new Color(.25f,.91f,1):new Color(1,.72f,.22f);
                    grips[i]=Indicator("Menu grip "+i,.024f,c);
                    rings[i]=Indicator("Tracking ring "+i,.006f,c);
                    var ring=rings[i];
                    ring.useWorldSpace=false;
                    ring.loop=true;
                    ring.positionCount=24;
                    for(int j=0;j<ring.positionCount;j++)
                    {
                        float angle=j*2*Mathf.PI/ring.positionCount;
                        ring.SetPosition(j,new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*.038f);
                    }
                    beams[i]=Indicator("Menu aim "+i,.003f,c);
                    tips[i]=Indicator("Menu target "+i,.018f,c);
                    tips[i].sortingOrder++;
                }
            }
            SetPointerSpace(true);
            Application.onBeforeRender-=AlignBeamOrigins;
            Application.onBeforeRender+=AlignBeamOrigins;
            held[0]=held[1]=true;
            Debug.Log($"[OrbitXR] menu rays={menuRays.Length} mask={StageMask} ui={EventSystem.current?.currentInputModule}");
        }

        void StopPointers()
        {
            if(!centreDot) return;
            centreDot.enabled=false;
            for(int i=0;i<2;i++) grips[i].enabled=rings[i].enabled=beams[i].enabled=tips[i].enabled=false;
            SetPointerSpace(false);
        }

        void InstallGrip(int side,Transform trackedHand)
        {
            // The SDK prefab contains its model-to-grip transform. It belongs at
            // the unfiltered tracked node, never at the stabilized UI aim point.
            var prefab=Resources.Load<GameObject>(side==0?"Controller/Neo 3 L":"Controller/Neo 3 R");
            var shader=Resources.Load<Shader>("Orbit/NeoGrip");
            if(!prefab || !shader) return;
            var model=Instantiate(prefab,trackedHand,false);
            models[side]=model;
            foreach(var mesh in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats=mesh.sharedMaterials;
                for(int j=0;j<mats.Length;j++)
                {
                    var src=mats[j];
                    if(!src) continue;
                    if(!gripMaterials.TryGetValue(src,out var stereo))
                    {
                        stereo=new Material(shader){mainTexture=src.mainTexture};
                        gripMaterials.Add(src,stereo);
                    }
                    mats[j]=stereo;
                }
                mesh.sharedMaterials=mats;
                mesh.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Debug.Log($"[OrbitXR] grip={model.name} parent={trackedHand.name} offset={model.transform.localPosition:F4}");
        }

        // XRI refreshes the grip at BeforeRender. Only move the beam's base here.
        // The far end still represents the hit used by the input module.
        [BeforeRenderOrder(200)]
        void AlignBeamOrigins()
        {
            if(!isActiveAndEnabled) return;
            for(int i=0;i<2;i++)
            {
                if(!models[i] || !models[i].activeInHierarchy || !beams[i].enabled) continue;
                beams[i].SetPosition(0,models[i].transform.position);
            }
        }

        void SetPointerSpace(bool menu)
        {
            void Set(LineRenderer line)
            {
                line.gameObject.layer=menu?StageLayer:0;
                line.sharedMaterial=menu?pointerMaterial:flightMaterial;
            }
            for(int i=0;i<2;i++)
            {
                Set(grips[i]); Set(rings[i]); Set(beams[i]); Set(tips[i]);
                if(models[i]) SetLayer(models[i].transform,menu?StageLayer:0);
            }
        }

        void DrawGrip(int i,Vector3 start,Quaternion orientation)
        {
            if(models[i] && models[i].transform.parent.gameObject.activeInHierarchy)
            {
                if(!models[i].activeSelf) models[i].SetActive(true);
                grips[i].enabled=rings[i].enabled=false;
                return;
            }
            Draw(grips[i],start-orientation*new Vector3(0,.08f,.035f),start);
            rings[i].transform.SetPositionAndRotation(start+orientation*Vector3.forward*.023f,orientation);
            rings[i].enabled=true;
        }

        // XRI decides what can be interacted with. Never cast a second ray through
        // an obstacle or submit another click while the station is in control.
        static bool TryHeldContact(XRRayInteractor ray,out Vector3 contact)
        {
            // Keep showing the original contact even if turning the part brings
            // a different face under the beam or the ray now hits the cabinet.
            if(ray && ray.isActiveAndEnabled && ray.hasSelection &&
               ray.interactablesSelected[0] is XRGrabInteractable part && part.useDynamicAttach)
            {
                contact=part.GetAttachTransform(ray).position;
                return true;
            }
            contact=default;
            return false;
        }

        void UpdateFlightPointers()
        {
            if(!centreDot) return;
            if(OrbitTraverse.HasControl)
            {
                for(int i=0;i<2;i++)
                {
                    grips[i].enabled=rings[i].enabled=beams[i].enabled=tips[i].enabled=false;
                    if(models[i] && models[i].activeSelf) models[i].SetActive(false);
                }
                return;
            }
            for(int i=0;i<2;i++)
            {
                var device=InputDevices.GetDeviceAtXRNode(i==0?XRNode.LeftHand:XRNode.RightHand);
                var ray=handRays[i];
                if(!device.TryGetFeatureValue(CommonUsages.devicePosition,out var pos) ||
                   !device.TryGetFeatureValue(CommonUsages.deviceRotation,out var rot) ||
                   (device.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked) && !tracked))
                {
                    grips[i].enabled=rings[i].enabled=beams[i].enabled=tips[i].enabled=false;
                    if(models[i]) models[i].SetActive(false);
                    continue;
                }
                var space=eye.transform.parent;
                var start=space.TransformPoint(pos);
                var orientation=space.rotation*rot;
                DrawGrip(i,start,orientation);
                bool valid=false;
                Vector3 end;
                if(TryHeldContact(ray,out end)) valid=true;
                else if(!ray || !ray.isActiveAndEnabled || !ray.TryGetHitInfo(out end,out _,out _,out valid))
                {
                    var source=ray && ray.isActiveAndEnabled?ray.rayOriginTransform:null;
                    end=source?source.position+source.forward*2f:start+orientation*Vector3.forward*2f;
                }
                end=Vector3.MoveTowards(end,eye.transform.position,.009f);
                Draw(beams[i],start,end);
                Draw(tips[i],end-eye.transform.right*.0015f,end+eye.transform.right*.0015f);
                tips[i].startColor=tips[i].endColor=valid?Color.green:beams[i].startColor;
            }
        }

        static void Draw(LineRenderer line,Vector3 a,Vector3 b)
        {
            line.SetPosition(0,a);
            line.SetPosition(1,b);
            line.enabled=true;
        }

        // The menu consists of coplanar world-space buttons. This path only
        // submits on a button edge, never by dwelling or by looking alone.
        Button Target(Ray aim,out Vector3 point)
        {
            point=aim.GetPoint(1.6f);
            if(!new Plane(root.forward,root.position).Raycast(aim,out float d) || d>5) return null;
            point=aim.GetPoint(d);
            for(int j=menuButtons.Count-1;j>=0;j--)
            {
                var b=menuButtons[j];
                if(!b || !b.isActiveAndEnabled || !b.IsInteractable()) continue;
                var rect=(RectTransform)b.transform;
                if(rect.rect.Contains(rect.InverseTransformPoint(point))) return b;
            }
            return null;
        }

        void UpdatePointers()
        {
            var head=eye.transform;
            if(!anchored && page==Page.Home && XRSettings.isDeviceActive &&
                InputDevices.GetDeviceAtXRNode(XRNode.Head).TryGetFeatureValue(CommonUsages.isTracked,out bool tracked) && tracked)
            {
                anchored=true;
                Anchor();
            }
            // A/X confirms the head reticle even if a controller has no aim pose.
            var gaze=Target(new Ray(head.position,head.forward),out var p);
            Draw(centreDot,p-head.right*.001f,p+head.right*.001f);
            centreDot.startColor=centreDot.endColor=gaze?Color.green:Color.white;
            Button submit=null;
            for(int i=0;i<2;i++)
            {
                var dev=InputDevices.GetDeviceAtXRNode(i==0?XRNode.LeftHand:XRNode.RightHand);
                bool primary=dev.TryGetFeatureValue(CommonUsages.primaryButton,out bool a) && a;
                bool trigger=(dev.TryGetFeatureValue(CommonUsages.triggerButton,out bool t) && t) ||
                    (dev.TryGetFeatureValue(CommonUsages.trigger,out float pull) && pull>.65f);
                bool down=(primary || trigger) && !held[i];
                held[i]=primary || trigger;
                grips[i].enabled=rings[i].enabled=beams[i].enabled=tips[i].enabled=false;
                if(connected[i]!=dev.isValid)
                {
                    connected[i]=dev.isValid;
                    Debug.Log($"[OrbitXR] hand={i} connected={dev.isValid} name={dev.name}");
                }
                if(primary && down) submit=gaze;
                bool nativeSurface=false;
                bool native=false;
                Button nativeButton=null;
                Vector3 nativeEnd=default;
                foreach(var ray in menuRays)
                {
                    if(!ray || !ray.isActiveAndEnabled || !ray.enableUIInteraction || ray.raycastMask.value!=StageMask) continue;
                    var controller=ray.GetComponentInParent<ActionBasedController>();
                    if(!controller || controller.name!=(i==0?"Left Controller":"Right Controller")) continue;
                    bool hitMenu=ray.TryGetCurrentUIRaycastResult(out var hit) && hit.gameObject && hit.gameObject.transform.IsChildOf(root);
                    if(hitMenu)
                    {
                        nativeSurface=true;
                        nativeEnd=hit.worldPosition;
                        nativeButton=hit.gameObject.GetComponentInParent<Button>();
                        native=nativeButton && nativeButton.IsInteractable();
                        if(native) break;
                    }
                }
                if(!dev.TryGetFeatureValue(CommonUsages.devicePosition,out var pos) ||
                    !dev.TryGetFeatureValue(CommonUsages.deviceRotation,out var rot) ||
                    (dev.TryGetFeatureValue(CommonUsages.isTracked,out bool valid) && !valid))
                {
                    if(models[i]) models[i].SetActive(false);
                    if(down && trigger && !native && !nativeSurface) submit=gaze;
                    continue;
                }
                var origin=head.parent;
                var start=origin.TransformPoint(pos);
                var orientation=origin.rotation*rot;
                var forward=orientation*Vector3.forward;
                DrawGrip(i,start,orientation);
                Vector3 end;
                Button target;
                // When XRI hits the menu canvas (including an active modal backing),
                // never fall back to the flat plane button list and punch through.
                if(nativeSurface) { target=native?nativeButton:null; end=nativeEnd; }
                else target=Target(new Ray(start,forward),out end);
                Draw(beams[i],start,end);
                Draw(tips[i],end-head.right*.0015f,end+head.right*.0015f);
                tips[i].startColor=tips[i].endColor=target?Color.green:beams[i].startColor;
                if(down && primary && !gaze) submit=target;
                if(down && trigger && !primary && !native && !nativeSurface) submit=target;
                if(down) Debug.Log($"[OrbitXR] hand={i} trigger={trigger} native={native} surface={nativeSurface} aim={target?.name} gaze={gaze?.name} fallback={submit?.name}");
            }
            if(submit && EventSystem.current)
                ExecuteEvents.Execute(submit.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);
        }
    }
}
