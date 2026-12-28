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
        TMP_Text route, score, photoTitle, noPhotoText, stampLabel;
        RawImage photo;
        RectTransform seal, noPhotoBox, stampGroup, pendingBadge;
        Button learn;
        OrbitInertia trainer;
        OrbitReview deskStudy, logStudy;
        int revision=-1, lastCount=-1;
        bool signed;
        public bool Signed => signed;
        public bool DisplaysPhoto => photo && photo.gameObject.activeInHierarchy && photo.texture;
        public bool StampVisible => stampGroup && stampGroup.gameObject.activeInHierarchy;
        public bool PendingBadgeVisible => pendingBadge && pendingBadge.gameObject.activeInHierarchy;
        public string DetailText => ui && ui.resultDetailText ? ui.resultDetailText.text : "";
        public string ScoreText => score ? score.text : "";
        public string PlanText => route ? route.text : "";
        public string CaptionText => photoTitle ? photoTitle.text : "";
        public bool PhotoAndStampSeparated
        {
            get
            {
                if(!photo || !stampGroup) return false;
                var a=photo.rectTransform;
                var b=stampGroup;
                float aRight=a.anchoredPosition.x+a.sizeDelta.x*.5f;
                float bLeft=b.anchoredPosition.x-b.sizeDelta.x*.5f;
                return bLeft>aRight;
            }
        }

        public bool CloseActiveOverlay()
        {
            if(deskStudy && deskStudy.gameObject.activeSelf) { deskStudy.Close(); return true; }
            if(trainer && trainer.gameObject.activeSelf) { trainer.gameObject.SetActive(false); return true; }
            if(confirm && confirm.gameObject.activeSelf) { confirm.gameObject.SetActive(false); return true; }
            return false;
        }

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
            if(photo) { photo.texture=null; photo.gameObject.SetActive(false); }
            if(noPhotoBox) noPhotoBox.gameObject.SetActive(false);
            if(stampGroup) stampGroup.gameObject.SetActive(false);
            if(pendingBadge) pendingBadge.gameObject.SetActive(false);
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
                if(answer)
                {
                    string letter=id=="Answer0"?"A":id=="Answer1"?"B":id=="Answer2"?"C":"D";
                    Text(t,"Index",letter,-w*.5f+30,0,36,40,21,Ice,C);
                }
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
            deskStudy=OrbitReview.Make(p,mission,.94f);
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
            Label(ui.resultTitleText,-212,248,576,84,48,Paper,TextAlignmentOptions.Left);
            score=Text(p,"Score","",286,248,424,69,28,Gold,R);
            Box(p,"Rule",0,188,1004,2,Tile);

            // B4-05: dedicated photo/unshot frame on left (never overlapped by signoff stamp)
            FlightPanel.Panel(p,"Optics",-312,46,396,246,FlightPanel.Well);
            photo=Rect(p,"ResearchImage",-312,46,376,226).gameObject.AddComponent<RawImage>();
            photo.raycastTarget=false;
            noPhotoBox=Rect(p,"NoPhotoState",-312,46,376,226);
            Box(noPhotoBox,"Bg",0,0,376,226,Hex(0x091623,.92f));
            FlightPanel.Icon(noPhotoBox,Symbol.Camera,0,42,56,Sky);
            noPhotoText=Text(noPhotoBox,"StateText","本班未拍摄观测照片",0,-32,340,94,22,Sky,C);
            noPhotoText.enableWordWrapping=true;
            noPhotoBox.gameObject.SetActive(false);
            photoTitle=Text(p,"Caption","",-312,-102,396,46,24,Sky,C);

            // B4-06/B4-07/B4-08: structured handover report column in center-right
            Label(ui.resultDetailText,132,38,456,278,23,Paper,TextAlignmentOptions.Left);
            ui.resultDetailText.enableWordWrapping=true;
            ui.resultDetailText.fontSizeMin=16;
            ui.resultDetailText.fontSizeMax=23;
            ui.resultDetailText.lineSpacing=9f;

            // B4-09: dedicated non-overlapping scientific signoff stamp zone on far right (coexists with photo)
            stampGroup=Rect(p,"SignoffStamp",438,24,144,186);
            seal=Patch(stampGroup,0,18,124);
            var pill=FlightPanel.OpticalFrame(stampGroup,"StampPill",0,-64,132,38,Mint,.90f,false,7f);
            stampLabel=Text(pill.transform,"StampText","科学签收",0,0,122,32,20,Mint,C);
            stampLabel.fontStyle=FontStyles.Bold;
            stampGroup.gameObject.SetActive(false);

            pendingBadge=Rect(p,"PendingHandover",438,24,140,94);
            FlightPanel.OpticalFrame(pendingBadge,"PendingBg",0,0,140,94,Gold,.88f,false,8f);
            var pTxt=Text(pendingBadge,"PendingText","待交接\n未签收",0,0,126,76,23,Gold,C);
            pTxt.enableWordWrapping=true;
            pTxt.fontStyle=FontStyles.Bold;
            pendingBadge.gameObject.SetActive(false);

            FlightPanel.Panel(p,"Readback",0,-167,1004,64,FlightPanel.Well,2.7f);
            route=Text(p,"MissionPlan","",0,-167,982,56,22,Ice,C);
            route.fontSizeMin=15;
            ButtonAt(p,"Btn_ReportStudy",-342,-250,313,80,"值班实验",true,()=>logStudy.Open());
            ButtonAt(p,"Btn_Assay",0,-250,314,80,"再巡一班",false);
            ButtonAt(p,"Btn_Menu",342,-250,313,80,"主界面",false,BackToMenu);
            logStudy=OrbitReview.Make(p,mission,1.40f);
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

        static string Stars(int count)
        {
            return count>=3?"★★★":count==2?"★★☆":"★☆☆";
        }

        void UpdateScore()
        {
            var s=mission.Shift;
            lastCount=s.Mastered;
            int total=3+(s.SolarVerified?1:0)+(s.ThermalVerified?1:0);
            if(!mission.FullPatrol)
            {
                score.text="装配演示    实验 "+lastCount+" / "+total;
                return;
            }
            int stars=s.StarRating(true,mission.FixedCount,mission.CheckpointsCompleted);
            string tag=mission.CheckpointsCompleted<3?"待交接":stars==3?"零失误":stars==2?"纠错达标":"完成核查";
            score.text=$"{Stars(stars)} {tag}   实验 {lastCount}/{total}";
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
            bool certified=full ? (mission.FixedCount==3 && pending==0) : (mission.FixedCount==3);
            ui.hudPanel.SetActive(false);
            ui.welcomePanel.SetActive(false);
            UpdateScore();
            ui.resultTitleText.text=full?(pending==0?"晨班交接完成 · 已签收":"安全返舱 · 待交接"):"舱内值守已交接";
            if(!recorder) recorder=FindObjectOfType<OrbitRecorder>();
            var shot=recorder?recorder.Photograph:null;
            photo.texture=shot;
            photo.gameObject.SetActive(shot!=null);
            noPhotoBox.gameObject.SetActive(shot==null);
            if(noPhotoText)
                noPhotoText.text=full
                    ? $"本班未拍摄观测照片\n任务目标：{s.Subject}（{s.LoadSummary}）"
                    : "舱内三站装配演示\n自动调校模式未开启观测取景";
            // B4-09: signoff stamp is strictly gated by actual verification and coexists with photograph.
            stampGroup.gameObject.SetActive(certified);
            pendingBadge.gameObject.SetActive(full && !certified);
            if(stampLabel) stampLabel.text=full?"科学签收":"演示签收";
            photoTitle.text=full?s.Subject+(shot?"  /  观测已存档":"  /  本班未拍摄"):"舱内三站  /  装配演示";
            if(s.Training.Completed>0) photoTitle.text+=$"   惯性 {s.Training.Completed}/2";

            if(!full)
            {
                ui.resultDetailText.text=
                    $"舱内修复 {mission.FixedCount}/3   教学自动装配（不计独立手修率）\n"+
                    $"换气  住舱 {s.AirLeft} 格 / 实验舱 {s.AirRight} 格\n"+
                    $"根区含水率 {s.Water}%   目标 {s.Low}–{s.High}%\n"+
                    $"总用时 {Time(mission.TotalTime)}";
                route.text="完整巡检中，你可以自行分配电力和风量，控制根区供水并完成舱外科学签收。";
                return;
            }
            float prep=Mathf.Max(0,mission.TotalTime-mission.EvaTime-mission.IndoorTime);
            int assistedCount=3-s.ManualCount;
            string manualLine=assistedCount==0
                ? $"独立手修率 {s.ManualPercent}%（{s.ManualCount}/3 全手动）"
                : $"独立手修率 {s.ManualPercent}%（手修 {s.ManualCount}/3 · 辅助 {assistedCount} 柜）";
            string alertNote=s.SafetyAlertCount>0 && s.SafetyAlerts.Count>0
                ? "：" + string.Join("、", s.SafetyAlerts) : "";
            string cargoLine=s.CargoDelivered ? "选做货运：已完成（加分项）" : "选做货运：未执行（不扣必做分）";
            string statusLine=pending==0 ? "舱外核查 3/3 全部通过" : "待交接 " + pending + " 项：" + string.Join("、", missing);
            ui.resultDetailText.text=
                $"舱内修复 {mission.FixedCount}/3   {statusLine}\n"+
                $"{manualLine}\n"+
                $"失误 {s.CheckFailures}  ·  纠错 {s.CorrectionCount}  ·  求助 {s.HelpCount}  ·  安全告警 {s.SafetyAlertCount}{alertNote}\n"+
                $"负载：{s.LoadSummary}\n"+
                $"{cargoLine}\n"+
                $"总用时 {Time(mission.TotalTime)}（舱内 {Time(mission.IndoorTime)} · 整备 {Time(prep)} · 舱外 {Time(mission.EvaTime)}）";
            string powerSummary=s.SolarVerified
                ? $"太阳翼 {s.SolarWatts}W - 负载 {s.Consumption}W = 回充 {s.SolarWatts-s.Consumption}W"
                : $"负载 {s.Consumption}W + 回充预留 {OrbitShift.ChargeReserve}W = 需 {s.MinimumSolarWatts}W";
            route.text=powerSummary+"  ｜  三星规则：3/3核查且零失误/零求助/零告警（选做货运不扣分）";
        }

        static string Time(float seconds)
        {
            int t=Mathf.FloorToInt(seconds);
            return $"{t/60:00}:{t%60:00}";
        }
    }
}