using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;
using static SpaceStationVR.Dawn.OrbitTerminal;

namespace SpaceStationVR.Dawn
{
    // Transfer questions give the operator a different situation from the one just repaired.
    public readonly struct OrbitLesson
    {
        public readonly string Name, Question, Left, Right, Explanation, Clue;
        public readonly int Answer;

        OrbitLesson(string name,string question,string correct,string distractor,string explanation,string clue,bool swap)
        {
            Name=name;
            Question=question;
            Explanation=explanation;
            Clue=clue;
            Answer=swap?1:0;
            Left=swap?distractor:correct;
            Right=swap?correct:distractor;
        }

        public static OrbitLesson At(OrbitShift s,int index)
        {
            bool swap=((s.Variant+index+(s.EarthMission?1:0))%2)==1;
            switch(index)
            {
                case 0:
                    int power=s.Powered?s.Consumption:s.FanWatts+s.LampWatts;
                    int hours=s.Variant+2;
                    return new OrbitLesson("能源  /  电量和功率",
                        $"可用电量为 {power*hours} Wh，持续用电 {power} W。\n忽略损耗，电池可以供电多久？",
                        hours+" 小时",hours*2+" 小时",
                        $"{power*hours} Wh ÷ {power} W = {hours} 小时。功率翻倍时，续航减半。",
                        "每小时消耗的电量等于功率乘以一小时。",swap);
                case 1:
                    return new OrbitLesson("生保  /  空气循环",
                        "舱内氧气充足，睡眠区却停止送风。\n在微重力下，哪种情况更值得留意？",
                        "面部呼出气体积聚","二氧化碳沉到地板",
                        "浮力对流很弱。风机带走呼出的气体，再由净化设备处理。",
                        "想一想，微重力下还有明显的上下分层吗？",swap);
                case 2:
                    return new OrbitLesson("种植  /  根区供水",
                        $"根区含水率升到 {s.High+10}%，超过上限 {s.High}%。\n叶片开始萎蔫，先做什么？",
                        "回吸并检查根部通气","加大供水，浸没根部",
                        "孔隙被水占满时，根部也会缺氧。萎蔫不一定是缺水。",
                        "根系也需要呼吸。回想一下目标区的上限。",swap);
                case 4:
                    return new OrbitLesson("热控  /  热辐射",
                        "真空中几乎没有空气对流。\n背阳面的散热器主要怎样把热量送到太空？",
                        "向外发射红外辐射","用风机吹走热空气",
                        "热辐射不需要空气。露出更多散热面可以增加辐射散热。",
                        "风机能搅动舱内气体，但外面是真空。",swap);
                default:
                    return new OrbitLesson("发电  /  投影面积",
                        "同样的日照下，太阳光与板面法线夹角为 60°。\n正对太阳时发电 120 W，此时约有多少？",
                        "60 W","90 W",
                        "受光投影面积减半。120 W × cos 60° = 60 W。",
                        "计算时用角度的余弦。cos 60° 等于 0.5。",swap);
            }
        }
    }

    public sealed class OrbitReview : MonoBehaviour
    {
        StationMissionManager mission;
        int topic;
        OrbitLesson lesson;
        TMP_Text kicker, statement, result, nextCaption;
        readonly TMP_Text[] options=new TMP_Text[2];
        readonly Button[] answers=new Button[2];
        readonly TMP_Text[] badges=new TMP_Text[2];
        readonly Image[] marks=new Image[2], strips=new Image[2], progress=new Image[5];
        Image feedbackIcon;
        Button next;
        public int Topic => topic;
        public OrbitLesson Lesson => lesson;

        public static OrbitReview Make(Transform panel,StationMissionManager owner,float scale)
        {
            var rect=Rect(panel,"Study",0,0,720,360);
            rect.localScale=Vector3.one*scale;
            var page=rect.gameObject.AddComponent<OrbitReview>();
            page.mission=owner;
            page.Build(rect);
            return page;
        }

