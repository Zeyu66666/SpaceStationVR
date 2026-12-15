using System.Collections.Generic;
using SpaceStationVR.EVA;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;
using Symbol=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    // The in-flight log, release briefing, and signed handover share one physical console.
    [DefaultExecutionOrder(1030)]
    public sealed class OrbitTerminal : MonoBehaviour
    {
        const TextAlignmentOptions C=TextAlignmentOptions.Center, R=TextAlignmentOptions.Right;
        HoloUIManager ui;
        StationMissionManager mission;
        OrbitRecorder recorder;
        TMP_Text route, score, photoTitle;
        RawImage photo;
        RectTransform seal;
        Button learn;
        OrbitInertia trainer;
        OrbitReview deskStudy, logStudy;
        int revision=-1, lastCount=-1;
        bool signed;
        public bool Signed => signed;
        public bool DisplaysPhoto => photo && photo.gameObject.activeInHierarchy && photo.texture;

        public void Install(HoloUIManager holo)
        {
            ui=holo;
            ui.orbitDisplay=true;
            mission=ui.mission;
            recorder=FindObjectOfType<OrbitRecorder>();
            var footer=transform.Find("Text_Footer");
            if(footer) footer.gameObject.SetActive(false);
            Desk();
            Result();
            mission.OnMissionResetEvent.AddListener(Clear);
            Clear();
        }

        void OnDestroy()
        {
            if(mission) mission.OnMissionResetEvent.RemoveListener(Clear);
            if(ui) ui.orbitDisplay=false;
        }

        void Clear()
        {
            signed=false;
            if(trainer) trainer.gameObject.SetActive(false);
            revision=lastCount=-1;
            if(confirm) confirm.gameObject.SetActive(false);
            if(photo) photo.texture=null;
            if(deskStudy) deskStudy.Close();
            if(logStudy) logStudy.Close();
        }

        static void Fit(RectTransform r,float x,float y,float w,float h)
        {
            r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;
            r.anchoredPosition3D=new Vector3(x,y,0);
            r.sizeDelta=new Vector2(w,h);
            r.localRotation=Quaternion.identity;
            r.localScale=Vector3.one;
        }

        static void Label(TMP_Text t,float x,float y,float w,float h,float size,Color color,TextAlignmentOptions alignment)
        {
            if(!t) return;
            t.gameObject.SetActive(true);
            t.transform.SetAsLastSibling();
            t.raycastTarget=false;
            Fit(t.rectTransform,x,y,w,h);
            t.font=DawnFonts.Get();
            t.color=color;
            t.fontStyle=FontStyles.Normal;
            t.margin=Vector4.zero;
            t.enableWordWrapping=false;
            t.enableAutoSizing=true;
            t.fontSizeMax=size;
            t.fontSizeMin=size*.68f;
            t.fontSize=size;
            t.alignment=alignment;
            t.characterSpacing=0;
            t.lineSpacing=4;
        }

        static Transform Surface(GameObject panel,float w,float h,bool inset=false)
        {
            var p=(RectTransform)panel.transform;
            Fit(p,0,0,w,h);
            foreach(Transform legacy in p) legacy.gameObject.SetActive(false);
            if(p.TryGetComponent<Image>(out var img))
            {
                img.sprite=null;
                img.color=Color.clear;
                img.raycastTarget=true;
            }
            FlightPanel.Panel(p,"Housing",0,0,w+(inset?4:52),h+(inset?4:52),
                inset?FlightPanel.Face:FlightPanel.LargeCase,inset?2.6f:1.16f);
            return p;
        }

        internal static Button ButtonAt(Transform p,string id,float x,float y,float w,float h,string caption,bool primary,
            UnityEngine.Events.UnityAction action=null, float font=29)
        {
            var existing=p.Find(id);
            var t=existing?(RectTransform)existing:Rect(p,id,x,y,w,h);
            t.gameObject.SetActive(true);
            t.SetAsLastSibling();
            Fit(t,x,y,w,h);
            foreach(Transform child in t) child.gameObject.SetActive(false);
            var bg=t.GetComponent<Image>();
            if(!bg) bg=t.gameObject.AddComponent<Image>();
            var b=t.GetComponent<Button>();
            if(!b) b=t.gameObject.AddComponent<Button>();
            FlightPanel.Button(b,primary);
            Color ink=primary?Ink:Paper;
            bool wide=w>210;
            bool mode=id=="Btn_Start" || id=="Btn_ShortPatrol";
            bool answer=id.StartsWith("Answer");
            var symbol=id=="Btn_ReportStudy"||id=="Btn_Study"?Symbol.Test:id=="Btn_Bearing"?Symbol.Aim:
                id=="Btn_Start"?Symbol.Orbit:id=="Btn_ShortPatrol"?Symbol.Manual:id=="Btn_Assay"?Symbol.Again:
                id=="Btn_Resume"?Symbol.Route:Symbol.Menu;
            if(mode)
            {
                FlightPanel.Icon(t,symbol,48-w*.5f,0,57,primary?Ink:Ice);
                FlightPanel.Icon(t,Symbol.Next,w*.5f-37,0,28,primary?Ink:Sky);
                var label=Text(t,"Orbit_Caption",caption,23,21,w-128,52,font,ink);
                label.fontStyle=FontStyles.Bold;
                Text(t,"Manifest",primary?"调校 · 摄影 · 出舱":"自动调校 · 练习装配",23,-24,w-128,43,24,primary?Hex(0x4F351D):Sky);
            }
            else
            {
                float offset=wide?h*.24f:0;
                if(wide && !answer) FlightPanel.Icon(t,symbol,-w*.5f+h*.58f,0,h*.45f,primary?Ink:Ice);
                if(answer) Text(t,"Index",id=="Answer0"?"A":"B",-w*.5f+30,0,36,40,22,Ice,C);
                Text(t,"Orbit_Caption",caption,offset,0,w-20-offset*3.4f,h-7,font,ink,C);
            }
            if(action!=null)
            {
                b.onClick=new Button.ButtonClickedEvent();
                b.onClick.AddListener(action);
            }
            b.onClick.AddListener(()=>DawnAudio.PlayAt("beep",b.transform.position,.26f,1.08f));
            return b;
        }

        static RectTransform Patch(Transform p,float x,float y,float size)
        {
            var r=Rect(p,"Expedition",x,y,size,size);
            r.gameObject.AddComponent<OrbitPatch>().raycastTarget=false;
            return r;
        }

        void Desk()
        {
            var p=Surface(ui.hudPanel,720,360,true);
            var title=p.Find("Text_HUDTitle").GetComponent<TMP_Text>();
            title.text="飞控日志";
            Label(title,-141,137,379,52,31,Paper,TextAlignmentOptions.Left);
            Label(ui.timerText,212,137,235,43,25,Sky,R);
            Box(p,"Rule",0,103,666,2,Tile);
            var statuses=new[]{ui.powerStateText,ui.lifeStateText,ui.bioStateText};
            for(int i=0;i<3;i++)
            {
                float x=226*(i-1);
                FlightPanel.Panel(p,"Device",x,39,217,104,FlightPanel.Well,1.85f);
                Label(statuses[i],x,39,205,90,26,Paper,C);
            }
            Label(ui.progressText,0,-40,666,42,23,Sky,C);
            learn=ButtonAt(p,"Btn_Study",-251,-115,161,65,"值班实验",true,()=>deskStudy.Open(),24);
            ButtonAt(p,"Btn_Drift",-83,-115,161,65,"惯性训练",false,()=>trainer.Open(),24);
            ButtonAt(p,"Btn_Bearing",85,-115,161,65,"导航开关",false,()=>FindObjectOfType<OrbitFinder>()?.Toggle(),24);
            ButtonAt(p,"Btn_Assay",253,-115,157,65,"换班",false,ConfirmMenu,25);
            trainer=OrbitInertia.Attach(p,mission,false);
            deskStudy=OrbitReview.Make(p,mission,1f);
            BuildConfirm(p);
        }

        RectTransform confirm;
        void BuildConfirm(Transform p)
        {
            confirm=Rect(p,"Confirm",0,0,720,360);
            FlightPanel.Panel(confirm,"Backdrop",0,0,730,371,FlightPanel.Glass).raycastTarget=true;
            Text(confirm,"Title","返回主界面？",0,86,630,64,38,Paper,C);
            Text(confirm,"Info","本班记录和照片将清空。",0,20,650,53,28,Gold,C);
            ButtonAt(confirm,"Btn_Resume",-151,-81,270,74,"继续巡检",true,()=>confirm.gameObject.SetActive(false));
            ButtonAt(confirm,"Btn_End",151,-81,270,74,"主界面",false,BackToMenu);
            confirm.gameObject.SetActive(false);
        }
        void ConfirmMenu() => confirm.gameObject.SetActive(true);
        public void BackToMenu()
        {
            confirm.gameObject.SetActive(false);
            mission.RestartMission();
            ui.hudPanel.SetActive(false);
            ui.resultPanel.SetActive(false);
            ui.welcomePanel.SetActive(true);
            ui.RefreshAll();
            OrbitMenu.Current?.ShowHome();
        }

        void Result()
        {
            var p=Surface(ui.resultPanel,1090,650);
            Label(ui.resultTitleText,-194,248,616,88,56,Paper,TextAlignmentOptions.Left);
            score=Text(p,"Score","",294,248,410,69,29,Gold,R);
            Box(p,"Rule",0,188,997,2,Tile);
            FlightPanel.Panel(p,"Optics",-311,40,396,255,FlightPanel.Well);
            photo=Rect(p,"ResearchImage",-311,40,376,235).gameObject.AddComponent<RawImage>();
            photo.raycastTarget=false;
            seal=Patch(p,-311,43,213);
            photoTitle=Text(p,"Caption","",-311,-109,399,50,26,Sky,C);
            Label(ui.resultDetailText,199,27,596,288,28,Paper,TextAlignmentOptions.Left);
            ui.resultDetailText.lineSpacing=13f;
            FlightPanel.Panel(p,"Readback",0,-167,1000,64,FlightPanel.Well,2.7f);
            route=Text(p,"MissionPlan","",0,-167,1000,58,27,Ice,C);
            ButtonAt(p,"Btn_ReportStudy",-342,-250,313,80,"值班实验",true,()=>logStudy.Open());
            ButtonAt(p,"Btn_Assay",0,-250,314,80,"再巡一班",false);
            ButtonAt(p,"Btn_Menu",342,-250,313,80,"主界面",false,BackToMenu);
            logStudy=OrbitReview.Make(p,mission,1.52f);
        }

        void LateUpdate()
        {
            if(!ui || !mission) return;
            if(ui.resultPanel.activeSelf && mission.IsMissionComplete)
            {
                if(!signed) Sign();
                if(lastCount!=mission.Shift.Mastered) UpdateScore();
                return;
            }
            if(!mission.IsMissionRunning || !ui.hudPanel.activeSelf) return;
            if(revision==mission.Shift.Revision && lastCount==mission.FixedCount) return;
            revision=mission.Shift.Revision;
            lastCount=mission.FixedCount;
            learn.interactable=lastCount!=0;
            var label=learn.transform.Find("Orbit_Caption").GetComponent<TMP_Text>();
            label.text=lastCount!=0?"值班实验":"修复后开放";
            label.color=Ink;
        }

        void UpdateScore()
        {
            var s=mission.Shift;
            lastCount=s.Mastered;
            int total=3+(s.SolarVerified?1:0)+(s.ThermalVerified?1:0);
            score.text=(!mission.FullPatrol?"装配演示":mission.CheckpointsCompleted==3?"全站恢复":"提前返舱")+"    实验 "+lastCount+" / "+total;
        }

        void Sign()
        {
            signed=true;
            var s=mission.Shift;
            bool full=mission.FullPatrol;
            var inspect=FindObjectOfType<EVAInspectController>();
            var missing=new List<string>();
            string[] names={"机械臂脚限位器","太阳翼 A 路","穹顶隔热盖板"};
            for(int i=0;i<3;i++)
                if(inspect?!inspect.IsCompleted(i):mission.CheckpointsCompleted<=i) missing.Add(names[i]);
            int done=mission.CheckpointsCompleted;
            int pending=Mathf.Clamp(3-done,0,3);
            ui.hudPanel.SetActive(false);
            ui.welcomePanel.SetActive(false);
            UpdateScore();
            ui.resultTitleText.text=full?pending==0?"晨班交接完成":"安全返舱 · 待交接":"舱内值守已交接";
            if(!recorder) recorder=FindObjectOfType<OrbitRecorder>();
            var shot=recorder?recorder.Photograph:null;
            photo.texture=shot;
            photo.gameObject.SetActive(shot);
            seal.gameObject.SetActive(!shot);
            photoTitle.text=full?s.Subject+(shot?"   /   观测已存档":"   /   本班未拍摄"):"舱内三站   /   装配演示";
            if(s.Training.Completed>0) photoTitle.text+=$"    惯性 {s.Training.Completed}/2";
            string air=$"换气  住舱 {s.AirLeft} 格  /  实验舱 {s.AirRight} 格";
            string water=$"根区含水率 {s.Water}%    目标 {s.Low}–{s.High}%";
            if(!full)
            {
                ui.resultDetailText.text="能源、生保、实验三站已恢复\n自动调校 · 仅记录装配\n"+air+"\n"+water+
                    $"\n总用时 {Time(mission.TotalTime)}";
                route.text="完整巡检中，你可以自行分配电力和风量，控制根区供水。";
                return;
            }
            float prep=Mathf.Max(0,mission.TotalTime-mission.EvaTime-mission.IndoorTime);
            string status=pending==0?"机械臂脚限位器、穹顶隔热盖板正常":"待交接 "+pending+" 项  "+string.Join("、",missing);
            string solar=s.SolarVerified?"P-01 已复电 · A 路供电稳定":"P-01 已复电 · 太阳翼 A 路待复核";
            ui.resultDetailText.text=$"舱内修复 {mission.FixedCount}/3    舱外核查 {done}/3    总用时 {Time(mission.TotalTime)}\n"+
                $"{solar}\n{status}\n{air}\n{water}\n舱内 {Time(mission.IndoorTime)}    整备 {Time(prep)}    舱外 {Time(mission.EvaTime)}";
            route.text=s.SolarVerified?$"太阳翼偏角 {Mathf.Abs(s.SolarAngle)}°     输出 {s.SolarWatts} W    -    负载 {s.Consumption} W    =    回充 {s.SolarWatts-s.Consumption} W":
                $"本班负载 {s.Consumption} W    加上回充预留 {OrbitShift.ChargeReserve} W，太阳翼至少要提供 {s.MinimumSolarWatts} W。";
        }

        static string Time(float seconds)
        {
            int t=Mathf.FloorToInt(seconds);
            return $"{t/60:00}:{t%60:00}";
        }
    }
}