using SpaceStationVR.EVA;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // Optional helmet cue. The frame is sized from the still camera's actual vertical field of view.
    [DefaultExecutionOrder(1120)]
    public sealed class OrbitFinder : MonoBehaviour
    {
        OrbitRecorder recorder;
        StationMissionManager mission;
        EVAAirlockSequence hatch;
        Camera eye;
        Canvas glass;
        OrbitFieldNotes notes;
        public int LessonDevice => notes?.Device ?? 0;
        RectTransform frame, plaque, bearing, lunar;
        RawImage lunarImage;
        OrbitSky sky;
        float lunarDwell;
        public bool ScopeOpen => lunar && lunar.gameObject.activeInHierarchy;
        readonly RectTransform[] corners=new RectTransform[4];
        readonly Image[] ticks=new Image[12];
        readonly System.Collections.Generic.List<Renderer> photoHiddenRenderers=new System.Collections.Generic.List<Renderer>();
        bool handsHiddenForPhoto;
        TMP_Text line, code, camTagL, camTagR;
        Image marker;
        GuidanceDirector guide;
        EVAStage4Controller stations;
        EVAWristAndHelmetHUD wrist;
        EVASafetyTether tether;
        EVASpaceLocomotion motor;
        public void ExplainPush()=>notes?.Push();
        EVARoboticArmRide tour;
        Image modeIcon;
        bool bound;
        readonly EVAHandrail[] rails=new EVAHandrail[13];
        readonly Vector3[] grips=new Vector3[13];
        public int SuggestedRail {get;private set;}
        float routeRefresh;
        int destination;
        public bool CueVisible => glass && glass.isActiveAndEnabled;
        bool xr, pinned, hidden, offered;
        float since, noticeEnd, nextLabel;
        string lastNotice;
        public bool ShowingFrame => frame && frame.gameObject.activeInHierarchy;
        public bool Navigating => pinned && !hidden;
        public bool Hidden => hidden;

        public void Install(OrbitRecorder camera, StationMissionManager owner, EVAAirlockSequence airlock, Camera view)
        {
            recorder=camera;
            mission=owner;
            hatch=airlock;
            eye=view;
            xr=Application.platform==RuntimePlatform.Android || XRSettings.isDeviceActive;
            notes=new OrbitFieldNotes(eye,xr);
            var head=eye.transform;
            glass=DawnFonts.WorldCanvas(head,head.position,head.rotation,1600,1000);
            glass.name="Orbit_Visor";
            var t=glass.transform;
            float offset=xr?1.22f:.415f;
            t.localPosition=Vector3.forward*offset;
            t.localRotation=Quaternion.identity;
            t.localScale=Vector3.one*(offset/920f);
            frame=Rect(t,"Frame",0,0,800,500);
            for(int i=0;i<4;i++)
            {
                int x=i%2==0?-1:1;
                int y=i<2?-1:1;
                var corner=corners[i]=Rect(frame,"Bracket",0,0,2,2);
                Box(corner,"Base",-x*22,-y*1,48,6,Hex(0x050C14,.82f));
                Box(corner,"Base",-x*1,-y*22,6,48,Hex(0x050C14,.82f));
                Box(corner,"Edge",-x*22,0,44,2.6f,Ice);
                Box(corner,"Edge",0,-y*22,2.6f,44,Ice);
            }
            // Aerospace optical precision crosshair with crisp dark shadow backing so it reads over white clouds
            var cross=Rect(frame,"Crosshair",0,0,44,44);
            Color crossShadow=Hex(0x050C14,.82f);
            Box(cross,"ShL",-14,0,15,4.2f,crossShadow);
            Box(cross,"ShR",14,0,15,4.2f,crossShadow);
            Box(cross,"ShT",0,14,4.2f,15,crossShadow);
            Box(cross,"ShB",0,-14,4.2f,15,crossShadow);
            Box(cross,"TickL",-14,0,12,2.0f,Paper);
            Box(cross,"TickR",14,0,12,2.0f,Paper);
            Box(cross,"TickT",0,14,2.0f,12,Paper);
            Box(cross,"TickB",0,-14,2.0f,12,Paper);
            marker=Box(frame,"Centre",0,0,4.5f,4.5f,Ice);
            var tagBackL=Box(frame,"CamMetaLBg",-235,248,256,28,Hex(0x050C14,.74f));
            camTagL=Text(tagBackL.transform,"CamMetaL","ORB-CAM  //  50MM  F/2.8",0,0,244,24,15,Ice,TextAlignmentOptions.Center);
            camTagL.characterSpacing=3;
            var tagBackR=Box(frame,"CamMetaRBg",235,248,224,28,Hex(0x050C14,.74f));
            camTagR=Text(tagBackR.transform,"CamMetaR","ALT  400 KM  ·  LEO",0,0,212,24,15,Paper,TextAlignmentOptions.Center);
            camTagR.characterSpacing=3;
            var bar=Rect(frame,"Hold",0,-304,268,16);
            Box(bar,"Bed",0,0,272,16,Hex(0x050C14,.88f));
            Box(bar,"BedLineT",0,8,272,1.2f,new Color(Ice.r,Ice.g,Ice.b,.42f));
            for(int i=0;i<ticks.Length;i++)
                ticks[i]=Box(bar,"Tick",21.5f*(i-5.5f),0,17,7.0f,new Color(Sky.r,Sky.g,Sky.b,.28f));
            plaque=Rect(t,"Readout",0,-394,560,56);
            FlightPanel.OpticalFrame(plaque,"Nav",0,0,560,56,Ice,0.88f,true,10f);
            modeIcon=FlightPanel.Icon(plaque,FlightPanel.Symbol.Route,-246,0,25,Ice);
            code=Text(plaque,"Key","",-168,0,126,40,20,Ice,TextAlignmentOptions.Center);
            code.fontStyle=FontStyles.Bold;
            Box(plaque,"Divider",-98,0,1.4f,28,new Color(Ice.r,Ice.g,Ice.b,.38f));
            line=Text(plaque,"Text","",84,0,340,44,22,Paper,TextAlignmentOptions.Center);
            bearing=Rect(t,"Bearing",0,0,58,40);
            for(int i=-1;i<=1;i+=2)
            {
                var seg=Box(bearing,"Chevron",i*7,0,4.5f,20,Gold);
                seg.rectTransform.localRotation=Quaternion.Euler(0,0,i*45);
            }
            sky=GetComponent<OrbitSky>();
            lunar=Rect(t,"LRO",257,58,214,244);
            FlightPanel.OpticalFrame(lunar,"Sight",0,0,214,244,Ice,.93f,true,9f);
            lunarImage=Rect(lunar,"Lunar disc",0,15,192,192).gameObject.AddComponent<RawImage>();
            lunarImage.raycastTarget=false;
            Text(lunar,"Optics","月面   /   LRO  20×",0,-98,198,33,19,Paper,TextAlignmentOptions.Center);
            lunar.gameObject.SetActive(false);
            FlightPanel.MakeVisorOverlay(t, 42, true);
            Clear();
        }

        public void Clear()
        {
            SetPhotoHandsHidden(false);
            lunarDwell=0;
            if(lunar) lunar.gameObject.SetActive(false);
            notes?.Reset();
            SuggestedRail=destination=0;
            routeRefresh=0;
            pinned=hidden=offered=false;
            if(guide) guide.CuesEnabled=true;
            since=nextLabel=noticeEnd=0;
            lastNotice="";
            if(glass) glass.gameObject.SetActive(false);
        }

        public void HideForExposure() { if (glass) glass.gameObject.SetActive(false); }

        void SetPhotoHandsHidden(bool hide)
        {
            if (handsHiddenForPhoto == hide) return;
            handsHiddenForPhoto = hide;
            if (hide)
            {
                photoHiddenRenderers.Clear();
                var crew = FindObjectOfType<OrbitCrew>();
                if (crew)
                {
                    foreach (var r in crew.GetComponentsInChildren<Renderer>(true))
                        if (r && r.enabled) { r.enabled = false; photoHiddenRenderers.Add(r); }
                    for (int s = 0; s < 2; s++)
                    {
                        var w = crew.Wrist(s);
                        if (!w) continue;
                        foreach (var r in w.GetComponentsInChildren<Renderer>(true))
                            if (r && r.enabled) { r.enabled = false; photoHiddenRenderers.Add(r); }
                    }
                }
            }
            else
            {
                for (int i = 0; i < photoHiddenRenderers.Count; i++)
                    if (photoHiddenRenderers[i]) photoHiddenRenderers[i].enabled = true;
                photoHiddenRenderers.Clear();
            }
        }

        void OnDestroy() { SetPhotoHandsHidden(false); notes?.Dispose(); if(glass) Destroy(glass.gameObject); }

        public void Toggle()
        {
            if(!guide) guide=GetComponent<GuidanceDirector>();
            SuggestedRail=0;
            routeRefresh=0;
            if(pinned || (!hidden && guide && guide.SuggestCourse && (!hatch || !hatch.IsOutside)))
            {
                hidden=true;
                pinned=false;
                Message("已关闭导航",1.2f);
            }
            else
            {
                pinned=true;
                hidden=false;
                noticeEnd=0;
            }
            if(guide) guide.CuesEnabled=!hidden;
            nextLabel=0;
        }

        void Message(string message,float duration)
        {
            lastNotice=message;
            noticeEnd=Time.unscaledTime+duration;
        }

        string GuideKey => xr?"右手 A":"N  导航";
        string PhotoKey => xr?"右手 B":"P  拍摄";

        void Announce(string left, string title,Color accent,FlightPanel.Symbol icon=FlightPanel.Symbol.Route)
        {
            modeIcon.sprite=FlightPanel.Cell(32+(int)icon);
            modeIcon.color=accent;
            if(!glass.gameObject.activeSelf) glass.gameObject.SetActive(true);
            if(line.text!=title) line.text=title;
            if(code.text!=left) code.text=left;
            if(code.color!=accent) code.color=accent;
        }

        void Point(Vector3 goal, bool show, float radius=1)
        {
            var rel=eye.transform.InverseTransformPoint(goal);
            Vector2 d=new Vector2(rel.x,rel.y);
            if(rel.z<0 && d.sqrMagnitude<.001f) d=Vector2.right;
            show &= d.sqrMagnitude>.0001f && (rel.z<=0 || d.magnitude>rel.z*.054f);
            if(bearing.gameObject.activeSelf!=show) bearing.gameObject.SetActive(show);
            if(!show) return;
            var direction=d.normalized;
            float dist=rel.z<=0?1:Mathf.Clamp01(d.magnitude*2.25f/rel.z);
            float r=Mathf.Lerp(96,310,dist)*radius;
            bearing.anchoredPosition=direction*r;
            bearing.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg);
        }

        void MapRails()
        {
            foreach(var rail in FindObjectsOfType<EVAHandrail>())
            {
                const string prefix="EVA_Handrail_";
                if(!rail.name.StartsWith(prefix,System.StringComparison.Ordinal) ||
                   !int.TryParse(rail.name.Substring(prefix.Length),out var i) || i<1 || i>12) continue;
                rails[i]=rail;
                OrbitTraverse.Contact(rail,out grips[i],out _,out _);
            }
        }

        // The axial run meets both curved runs at 04. The route has no
        // stored progress, so free flight or a detour cannot strand the cue.
        int NextRail(OrbitTraverse climb,int goal)
        {
            Vector3 here=eye.transform.position;
            int near=0;
            float best=float.MaxValue;
            for(int i=1;i<=12;i++)
            {
                if(!rails[i] || !rails[i].isActiveAndEnabled) continue;
                float d=(here-grips[i]).sqrMagnitude;
                if(d<best){best=d;near=i;}
            }
            if(near==0) return 0;
            int next=near;
            if(best<.73f*.73f)
            {
                if(near==goal) return 0;
                if(near>=11) next=near==12?11:4;
                else if(near>=9) next=near==10?9:goal==10?10:4;
                else if(near==4 && goal==10) next=9;
                else next=near+((goal==10?4:goal)>near?1:-1);
            }
            // In free flight avoid directing the astronaut back to a rail
            // they have already passed, especially above a change in diameter.
            else if(near<9 && near!=goal)
            {
                int onward=near+((goal==10?4:goal)>near?1:-1);
                if(near==4 && goal==10) onward=9;
                if(onward>0 && rails[onward] &&
                    Vector3.Dot(here-grips[near],(grips[onward]-grips[near]).normalized)>.23f &&
                    climb.ReachIssue(grips[onward])==null) next=onward;
            }
            if(!rails[next] || !rails[next].isActiveAndEnabled || climb.ReachIssue(grips[next])!=null) return 0;
            return next;
        }

        void Spacewalk()
        {
            if(!bound)
            {
                stations=FindObjectOfType<EVAStage4Controller>();
                wrist=FindObjectOfType<EVAWristAndHelmetHUD>();
                tether=FindObjectOfType<EVASafetyTether>();
                motor=FindObjectOfType<EVASpaceLocomotion>();
                tour=FindObjectOfType<EVARoboticArmRide>();
                MapRails();
                bound=stations;
            }
            if(!stations || stations.ReturnPromptOpen || OrbitMenu.Blocked || hatch.ReturningToPort ||
                OrbitTraverse.HasControl ||
                tether && tether.IsReeling || tour && tour.IsRiding)
            {
                SuggestedRail=0;
                routeRefresh=0;
                notes.Hide();
                HideForExposure();
                return;
            }
            bool raised=wrist && wrist.WristRaised;
            notes.Show(stations,mission.Shift,raised,tether,motor);
            // Enforce strict single bottom dock: yield navigation plaque whenever field notes or wrist are active
            if(raised || notes.Device!=0){HideForExposure();return;}
            if(frame.gameObject.activeSelf) frame.gameObject.SetActive(false);
            // Amber remaining length lives in the right visor meter. Keep the
            // navigation bearing. Yield the caption slot only for a critical line.
            bool critical=tether && tether.IsWarning && (xr || tether.MaxTetherLength-tether.CurrentDistance<=.9f);
            if(plaque.gameObject.activeSelf==critical) plaque.gameObject.SetActive(!critical);
            var climb=OrbitTraverse.Current;
            if(climb && !string.IsNullOrEmpty(climb.Advice))
            {
                Point(Vector3.zero,false);
                Announce(hatch && hatch.IsOutside?"舱外":xr?"移动":"WASD",climb.Advice,Gold);
                return;
            }
            if(climb && climb.NearDockRail)
            {
                SuggestedRail=0;
                Point(stations.ArmDockControl.position,true,.82f);
                Announce(xr?"扳机停靠":"左键停靠",xr?"对准机械臂面板扣扳机停靠":"对准机械臂面板点击停靠（兼容 F）",Gold,FlightPanel.Symbol.Joint);
                return;
            }
            if(!Navigating)
            {
                SuggestedRail=0;
                if(hidden && Time.unscaledTime<noticeEnd)
                {
                    Point(Vector3.zero,false);
                    Announce(GuideKey,lastNotice,Sky);
                }
                else HideForExposure();
                return;
            }
            Transform target;
            FlightPanel.Symbol symbol;
            string name;
            if(!stations.ArmLocked)
            {
                target=stations.ArmDockControl;
                name="01   机械臂停靠";
                symbol=FlightPanel.Symbol.Joint;
            }
            else if(!stations.SolarStable)
            {
                target=stations.SolarGroupTransform;
                name="02   太阳翼追光";
                symbol=FlightPanel.Symbol.Sun;
            }
            else if(!stations.ThermalDone)
            {
                target=stations.ThermalControl;
                name="03   穹顶热控";
                symbol=FlightPanel.Symbol.Heat;
            }
            else
            {
                target=stations.ReturnTarget;
                name=xr?"腕表收绳返航":"B  收绳返航";
                symbol=FlightPanel.Symbol.Home;
            }
            if(!target) { HideForExposure(); return; }
            Vector3 delta=target.position-eye.transform.position;
            float distance=delta.magnitude;
            int goal=!stations.ArmLocked?8:!stations.SolarStable?10:!stations.ThermalDone?6:0;
            if(goal==0 || distance<1.20f || !climb) SuggestedRail=0;
            else if(Time.unscaledTime>=routeRefresh || goal!=destination)
            {
                destination=goal;
                routeRefresh=Time.unscaledTime+.10f;
                int next=NextRail(climb,goal);
                if(next!=SuggestedRail) nextLabel=0;
                SuggestedRail=next;
            }
            if(SuggestedRail>0)
            {
                Vector3 grip=grips[SuggestedRail];
                Point(grip,true,.82f);
                if(!glass.gameObject.activeSelf || Time.unscaledTime>=nextLabel)
                {
                    float gap=Vector3.Distance(grip,eye.transform.position);
                    Announce(xr?"A  关闭":"N  关闭",$"抓握   {SuggestedRail:00}  号扶手     {gap:F1} m",Gold,FlightPanel.Symbol.Route);
                    nextLabel=Time.unscaledTime+.1f;
                }
                return;
            }
            // Give the board the entire view when the player is using an instrument.
            if(distance<1.72f && Vector3.Dot(delta.normalized,eye.transform.forward)>.68f)
            {
                HideForExposure();
                return;
            }
            Point(target.position,true,.82f);
            if(!glass.gameObject.activeSelf || Time.unscaledTime>=nextLabel)
            {
                Announce(xr?"A  关闭":"N  关闭",name+$"    {distance:F1} m",Ice,symbol);
                nextLabel=Time.unscaledTime+.1f;
            }
        }

        static bool ThroughPort(Vector3 eyePosition)
        {
            var offset=eyePosition-new Vector3(0,.25f,-8.02f);
            if(offset.z<=0 || offset.z>2.35f) return false;
            var near=offset-OrbitSky.Moon*(offset.z/OrbitSky.Moon.z);
            return near.sqrMagnitude<1.04f;
        }

        void LateUpdate()
        {
            if(!recorder || !glass || !mission || !eye || !hatch) return;
            // A short deliberate look at the physical Moon opens a magnified instrument,
            // without changing either eye projection. The plate never enters the saved exposure.
            // The route switch only hides navigation. Sight through the actual clear aperture,
            // independently of whether this shift photographs the seedlings or the Earth.
            bool observe=sky && sky.Ready && !OrbitMenu.Blocked && !recorder.Aiming &&
                mission.Shift.Running && mission.WindowFullyOpen && !mission.IsMissionComplete &&
                hatch.CurrentState==EVAAirlockState.PressurizedIndoors &&
                ThroughPort(eye.transform.position) &&
                Vector3.Dot(eye.transform.forward,OrbitSky.Moon)>(ScopeOpen?.9914f:.9981f);
            lunarDwell=observe?lunarDwell+Time.deltaTime:0;
            bool showLunar=lunarDwell>.34f;
            if(lunar.gameObject.activeSelf!=showLunar)
            {
                if(showLunar) lunarImage.texture=sky.LunarPlate();
                lunar.gameObject.SetActive(showLunar);
            }
            if(showLunar)
            {
                SetPhotoHandsHidden(false);
                notes.Hide();
                glass.gameObject.SetActive(true);
                plaque.gameObject.SetActive(false);
                frame.gameObject.SetActive(false);
                bearing.gameObject.SetActive(false);
                return;
            }
            if(hatch.IsOutside && mission.Shift.Running && !mission.IsMissionComplete)
            {
                SetPhotoHandsHidden(false);
                Spacewalk();
                return;
            }
            notes.Hide();
            if(!mission.Shift.Running || mission.IsMissionComplete || hatch.CurrentState!=EVAAirlockState.PressurizedIndoors)
            {
                SetPhotoHandsHidden(false);
                HideForExposure();
                return;
            }
            if(!plaque.gameObject.activeSelf) plaque.gameObject.SetActive(true);
            if(!recorder.Aiming && OrbitInertia.InView) { SetPhotoHandsHidden(false); HideForExposure(); return; }
            if(!guide) guide=GetComponent<GuidanceDirector>();
            if(since<=0) since=Time.unscaledTime;
            bool frameOn=recorder.Aiming;
            SetPhotoHandsHidden(frameOn);
            if(frame.gameObject.activeSelf!=frameOn) frame.gameObject.SetActive(frameOn);
            if(frameOn)
            {
                float h=920*Mathf.Tan(recorder.PhotoFov*Mathf.Deg2Rad*.5f);
                for(int i=0;i<4;i++)
                    corners[i].anchoredPosition=new Vector2((i%2==0?-1:1)*1.6f*h,(i<2?-1:1)*h);
                if(camTagL && camTagL.transform.parent is RectTransform bgL) bgL.anchoredPosition=new Vector2(-1.6f*h+130,h+24);
                if(camTagR && camTagR.transform.parent is RectTransform bgR) bgR.anchoredPosition=new Vector2(1.6f*h-114,h+24);
                for(int i=0;i<ticks.Length;i++)
                {
                    var c=recorder.Exposure*ticks.Length>i?Mint:new Color(Sky.r,Sky.g,Sky.b,.24f);
                    if(ticks[i].color!=c) ticks[i].color=c;
                }
                marker.color=recorder.Exposure>0?Mint:Ice;
                bool framed=recorder.InPosition;
                var target=framed?recorder.Target:recorder.PhotoSpot;
                Point(target,recorder.Exposure<=0,.84f);
                if(Time.unscaledTime>=nextLabel || !glass.gameObject.activeSelf)
                {
                    nextLabel=Time.unscaledTime+.08f;
                    string info=recorder.Exposure>0?$"曝光 {recorder.Exposure:P0}":$"{Vector3.Distance(eye.transform.position,target):F1} m";
                    Announce(xr?"B  取消":"P  取消",recorder.Advice+"    "+info,marker.color,FlightPanel.Symbol.Camera);
                }
                return;
            }
            string prompt=recorder.Prompt;
            if(!string.IsNullOrEmpty(prompt))
            {
                Point(Vector3.zero,false);
                Announce(PhotoKey,prompt,Mint,FlightPanel.Symbol.Camera);
                return;
            }
            if(!hidden && !offered && recorder.Available)
            {
                offered=true;
                Message("选做   取景记录"+(mission.Shift.EarthMission?"地球晨光":"培养舱幼苗"),5f);
            }
            if(Time.unscaledTime<noticeEnd)
            {
                Point(Vector3.zero,false);
                Announce(hidden?GuideKey:PhotoKey,lastNotice,hidden?Sky:Gold,hidden?FlightPanel.Symbol.Route:FlightPanel.Symbol.Camera);
                return;
            }
            if(hidden)
            {
                HideForExposure();
                return;
            }
            float age=Time.unscaledTime-since;
            if(!pinned && age<6f && mission.FixedCount==0)
            {
                Point(Vector3.zero,false);
                Announce(GuideKey,xr?"抓住蓝色扶手移动，松手滑行":"WASD 移动    右键环视    左键操作",Sky);
                return;
            }
            if(!pinned && (!guide || !guide.SuggestCourse))
            {
                HideForExposure();
                return;
            }
            if(Time.unscaledTime<nextLabel) return;
            nextLabel=Time.unscaledTime+.085f;
            string task;
            Vector3 point;
            if(mission.IsAllFixed)
            {
                if(!mission.WindowOpenedThisRun)
                {
                    task="靠近穹顶开窗";
                    point=new Vector3(0,.52f,-7.18f);
                }
                else if(recorder.Available)
                {
                    task=(xr?"右手 B":"按 P")+" 拍摄 · "+mission.Shift.Subject;
                    point=recorder.PhotoSpot;
                }
                else
                {
                    task="返回气闸整备";
                    point=new Vector3(0,.1f,8.6f);
                }
            }
            else if(guide && !string.IsNullOrEmpty(guide.TargetId))
            {
                string id=guide.TargetId=="Power"?"P-01":guide.TargetId=="LifeSupport"?"L-02":"B-03";
                point=guide.TargetPoint;
                switch(guide.TargetStep)
                {
                    case "observe": task="读取故障表"; break;
                    case "fetch": task=xr?"取件或点中间键召回":"取件或用中键召回";break;
                    case "insert": task="对准槽口装入";break;
                    case "tune": task="用三键调校设备"; break;
                    default: task=id=="P-01"?"推柄合闸 · 红钮辅助":"按下红钮";break;
                }
                task=id+"  "+task;
            }
            else
            {
                HideForExposure();
                return;
            }
            Vector3 to=point-eye.transform.position;
            if(to.sqrMagnitude<2.56f && Vector3.Dot(to.normalized,eye.transform.forward)>.75f)
            {
                HideForExposure();
                return;
            }
            Point(point,true);
            Announce(xr?"A  关闭":"N  关闭",task+$"    {to.magnitude:F1} m",Ice);
        }
    }
}
