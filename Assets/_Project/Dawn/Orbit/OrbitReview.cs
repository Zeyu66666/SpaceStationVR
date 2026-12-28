using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;
using static SpaceStationVR.Dawn.OrbitTerminal;

namespace SpaceStationVR.Dawn
{
    // B4-04: 4-option live-shift instrument diagnosis using actual telemetry readings from this shift.
    public readonly struct OrbitLesson
    {
        public readonly string Name, Reading, Question, Explanation, Clue;
        public readonly string[] Options;
        public readonly int Answer;

        OrbitLesson(string name, string reading, string question, string correct, string d1, string d2, string d3,
            string explanation, string clue, int rotation)
        {
            Name = name;
            Reading = reading;
            Question = question;
            Explanation = explanation;
            Clue = clue;
            int slot = ((rotation % 4) + 4) % 4;
            Answer = slot;
            var raw = new[] { correct, d1, d2, d3 };
            Options = new string[4];
            for (int i = 0; i < 4; i++) Options[(i + slot) % 4] = raw[i];
        }

        public static OrbitLesson At(OrbitShift s, int index)
        {
            int rot = s.Variant * 3 + index + (s.EarthMission ? 1 : 0);
            switch (index)
            {
                case 0:
                {
                    int fullLoad = s.FanWatts + s.LampWatts + s.CameraWatts;
                    int keptLoad = s.Powered ? s.Consumption : s.FanWatts + s.LampWatts;
                    string shed = s.EarthMission ? "补光灯" : "科学相机";
                    string kept = s.EarthMission ? "科学相机" : "补光灯";
                    return new OrbitLesson(
                        "P-01 能源诊断  /  功率上限",
                        $"本班实测 · 上限 {s.Capacity} W · 风机 {s.FanWatts} W · 补光 {s.LampWatts} W · 相机 {s.CameraWatts} W · 选定 {s.Subject}",
                        $"地影期三项全开达 {fullLoad} W，超出上限 {s.Capacity} W。保障「{s.Subject}」且维持通风，应如何配电？",
                        $"保留风机与{kept}，暂卸{shed}（负载 {keptLoad} W ≤ {s.Capacity} W）",
                        $"关闭风机，同时保留补光灯与科学相机",
                        $"三项全开强行合闸，等待太阳翼自动补足",
                        $"只保留风机，将补光灯与科学相机全部断开",
                        $"依据：{s.FanWatts} + {(s.EarthMission ? s.CameraWatts : s.LampWatts)} = {keptLoad} W ≤ {s.Capacity} W；微重力必须保持风机供电，且太阳翼回充至少需 {s.MinimumSolarWatts} W。",
                        "提示：微重力下风机绝不能断电，且总负载不得超过本班功率上限。",
                        rot);
                }
                case 1:
                {
                    int initL = s.InitialAirLeft;
                    int initR = OrbitShift.Steps - initL;
                    bool leftShort = initL < s.Demand;
                    string shortCabin = leftShort ? "住舱" : "实验舱";
                    string otherCabin = leftShort ? "实验舱" : "住舱";
                    return new OrbitLesson(
                        "L-02 生保诊断  /  缺风告警",
                        $"本班实测 · 初始住舱 {initL} 格 / 实验舱 {initR} 格 · 达标配比 {s.Demand} : {OrbitShift.Steps - s.Demand}",
                        $"试吹检测「{shortCabin}」CO2 报警灯亮起、风压指针偏离中心。下一步正确处置是？",
                        $"向{shortCabin}逐格增风，待两舱 CO2 灯同绿、风压居中后试吹确认",
                        $"向{otherCabin}继续增风，让气体自然扩散回{shortCabin}",
                        $"无需调风，微重力下 CO2 会自行沉降到地板被吸收",
                        $"直接旋紧滤芯锁环跳过风量分配，靠风机额定转速补偿",
                        $"依据：微重力下几乎无浮力对流，呼出气体易在缺风侧积聚；本班平衡点为住舱 {s.Demand} 格 / 实验舱 {OrbitShift.Steps - s.Demand} 格。",
                        "提示：微重力没有明显上下分层，哪一舱 CO2 报警就需要向哪一舱增加送风。",
                        rot);
                }
                case 2:
                {
                    bool wetStart = s.Variant == 2;
                    int sampleWater = wetStart ? 90 : 15;
                    return new OrbitLesson(
                        "B-03 实验诊断  /  根区含水",
                        $"本班实测 · 初始含水 {sampleWater}% · 安全区间 {s.Low}–{s.High}% · 当前 {s.Water}%（孔隙 {100 - s.Water}%）",
                        wetStart
                            ? $"根区含水达 {sampleWater}%（远超上限 {s.High}%）且叶片萎蔫，首要措施是？"
                            : $"根区含水仅 {sampleWater}%（低于下限 {s.Low}%），毛细吸水芯干涸，应如何操作？",
                        wetStart
                            ? $"按回吸将含水降至 {s.Low}–{s.High}%，恢复根部空气孔隙通气"
                            : $"开启水泵或点滴补水至 {s.Low}–{s.High}%，同时保留足够空气孔隙",
                        wetStart
                            ? "继续开泵注水至 100%，用纯水完全浸没根系"
                            : "持续注水直到 100% 满水，避免再次偏干",
                        "关闭补光灯即可自动恢复根区含水率",
                        "拔出培养盒重新插入，无需调节含水率",
                        $"依据：微重力下水靠毛细作用供水，安全区 {s.Low}–{s.High}% 兼顾水分与根部呼吸所需空气孔隙（当前剩余 {100 - s.Water}%）。",
                        "提示：根系既需要水分也需要空气孔隙，过高过低都会影响生长。",
                        rot);
                }
                case 4:
                {
                    bool cold = s.InitialTemperature < 16;
                    int finalT = Mathf.RoundToInt(s.ApparatusTemperature);
                    return new OrbitLesson(
                        "热控诊断  /  冷热工况",
                        $"本班实测 · 初温 {s.InitialTemperature} °C · 百叶初始{(cold ? "展开" : "收拢")} · 安全区 16–26 °C · 终温 {finalT} °C",
                        cold
                            ? $"背阳面热控 {s.InitialTemperature} °C（偏冷 ↓）且百叶展开，应如何处置？"
                            : $"背阳面热控 {s.InitialTemperature} °C（偏热 ↑）且百叶收拢，应如何处置？",
                        cold
                            ? $"收拢百叶减少辐射散热，待回温至 {finalT} °C 安全区再合盖"
                            : $"展开百叶增大辐射散热，待降温至 {finalT} °C 安全区再合盖",
                        cold
                            ? "继续展开百叶增大散热面积，使温度更快回升"
                            : "保持收拢百叶减少暴露面，等舱外空气对流冷却",
                        "趁温度尚未进入 16–26 °C 立即合盖锁止，避免热量流失",
                        "开启舱外风机吹散热量，加速对流换热",
                        $"依据：真空中无空气对流，辐射器依靠红外辐射散热；{(cold ? "收拢" : "展开")}百叶改变有效辐射面，本班由 {s.InitialTemperature} °C 调至 {finalT} °C 后满足合盖联锁。",
                        "提示：太空是真空，散热靠红外辐射；展开增加散热、收拢减少散热。",
                        rot);
                }
                default:
                {
                    int initDeg = s.InitialSolarAngle;
                    int initW = Mathf.RoundToInt(OrbitShift.SolarOutput(initDeg));
                    string dirBtn = initDeg < 0 ? "+15°" : "−15°";
                    string wrongBtn = initDeg < 0 ? "−15°" : "+15°";
                    return new OrbitLesson(
                        "太阳翼诊断  /  功率不足",
                        $"本班实测 · 初始偏角 {(initDeg > 0 ? "+" : "")}{initDeg}° · 初始发电 {initW} W · 最低需求 {s.MinimumSolarWatts} W（含 32 W 回充）",
                        $"当前发电 {initW} W 低于 {s.MinimumSolarWatts} W 门槛且 A 主路无法签收，应先怎样调整？",
                        $"按 {dirBtn} 将偏角调近 0° 提升发电，达标后切 A 主路保持 1.4 秒",
                        $"按 {wrongBtn} 继续增大偏角绝对值，再尝试签收 A 路",
                        "直接切换 B 备用路绕过发电门槛完成核查",
                        "无需转动翼面，等待电池自动回充至 120 W",
                        $"依据：发电量 P = 120 × cos(θ)，本班负载 {s.Consumption} W + 回充预留 {OrbitShift.ChargeReserve} W = {s.MinimumSolarWatts} W，向 0° 调角方可满足 A 主路签收。",
                        $"提示：当前偏角 {(initDeg > 0 ? "+" : "")}{initDeg}°，要让偏角更接近 0° 才能提高有效受光面积。",
                        rot);
                }
            }
        }
    }

