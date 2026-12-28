using SpaceStationVR.EVA;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using static SpaceStationVR.Dawn.FlightHardware;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    [DefaultExecutionOrder(1098)]
    public sealed class OrbitAirlock : MonoBehaviour
    {
        Transform cabin, hinge, wheel, serviceCover;
        EVAAirlockSequence air;
        EVASuitController suit;
        readonly Image[] ink=new Image[3],caps=new Image[3];
        readonly TMP_Text[] titles=new TMP_Text[3];
        readonly Transform[] keys=new Transform[3];
        readonly float[] pressed={-4,-4,-4};
        float prior=-1;
        internal MeshRenderer Aperture {get;private set;}

        // One reference for the rendered sleeve, collision, XRI and both glove targets.
        public static Vector3 Rung(int fromTop,int hand=0)
            =>new Vector3(-hand*.201f,1.449f-.182f*fromTop,8.170f-.164f*fromTop);

        public void Install(Transform room)
        {
            cabin=room;
            air=FindObjectOfType<EVAAirlockSequence>();
            suit=FindObjectOfType<EVASuitController>();
            if(!air || !cabin) return;
            foreach(var r in cabin.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n=r.name;
                if(n.StartsWith("Airlock_AftAxial_") || n.StartsWith("Airlock_PortWentian_") ||
                   n.StartsWith("Airlock_StarboardMengtian_") || n.StartsWith("Airlock_ZenithEVA_") ||
                   n=="Node_EVALabel" || n=="Node_MengtianLabel" || n=="Node_WentianLabel" ||
                   n=="Node_AftHeader" || n=="BulkheadBack_Label") r.enabled=false;
            }
            Hatch(new Vector3(0,-.05f,10.198f),Vector3.back,Vector3.up,1.106f,false);
            Hatch(new Vector3(-1.517f,.02f,8.6f),Vector3.right,Vector3.up,.745f,false);
            Hatch(new Vector3(1.517f,.02f,8.6f),Vector3.left,Vector3.up,.745f,false);
            Hatch(new Vector3(0,1.54f,8.6f),Vector3.down,Vector3.back,.818f,true);
            var ladder=GameObject.Find("EVA_Airlock_Ladder");
            if(ladder)
            {
                if(ladder.TryGetComponent<Renderer>(out var r)) r.enabled=false;
                var seat=Group("Ladder",cabin,new Vector3(0,1.554f,7.701f),Quaternion.Euler(0,180,0));
                Part("ZenithLadder",seat,Vector3.zero,false);
                // Preserve the registered XRI collider. Align its long axes with the
                // displayed steps instead of using the bounding box of the old FBX.
                if(ladder.TryGetComponent<BoxCollider>(out var box))
                {
                    var t=ladder.transform;
                    t.SetPositionAndRotation((Rung(0)+Rung(3))*.5f,
                        Quaternion.LookRotation(Vector3.Cross(Vector3.right,Rung(0)-Rung(3)),Rung(0)-Rung(3)));
                    var scale=t.lossyScale;
                    box.center=Vector3.zero;
                    box.size=new Vector3(.91f/Mathf.Abs(scale.x),.846f/Mathf.Abs(scale.y),.102f/Mathf.Abs(scale.z));
                    box.isTrigger=true;
                    // Keep the original trigger for direct grips. PICO's normal
                    // XR rays ignore triggers, so register narrowly fitted solid
                    // targets on the four *visible* treads, not an invisible slab.
                    var inter=ladder.GetComponent<XRSimpleInteractable>();
                    if(inter)
                    {
                        inter.enabled=false;
                        for(int i=0;i<4;i++)
                        {
                            var rail=new GameObject("EVA_Airlock_Ladder_Rung"+(i+1),typeof(BoxCollider));
                            rail.transform.SetParent(t,false);
                            rail.transform.SetPositionAndRotation(Rung(i),t.rotation);
                            var s=rail.transform.lossyScale;
                            var hit=rail.GetComponent<BoxCollider>();
                            hit.size=new Vector3(.925f/Mathf.Abs(s.x),.104f/Mathf.Abs(s.y),.104f/Mathf.Abs(s.z));
                            inter.colliders.Add(hit);
                        }
                        inter.enabled=true;
                    }
                }
                var walls=GameObject.Find("Cabin_BoundaryColliders");
                if(walls)
                {
                    // The old XRI box is a trigger, not a wall. Build thin barriers on
                    // the actual four treads and side rails instead of sealing the hatch.
                    for(int i=0;i<4;i++)
                    {
                        var mid=Rung(i);
                        Barrier(walls.transform,"Rung "+i,mid,new Vector3(.893f,.069f,.069f),Quaternion.identity);
                    }
                    foreach(float x in new[]{-.421f,.421f})
                    {
                        Vector3 prev=seat.TransformPoint(x,0,-.53f);
                        foreach(Vector2 yz in new[]{new Vector2(-.175f,-.551f),new Vector2(-.354f,-.31f),new Vector2(-.684f,.042f)})
                        {
                            Vector3 tip=seat.TransformPoint(x,yz.x,yz.y);
                            Barrier(walls.transform,"Stile",(tip+prev)*.5f,new Vector3(.065f,.086f,Vector3.Distance(tip,prev)+.035f),
                                Quaternion.LookRotation(tip-prev,Vector3.up));
                            prev=tip;
                        }
                    }
                }
            }
            Vector3 loc=new Vector3(0,1.36f,8.98f);
            // The plaque is read from below; project world-up into its face
            // instead of rotating the label 180 degrees at the usual approach.
            air.PlaceExitCue(loc,Quaternion.LookRotation(loc-new Vector3(0,.05f,8.66f),Vector3.up));
            PressureKeys();
        }

        internal static void Barrier(Transform walls,string id,Vector3 center,Vector3 size,Quaternion angle)
        {
            var piece=new GameObject("Guard "+id,typeof(BoxCollider));
            piece.layer=2;
            piece.transform.SetParent(walls,false);
            piece.transform.SetPositionAndRotation(center,angle);
            piece.GetComponent<BoxCollider>().size=size;
        }

        static Transform FindChild(Transform tree,string id)
        {
            foreach(var t in tree.GetComponentsInChildren<Transform>(true)) if(t.name==id) return t;
            return null;
        }

        void Hatch(Vector3 pos,Vector3 outwards,Vector3 up,float size,bool operates)
        {
            var t=Group("PressureVessel",cabin,pos,Quaternion.LookRotation(outwards,up));
            t.localScale=Vector3.one*size;
            var rim=Part("HatchRim",t,Vector3.zero,false);
            if(operates) rim.localRotation=Quaternion.Euler(0,0,180);
            Transform pivot=new GameObject("Knuckle").transform;
            pivot.SetParent(t,false);
            pivot.localPosition=new Vector3(.548f,0,.089f);
            var leaf=Part("HatchLeaf",pivot,-pivot.localPosition,false);
            var w=Part("HatchWheel",leaf,new Vector3(0,-.144f,0),false);
            if(!operates) return;
            hinge=pivot;
            wheel=w;
            Part("ZenithWell",t,Vector3.zero,false);
            Aperture=Part("ZenithView",t,Vector3.zero,false).GetComponent<MeshRenderer>();
            Aperture.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var slide=new SpaceStationVR.Stage5.Stage5Mesh();
            for(int side=-1;side<=1;side+=2)
            {
                var pin=new Vector3(.548f,.31f*side,.089f);
                slide.Cylinder(pin,pin+Vector3.right*.238f,.022f,12);
                slide.Cylinder(pin+Vector3.right*.212f,pin+Vector3.right*.25f,.03f,12);
                slide.Cylinder(pin+Vector3.right*.23f,pin+Vector3.right*.23f-Vector3.forward*.10f,.022f,12);
            }
            slide.Build("HatchTracks",SpaceStationVR.Stage5.Stage5Surface.Brushed,t,false);
        }

        void PressureKeys()
        {
            var screen=GameObject.Find("EVA_ConsoleDisplay_Canvas");
            var host=GameObject.Find("EVA_AirlockConsole");
            if(!screen || !host) return;
            var t=screen.transform;
            var normal=-t.forward;
            if(host.TryGetComponent<MeshRenderer>(out var r)) r.enabled=false;
            var pedestal=Group("PressureRack",cabin,t.position-normal*.009f,Quaternion.LookRotation(normal));
            Part("LockConsole",pedestal,Vector3.zero,false);
            var button=FindChild(host.transform,"EVA_Btn_Repressurize");
            if(!button || !button.GetComponent<Renderer>()) return;
            var tilt=Quaternion.LookRotation((normal+Vector3.up*.87f).normalized);
            var seat=Group("Actuators",cabin,button.GetComponent<Renderer>().bounds.center-tilt*Vector3.forward*.034f,tilt);
            Part("LockKeyboard",seat,Vector3.zero,false);
            for(int i=0;i<3;i++) BuildSwitch(host.transform,seat,i);
        }

        static Vector3 KeyPosition(int i)=>new Vector3((i-1)*.16f,0,0);

        void BuildSwitch(Transform host,Transform seat,int i)
        {
            var target=FindChild(host,i==0?"EVA_Btn_Depressurize":i==1?"EVA_Btn_Repressurize":"EVA_Btn_QuickEVA");
            var caption=FindChild(air.transform,i==0?"EVA_Cue_Depress":i==1?"EVA_Cue_Repress":"EVA_Cue_Quick");
            if(!target || !caption) return;
            if(target.TryGetComponent<Renderer>(out var r)) r.enabled=false;
            var key=keys[i]=Part("LockKey",seat,KeyPosition(i),false);
            var canvas=(RectTransform)caption;
            canvas.SetParent(key,false);
            canvas.localPosition=Vector3.forward*.043f;
            canvas.localRotation=Quaternion.Euler(0,180,0);
            canvas.localScale=Vector3.one*.001f;
            canvas.sizeDelta=new Vector2(120,166);
            caps[i]=FlightPanel.Skin(canvas.Find("Mount").GetComponent<Image>(),FlightPanel.Key,1.89f);
            caps[i].rectTransform.sizeDelta=new Vector2(120,166);
            var txt=titles[i]=canvas.GetComponentInChildren<TMP_Text>(true);
            txt.rectTransform.anchoredPosition=new Vector2(0,-27);
            txt.rectTransform.sizeDelta=new Vector2(112,53);
            txt.fontSizeMax=30;
            txt.fontSize=30;
            ink[i]=FlightPanel.Icon(canvas,i==0?FlightPanel.Symbol.Vent:i==1?FlightPanel.Symbol.Fill:FlightPanel.Symbol.Orbit,0,28,50,Paper);
            // The illuminated cap is wider/taller and tilted relative to the
            // original cube collider. Keep its registered XRI button, but align
            // the actual hit volume behind the painted face, not the old mesh.
            if(target.TryGetComponent<BoxCollider>(out var box))
            {
                target.SetPositionAndRotation(canvas.position-key.forward*.023f,key.rotation);
                var scale=target.lossyScale;
                box.center=Vector3.zero;
                box.size=new Vector3(.120f/Mathf.Max(.001f,Mathf.Abs(scale.x)),
                    .166f/Mathf.Max(.001f,Mathf.Abs(scale.y)),.060f/Mathf.Max(.001f,Mathf.Abs(scale.z)));
            }
            FlightKey.Connect(target,canvas,109,158,.05f);
            if(target.TryGetComponent<XRSimpleInteractable>(out var click))
            {
                click.selectEntered.AddListener(_=>pressed[i]=Time.unscaledTime);
                click.activated.AddListener(_=>pressed[i]=Time.unscaledTime);
            }
            if(i!=2) return;
            // Staff key sits beneath a flush cover in student mode.
            var blank=Rect(key,"Service seal",0,0,120,161);
            serviceCover=blank;
            blank.gameObject.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            blank.localPosition=Vector3.forward*.0425f;
            blank.localRotation=Quaternion.Euler(0,180,0);
            blank.localScale=Vector3.one*.001f;
            FlightPanel.Panel(blank,"Cover",0,0,120,162,FlightPanel.Well,2.1f);
            FlightPanel.Icon(blank,FlightPanel.Symbol.Lock,0,0,36,Muted);
        }

        void LateUpdate()
        {
            if(!air || !hinge || !cabin.gameObject.activeInHierarchy) return;
            if(serviceCover && serviceCover.gameObject.activeSelf==air.StaffMode)
                serviceCover.gameObject.SetActive(!air.StaffMode);
            float progress=air.HatchTravel;
            if(prior!=progress)
            {
                wheel.localRotation=Quaternion.AngleAxis(118f*Mathf.Clamp01(progress*4),Vector3.forward);
                // Unlock, swing clear of the pressure lip, then slide the
                // hinge carriage outward on the two guides beside the rim.
                hinge.localRotation=Quaternion.Euler(0,174*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.17f,.92f,progress)),0);
                hinge.localPosition=new Vector3(.548f+.216f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.66f,1,progress)),0,.089f);
                prior=progress;
            }
            for(int i=0;i<keys.Length;i++)
            {
                if(!keys[i]) continue;
                bool active=i==0?air.CurrentState==EVAAirlockState.PressurizedIndoors && air.FormalGateReady &&
                    suit && suit.IsHelmetOn : i==1?air.CurrentState==EVAAirlockState.DepressurizedIndoors:true;
                int style=active?FlightPanel.Active:FlightPanel.Key;
                if(caps[i].sprite!=FlightPanel.Cell(style)) FlightPanel.Skin(caps[i],style,1.89f);
                var c=active?Ink:Sky;
                if(ink[i].color!=c) ink[i].color=c;
                if(titles[i].color!=c) titles[i].color=c;
                float time=Time.unscaledTime-pressed[i];
                keys[i].localPosition=KeyPosition(i)-Vector3.forward*(time>.24f?0:.009f*Mathf.Sin(time/.24f*Mathf.PI));
            }
        }
    }
}