        void Build(Transform p)
        {
            Box(p,"Backing",0,0,720,p.localScale.x>1.2f?422:360,Ink).raycastTarget=true;
            FlightPanel.Panel(p,"Screen",0,0,720,p.localScale.x>1.2f?422:360,FlightPanel.Glass);
            FlightPanel.Icon(p,FlightPanel.Symbol.Test,-307,131,39,Ice);
            kicker=Text(p,"Topic","",-98,131,358,51,24,Gold);
            for(int i=0;i<5;i++)
                progress[i]=Box(p,"Chapter"+i,98+i*20,130,16,7,Tile);
            ButtonAt(p,"Close",274,132,109,53,"关闭",false,Close,23);
            Box(p,"Rule",0,94,651,2,Tile);
            statement=Text(p,"Experiment","",0,48,658,89,28,Paper,TextAlignmentOptions.Center);
            statement.lineSpacing=2f;
            for(int k=0;k<2;k++)
            {
                int choice=k;
                answers[k]=ButtonAt(p,"Answer"+k,k==0?-167:167,-41,322,75,"",false,()=>Select(choice),25);
                var key=answers[k].transform;
                options[k]=key.Find("Orbit_Caption").GetComponent<TMP_Text>();
                options[k].rectTransform.sizeDelta=new Vector2(241,60);
                options[k].rectTransform.anchoredPosition=new Vector2(23,0);
                FlightPanel.Panel(key,"Badge",-126,0,40,41,FlightPanel.Well,2.4f);
                badges[k]=key.Find("Index").GetComponent<TMP_Text>();
                badges[k].transform.SetAsLastSibling();
                badges[k].rectTransform.anchoredPosition=new Vector2(-126,0);
                marks[k]=FlightPanel.Icon(key,FlightPanel.Symbol.Check,-126,0,29,Mint);
                strips[k]=Box(key,"ChoiceLight",0,30,241,3,Ice);
            }
            FlightPanel.Panel(p,"Note",-81,-125,492,74,FlightPanel.Well,2.35f);
            feedbackIcon=FlightPanel.Icon(p,FlightPanel.Symbol.Tip,-295,-125,32,Ice);
            result=Text(p,"Feedback","",-59,-125,422,64,21,Sky);
            result.enableWordWrapping=true;
            next=ButtonAt(p,"Next",252,-125,151,68,"下一题",true,Next,25);
            nextCaption=next.transform.Find("Orbit_Caption").GetComponent<TMP_Text>();
            Close();
        }

        bool Available(int i) => i==4?mission.FullPatrol && mission.Shift.ThermalVerified:i==3?mission.FullPatrol && mission.Shift.SolarVerified:
            i==0?mission.IsPowerFixed:i==1?mission.IsLifeFixed:mission.IsBioFixed;
        int NextTopic(int after,bool unread)
        {
            for(int n=1;n<=5;n++)
            {
                int i=(after+n)%5;
                if(Available(i) && (!unread || !mission.Shift.Studied(i))) return i;
            }
            return -1;
        }

        public void Open()
        {
            topic=NextTopic(-1,true);
            if(topic<0) topic=NextTopic(-1,false);
            if(topic<0) return;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Show();
        }

        int Following()
        {
            for(int i=topic+1;i<5;i++)
                if(Available(i)) return i;
            return -1;
        }

        void Next()
        {
            int n=Following();
            if(n<0) { Close(); return; }
            topic=n;
            Show();
        }

        void Mark(int i,bool marked,Color tone)
        {
            strips[i].enabled=marks[i].enabled=marked;
            badges[i].enabled=!marked;
            marks[i].sprite=FlightPanel.Cell(32+(int)(i==lesson.Answer ? FlightPanel.Symbol.Check:FlightPanel.Symbol.Close));
            strips[i].color=marks[i].color=options[i].color=tone;
        }

        void Note(string message,FlightPanel.Symbol symbol,Color tone)
        {
            result.text=message;
            result.color=feedbackIcon.color=tone;
            feedbackIcon.sprite=FlightPanel.Cell(32+(int)symbol);
        }

        void Show()
        {
            lesson=OrbitLesson.At(mission.Shift,topic);
            kicker.text=(topic+1).ToString("00")+"    "+lesson.Name;
            for(int i=0;i<5;i++)
            {
                progress[i].enabled=Available(i);
                progress[i].color=mission.Shift.Studied(i)?Mint:i==topic?Gold:Muted;
                progress[i].rectTransform.sizeDelta=new Vector2(16,i==topic?13:6);
            }
            statement.text=lesson.Question;
            options[0].text=lesson.Left;
            options[1].text=lesson.Right;
            bool done=mission.Shift.Studied(topic);
            nextCaption.text=Following()<0?"返回":done?"下一题":"跳过";
            FlightPanel.Skin(next.image,done?FlightPanel.Active:FlightPanel.Key,1.72f);
            nextCaption.color=done?Ink:Paper;
            if(done) Note(lesson.Explanation,FlightPanel.Symbol.Check,Mint);
            else Note("选择预测结果，答错可以重试。",FlightPanel.Symbol.Tip,Sky);
            for(int i=0;i<2;i++)
            {
                answers[i].interactable=!done;
                Mark(i,done && i==lesson.Answer,done?(i==lesson.Answer?Mint:Muted):Paper);
            }
        }

        void Select(int index)
        {
            if(mission.Shift.Studied(topic)) return;
            if(index!=lesson.Answer)
            {
                Note(lesson.Clue,FlightPanel.Symbol.Again,Gold);
                Mark(index,true,Coral);
                DawnAudio.PlayAt("warn",transform.position,.18f);
                return;
            }
            if(mission.Shift.MarkUnderstood(topic) && topic<3) mission.ReadCard();
            DawnAudio.PlayAt("relay",transform.position,.3f,1.16f);
            Show();
        }
        public void Close()=>gameObject.SetActive(false);
    }
}