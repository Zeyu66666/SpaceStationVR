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
        RectTransform frame, plaque, bearing;
        readonly RectTransform[] corners=new RectTransform[4];
        readonly Image[] ticks=new Image[12];
        TMP_Text line, code;
        Image marker;
        GuidanceDirector guide;
        EVAStage4Controller stations;
        EVAWristAndHelmetHUD wrist;
        EVASafetyTether tether;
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
            xr=XRSettings.isDeviceActive;
            notes=new OrbitFieldNotes(eye,xr);
            var head=eye.transform;
            glass=DawnFonts.WorldCanvas(head,head.position,head.rotation,1600,1000);
            glass.name="Orbit_Visor";
            var t=glass.transform;
            float offset=xr?.94f:.415f;
            t.localPosition=Vector3.forward*offset;
            t.localRotation=Quaternion.identity;
            t.localScale=Vector3.one*(offset/920f);
            frame=Rect(t,"Frame",0,0,800,500);
            for(int i=0;i<4;i++)
            {
                int x=i%2==0?-1:1;
                int y=i<2?-1:1;
                var corner=corners[i]=Rect(frame,"Bracket",0,0,2,2);
                Box(corner,"Base",-x*16,-y*1,37,6,Hex(0x0A1D24,.55f));
                Box(corner,"Base",-x*1,-y*16,6,37,Hex(0x0A1D24,.55f));
                Box(corner,"Edge",-x*16,0,35,3,Paper);
                Box(corner,"Edge",0,-y*16,3,35,Paper);
            }
            marker=Box(frame,"Centre",0,0,6,6,Ice);
            var bar=Rect(frame,"Hold",0,-306,256,18);
            Box(bar,"Bed",0,0,260,19,Hex(0x06131D,.93f));
            for(int i=0;i<ticks.Length;i++)
                ticks[i]=Box(bar,"Tick",21*(i-5.5f),0,18,9,Muted);
            plaque=Rect(t,"Readout",0,-388,706,79);
            FlightPanel.Panel(plaque,"Nav",0,0,706,80,FlightPanel.Glass,2.2f);
            modeIcon=FlightPanel.Icon(plaque,FlightPanel.Symbol.Route,-310,0,38,Ice);
            code=Text(plaque,"Key","",-210,0,155,52,25,Ice,TextAlignmentOptions.Center);
            Box(plaque,"Divider",-128,0,2,38,Muted);
            line=Text(plaque,"Text","",100,0,439,60,28,Paper,TextAlignmentOptions.Center);
            bearing=Rect(t,"Bearing",0,0,66,46);
            for(int i=-1;i<=1;i+=2)
            {
                var seg=Box(bearing,"Chevron",i*8,0,6,24,Gold);
                seg.rectTransform.localRotation=Quaternion.Euler(0,0,i*45);
            }
            Clear();
        }

        public void Clear()
        {
            notes?.Hide();
            SuggestedRail=destination=0;
            routeRefresh=0;
            pinned=hidden=offered=false;
            if(guide) guide.CuesEnabled=true;
            since=nextLabel=noticeEnd=0;
            lastNotice="";
            if(glass) glass.gameObject.SetActive(false);
        }

        public void HideForExposure() { if (glass) glass.gameObject.SetActive(false); }

        void OnDestroy() { notes?.Dispose(); if(glass) Destroy(glass.gameObject); }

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
                tour=FindObjectOfType<EVARoboticArmRide>();
                MapRails();
                bound=stations;
            }
            if(!stations || stations.ReturnPromptOpen || OrbitMenu.Blocked || hatch.ReturningToPort ||
                OrbitTraverse.HasControl || wrist && wrist.WristRaised ||
                tether && tether.IsReeling || tour && tour.IsRiding)
            {
                SuggestedRail=0;
                routeRefresh=0;
                notes.Hide();
                HideForExposure();
                return;
            }
            notes.Show(stations,mission.Shift);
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
            if(!xr && climb && climb.NearDockRail)
            {
                SuggestedRail=0;
                Point(stations.ArmDockControl.position,true,.82f);
                Announce("F","从 08 号杆借力，靠近机械臂面板",Gold,FlightPanel.Symbol.Joint);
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

        void LateUpdate()
        {
            if(!recorder || !glass || !mission || !eye || !hatch) return;
            if(hatch.IsOutside && mission.Shift.Running && !mission.IsMissionComplete)
            {
                Spacewalk();
                return;
            }
            notes.Hide();
            if(!mission.Shift.Running || mission.IsMissionComplete || hatch.CurrentState!=EVAAirlockState.PressurizedIndoors)
            {
                HideForExposure();
                return;
            }
            if(!plaque.gameObject.activeSelf) plaque.gameObject.SetActive(true);
            if(!recorder.Aiming && OrbitInertia.InView) { HideForExposure(); return; }
            if(!guide) guide=GetComponent<GuidanceDirector>();
            if(since<=0) since=Time.unscaledTime;
            bool frameOn=recorder.Aiming;
            if(frame.gameObject.activeSelf!=frameOn) frame.gameObject.SetActive(frameOn);
            if(frameOn)
            {
                float h=920*Mathf.Tan(recorder.PhotoFov*Mathf.Deg2Rad*.5f);
                for(int i=0;i<4;i++)
                    corners[i].anchoredPosition=new Vector2((i%2==0?-1:1)*1.6f*h,(i<2?-1:1)*h);
                for(int i=0;i<ticks.Length;i++)
                {
                    var c=recorder.Exposure*ticks.Length>i?Mint:Muted;
                    if(ticks[i].color!=c) ticks[i].color=c;
                }
                marker.color=recorder.Exposure>0?Mint:Paper;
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
                    case "fetch": task="取件或用中键召回";break;
                    case "insert": task="对准槽口装入";break;
                    case "tune": task="用三键调校设备"; break;
                    default: task="按下红钮";break;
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