    public sealed class OrbitReview : MonoBehaviour
    {
        StationMissionManager mission;
        int topic;
        OrbitLesson lesson;
        TMP_Text kicker, telemetry, statement, result, nextCaption;
        readonly TMP_Text[] options=new TMP_Text[4];
        readonly Button[] answers=new Button[4];
        readonly TMP_Text[] badges=new TMP_Text[4];
        readonly Image[] marks=new Image[4], strips=new Image[4], progress=new Image[5];
        Image feedbackIcon;
        Button next;
        public int Topic => topic;
        public OrbitLesson Lesson => lesson;
        public int OptionCount => answers.Length;

        public static OrbitReview Make(Transform panel,StationMissionManager owner,float scale)
        {
            var rect=Rect(panel,"Study",0,0,760,430);
            rect.localScale=Vector3.one*scale;
            var page=rect.gameObject.AddComponent<OrbitReview>();
            page.mission=owner;
            page.Build(rect);
            return page;
        }

        void Build(Transform p)
        {
            Box(p,"Backing",0,0,760,430,Ink).raycastTarget=true;
            FlightPanel.Panel(p,"Screen",0,0,760,430,FlightPanel.Glass);
            FlightPanel.Icon(p,FlightPanel.Symbol.Test,-332,176,34,Ice);
            kicker=Text(p,"Topic","",-122,176,374,46,23,Gold);
            for(int i=0;i<5;i++)
                progress[i]=Box(p,"Chapter"+i,98+i*22,176,16,7,Tile);
            ButtonAt(p,"Close",300,176,106,48,"关闭",false,Close,22);
            Box(p,"Rule",0,144,704,2,Tile);
            FlightPanel.Panel(p,"TelemetryBar",0,116,704,38,FlightPanel.Well,2.4f);
            telemetry=Text(p,"Telemetry","",0,116,684,32,18,Ice,TextAlignmentOptions.Center);
            telemetry.fontSizeMin=13;
            statement=Text(p,"Experiment","",0,60,702,64,22,Paper,TextAlignmentOptions.Center);
            statement.enableWordWrapping=true;
            statement.fontSizeMin=17;
            statement.lineSpacing=2f;
            for(int k=0;k<4;k++)
            {
                int choice=k;
                float x=(k%2==0)?-176f:176f;
                float y=(k<2)?-18f:-94f;
                answers[k]=ButtonAt(p,"Answer"+k,x,y,340,68,"",false,()=>Select(choice),19);
                var key=answers[k].transform;
                options[k]=key.Find("Orbit_Caption").GetComponent<TMP_Text>();
                options[k].rectTransform.sizeDelta=new Vector2(268,58);
                options[k].rectTransform.anchoredPosition=new Vector2(22,0);
                options[k].alignment=TextAlignmentOptions.Left;
                options[k].enableWordWrapping=true;
                options[k].fontSizeMin=14;
                options[k].fontSizeMax=18;
                FlightPanel.Panel(key,"Badge",-142,0,36,36,FlightPanel.Well,2.4f);
                badges[k]=key.Find("Index").GetComponent<TMP_Text>();
                badges[k].transform.SetAsLastSibling();
                badges[k].rectTransform.anchoredPosition=new Vector2(-142,0);
                marks[k]=FlightPanel.Icon(key,FlightPanel.Symbol.Check,-142,0,26,Mint);
                strips[k]=Box(key,"ChoiceLight",0,30,266,3,Ice);
            }
            FlightPanel.Panel(p,"Note",-86,-172,526,64,FlightPanel.Well,2.35f);
            feedbackIcon=FlightPanel.Icon(p,FlightPanel.Symbol.Tip,-322,-172,28,Ice);
            result=Text(p,"Feedback","",-62,-172,462,56,17,Sky);
            result.enableWordWrapping=true;
            result.fontSizeMin=13;
            next=ButtonAt(p,"Next",268,-172,156,64,"下一题",true,Next,23);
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
            OrbitMenu.Current?.RefreshMenuButtons();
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
            telemetry.text=lesson.Reading;
            statement.text=lesson.Question;
            for(int k=0;k<4;k++) options[k].text=lesson.Options[k];
            bool done=mission.Shift.Studied(topic);
            nextCaption.text=Following()<0?"返回":done?"下一题":"跳过";
            FlightPanel.Skin(next.image,done?FlightPanel.Active:FlightPanel.Key,1.72f);
            nextCaption.color=done?Ink:Paper;
            if(done) Note(lesson.Explanation,FlightPanel.Symbol.Check,Mint);
            else Note("根据本班仪表读数选择唯一正确诊断，答错可重试。",FlightPanel.Symbol.Tip,Sky);
            for(int i=0;i<4;i++)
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
        public void Close()
        {
            gameObject.SetActive(false);
            OrbitMenu.Current?.RefreshMenuButtons();
        }
    }
}