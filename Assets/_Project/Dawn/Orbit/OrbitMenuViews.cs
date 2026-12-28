using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using StarPatrol.UI;
using static SpaceStationVR.Dawn.OrbitView;
using Mark=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    // Wide title composition, shared navigation and a field guide readable at arm's length.
    public sealed partial class OrbitMenu
    {
        static readonly Color Moon=Hex(0xFAF8EF), Sand=Hex(0xFFCA77), Blue=Hex(0xA8CBDE);
        const TextAlignmentOptions Left=TextAlignmentOptions.Left,Right=TextAlignmentOptions.Right,CenterAlign=TextAlignmentOptions.Center;
        RectTransform intro, rail, horizon, marker, signature, info;
        TMP_Text programTag, subtitle, guidance, guideNumber, guideTitle, leaveTitle, leaveNote, leaveVerb, shift, goal, elapsed, help, snapshot;
        TMP_Text[] prefs,commands,descriptions;
        Image veil;
        RawImage vista, craft;
        AudioSource ambience, feedback;
        AudioClip hoverSound, touchSound;
        int guidePage,volume,lookSpeed;
        bool still,openingEnabled,narration,subtitles,coast;
        public static bool InertialEVA => Current && Current.coast;
        const string KeyPrefix="Orbit.watch.";
        readonly string[] options={"主音量","飞控语音","通讯字幕","视角灵敏度","苏醒动画","菜单动态效果","舱外滑行"};
        static int Read(string name,int value)=>PlayerPrefs.GetInt(KeyPrefix+name,value);
        void LoadPreferences()
        {
            volume=Mathf.Clamp(Read("volume",8),0,10);
            lookSpeed=Mathf.Clamp(Read("look",5),1,10);
            narration=Read("voice",1)!=0;
            subtitles=Read("subtitles",1)!=0;
            still=Read("motion",1)==0;
            coast=Read("inertial",0)!=0;
            openingEnabled=Read("opening",1)!=0;
            AudioListener.volume=volume*.10f;
            SetVoice();
        }
        void SetVoice()
        {
            if(FlightControlVoice.Instance)
            {
                FlightControlVoice.Instance.SetRadioAudible(narration);
                FlightControlVoice.Instance.SetSubtitlesVisible(subtitles);
            }
        }
        void Change(int i,int direction)
        {
            switch(i)
            {
                case 0: volume=Mathf.Clamp(volume+direction,0,10); AudioListener.volume=.1f*volume;break;
                case 1: narration=!narration;break;
                case 2: subtitles=!subtitles;break;
                case 3: lookSpeed=Mathf.Clamp(lookSpeed+direction,1,10);break;
                case 4: openingEnabled=!openingEnabled;break;
                case 5: still=!still;break;
                case 6: coast=!coast;break;
            }
            SetVoice();
            UpdatePrefs();
#if UNITY_STANDALONE_WIN
            // Virtual input acceptance runs must never change the player's preferences.
            if(OrbitPilot.Enabled) return;
#endif
            PlayerPrefs.SetInt(KeyPrefix+"inertial",coast?1:0);
            PlayerPrefs.SetInt(KeyPrefix+"volume",volume);
            PlayerPrefs.SetInt(KeyPrefix+"look",lookSpeed);
            PlayerPrefs.SetInt(KeyPrefix+"voice",narration?1:0);
            PlayerPrefs.SetInt(KeyPrefix+"subtitles",subtitles?1:0);
            PlayerPrefs.SetInt(KeyPrefix+"motion",still?0:1);
            PlayerPrefs.SetInt(KeyPrefix+"opening",openingEnabled?1:0);
            PlayerPrefs.Save();
        }
        void UpdatePrefs()
        {
            prefs[0].text=(volume*10)+" %";
            prefs[1].text=narration?"开启":"关闭";
            prefs[2].text=subtitles?"开启":"关闭";
            prefs[3].text=lookSpeed+" / 10";
            prefs[4].text=openingEnabled?"开启":"关闭";
            prefs[5].text=still?"关闭":"开启";
            prefs[6].text=coast?"惯性保持":"辅助减速";
            if(help) help.text=coast?(vr?"松开后保持速度，左手次键制动。":"松开后保持速度，按 C 制动。"):"松开后自动减速，适合初次出舱。";
        }
        void Rule(Transform p,float x,float y,float width,float a=.31f) =>
            Box(p,"Separator",x,y,width,1.6f,new Color(.61f,.75f,.86f,a));

        Button Choice(Transform p,string id,string title,float x,float y,float width,float h,Action act,
            bool highlight=false,float size=33,Mark? glyph=null,bool arrow=false,bool solid=false)
        {
            var t=p.Find(id) as RectTransform;
            if(t)
            {
                foreach(Transform item in t) item.gameObject.SetActive(false);
                Center(t,width,h);
                t.anchoredPosition=new Vector2(x,y);
                t.gameObject.SetActive(true);
            }
            else t=Rect(p,id,x,y,width,h);
            var img=t.GetComponent<Image>();
            if(!img) img=t.gameObject.AddComponent<Image>();
            img.sprite=null;
            img.type=Image.Type.Simple; img.raycastTarget=true;
            var b=t.GetComponent<Button>();
            if(!b) b=t.gameObject.AddComponent<Button>();
            b.targetGraphic=img;
            b.transition=Selectable.Transition.None;
            img.CrossFadeColor(Color.white,0,true,true);
            img.canvasRenderer.SetColor(Color.white);
            b.navigation=new Navigation{mode=Navigation.Mode.Automatic};
            b.onClick=new Button.ButtonClickedEvent();
            b.onClick.AddListener(()=>{ if(!b.isActiveAndEnabled) return; Sound(true); act(); });
            var content=Rect(t,"Print",0,0,width,h);
            Color ink=highlight?Ink:Moon;
            bool label=glyph.HasValue;
            if(label) FlightPanel.Icon(content,glyph.Value,-width*.5f+46,0,h*.44f,highlight?Ink:Blue);
            if(arrow) FlightPanel.Icon(content,Mark.Next,width*.5f-41,0,h*.37f,ink);
            var text=Text(content,"Name",title,label?(arrow?15:33):0,0,width-(label?103:14)-(arrow?52:0),h*.87f,size,ink,label?Left:CenterAlign);
            text.characterSpacing=4;
            if(highlight) text.fontStyle=FontStyles.Bold;
            var action=t.gameObject.AddComponent<OrbitMenuFocus>();
            action.Init(this,img,content,text,highlight,solid);
            return b;
        }

        void BuildPages()
        {
            var shader=Resources.Load<Shader>("Orbit/FirstLight");
            if(!shader) shader=Resources.Load<Shader>("Orbit/Briefing");
            vista=backdrop.gameObject.AddComponent<RawImage>();
            vista.texture=Texture2D.whiteTexture;
            vista.raycastTarget=false;
            if(shader)
            {
                panorama=new Material(shader);
                panorama.SetTexture("_Day",Resources.Load<Texture2D>("Orbit/Atlas_daymap"));
                panorama.SetTexture("_Clouds",Resources.Load<Texture2D>("Orbit/Atlas_clouds"));
                panorama.SetTexture("_Cities",Resources.Load<Texture2D>("Orbit/Atlas_nightmap"));
                vista.material=panorama;
            }
            else vista.color=Ink;
            horizon=Rect(backdrop,"Orbital complex",0,10,1200,920);
            craft=horizon.gameObject.AddComponent<RawImage>();
            craft.texture=Resources.Load<Texture2D>("Orbit/Aurora");
            craft.enabled=craft.texture!=null;
            craft.raycastTarget=false;
            veil=Box(backdrop,"Exposure",0,0,1,1,Ink);
            veil.rectTransform.anchorMin=Vector2.zero; veil.rectTransform.anchorMax=Vector2.one;
            veil.rectTransform.offsetMin=veil.rectTransform.offsetMax=Vector2.zero;

            // No case or floating tablet around the title. All navigation uses one left margin.
            intro=Rect(home,"Identity",0,0,1,1);
            Rect(intro,"Insignia",34,428,78,78).gameObject.AddComponent<OrbitPatch>().raycastTarget=false;
            programTag=Text(intro,"Program","轨道科学任务",222,443,248,46,28,Sand);
            programTag.characterSpacing=9;
            Text(intro,"Program EN","O R B I T A L    S C I E N C E",283,411,369,32,17,Blue);
            var title=Text(intro,"Title","星穹巡检官",398,270,811,192,124,Moon);
            title.characterSpacing=5;
            title.fontStyle=FontStyles.Bold;
            var code=Text(intro,"Title EN","O R B I T A L     W A T C H",351,170,695,48,28,Blue);
            code.characterSpacing=9;
            Box(intro,"Sunrise",36,112,70,4,Sand);
            Rule(intro,284,112,426);
            subtitle=Text(intro,"Episode","",348,65,696,62,29,Moon);
            rail=Rect(home,"Navigation",0,0,1,1);
            Choice(home,"Btn_Start","完整巡检",0,0,492,86,()=>Begin(true),true,37,Mark.Orbit,true);
            Choice(home,"Btn_ShortPatrol","舱内演示",0,0,492,82,()=>Begin(false),false,34,Mark.Manual,true,true);
            Choice(rail,"Guide","操作指南",246,-255,492,75,()=>{guidePage=vr?1:0;Show(Page.Controls);},false,31,Mark.Compass);
            Choice(rail,"Settings","游戏设置",246,-335,492,75,()=>Show(Page.Settings),false,31,Mark.Menu);
            Choice(rail,"Exit","退出游戏",246,-415,492,75,()=>Show(Page.Quit),false,31,Mark.Switch);
            guidance=Text(intro,"Detail","",408,-485,816,44,23,Blue);
            signature=Rect(home,"Position",0,0,1,1);
            Text(signature,"Callsign","晨 光 号    /    A U R O R A", -223,26,446,42,23,Moon,Right);
            Text(signature,"Orbit","近地轨道     400 km      ·      7.67 km/s", -245,-17,490,37,22,Blue,Right);
            Rule(signature,-194,59,388,.54f);
            marker=Rect(signature,"Status",-408,60,13,13);
            FlightPanel.Icon(marker,Mark.Sun,0,0,27,Sand);

            pause=PageRoot("Pause");
            Header(pause,"巡检暂停","P A U S E");
            Choice(pause,"Resume","继续巡检",-343,127,468,89,ResumeFlight,true,36,Mark.Route,true);
            Choice(pause,"Guide","操作指南",-343,20,468,85,()=>{guidePage=vr?1:0;Show(Page.Controls);},false,32,Mark.Compass,false,true);
            Choice(pause,"Settings","游戏设置",-343,-82,468,85,()=>Show(Page.Settings),false,32,Mark.Menu,false,true);
            Choice(pause,"ToHome","返回主界面",-343,-184,468,85,()=>Show(Page.Leave),false,32,Mark.Home,false,true);
            Text(pause,"ResumeTip",vr?"按左摇杆继续":"Esc   继续巡检",-325,-330,508,50,26,Blue);
            Box(pause,"Divider",-11,-35,1.5f,440,Tile);
            shift=Text(pause,"Shift","",337,128,510,70,39,Sand);
            elapsed=Text(pause,"Time","",337,48,510,70,31,Moon);
            goal=Text(pause,"Task","",338,-71,510,161,31,Moon);
            goal.enableWordWrapping=true;
            snapshot=Text(pause,"Camera","",337,-201,510,65,26,Blue);

            settings=PageRoot("Settings");
            Header(settings,"游戏设置","S E T T I N G S");
            prefs=new TMP_Text[options.Length];
            for(int j=0;j<prefs.Length;j++)
            {
                int i=j;
                float y=188-73*j;
                Rule(settings,0,y-36,1130);
                Text(settings,"Option"+i,options[i],-286,y,548,74,34,Moon);
                Choice(settings,"Less"+i,"–",142,y,85,64,()=>Change(i,-1),false,39,null,false,true);
                Choice(settings,"More"+i,"＋",516,y,85,64,()=>Change(i,1),false,38,null,false,true);
                prefs[i]=Text(settings,"Value"+i,"",329,y,249,64,31,Sand,CenterAlign);
            }
            help=Text(settings,"CoastHelp","",167,-361,806,61,25,Blue,Right);
            Return(settings);

            controls=PageRoot("Guide");
            Header(controls,"操作指南","F I E L D    G U I D E");
            guideTitle=Text(controls,"Section","",-286,201,600,70,37,Sand);
            guideNumber=Text(controls,"Part","",376,203,380,54,28,Blue,Right);
            commands=new TMP_Text[6]; descriptions=new TMP_Text[6];
            for(int i=0;i<6;i++)
            {
                float y=108-i*68;
                Rule(controls,0,y+34,1157,.22f);
                commands[i]=Text(controls,"Button"+i,"",-394,y,371,59,30,Ice);
                descriptions[i]=Text(controls,"Use"+i,"",182,y,800,63,30,Moon);
            }
            Choice(controls,"Previous","上一页",164,-362,216,77,()=>Guide(-1),false,31,null,false,true);
            Choice(controls,"Next","下一页",445,-362,252,77,()=>Guide(1),true,31);
            Return(controls);

            confirm=PageRoot("Confirm");
            leaveTitle=Text(confirm,"Question","",0,133,1168,111,59,Moon,CenterAlign);
            leaveNote=Text(confirm,"Loss","",0,26,1155,89,32,Blue,CenterAlign);
            Choice(confirm,"Cancel","取消",-186,-142,325,87,Back,false,34,null,false,true);
            leaveVerb=Choice(confirm,"Confirm","确认",186,-142,325,87,Leave,true,34).GetComponentInChildren<TMP_Text>();
            BuildAudio();
        }
        RectTransform PageRoot(string id) => Rect(root,id,0,0,1260,890);
        void Return(RectTransform p) => Choice(p,"Back","返回",-442,-362,277,77,Back,false,31,Mark.Again,false,true);
        void Header(Transform p,string title,string hint)
        {
            Text(p,"Title",title,-259,334,658,121,68,Moon).fontStyle=FontStyles.Bold;
            Text(p,"Line",hint,327,319,483,54,24,Blue,Right);
            Rule(p,-8,254,1158,.55f);
            Box(p,"Sun",-545,255,88,4,Sand);
        }
        float shipX,shipY;
        void LayoutArt(float width,float height)
        {
            if(!intro) return;
            float x=-width*.427f;
            bool compact=width<1700;
            intro.anchoredPosition=rail.anchoredPosition=new Vector2(x,0);
            ((RectTransform)home.Find("Btn_Start")).anchoredPosition=new Vector2(x+246,-32);
            ((RectTransform)home.Find("Btn_ShortPatrol")).anchoredPosition=new Vector2(x+246,-132);
            signature.anchoredPosition=new Vector2(-x,-408);
            shipX=width*(compact?.257f:.202f);
            shipY=compact?44:21;
            float w=Mathf.Min(1234f,width*(compact?.532f:.594f));
            float ratio=craft.texture?craft.texture.height/(float)craft.texture.width:.72f;
            horizon.sizeDelta=new Vector2(w,w*ratio);
        }
        void RefreshPage()
        {
            bool main=page==Page.Home;
            veil.color=Hex(0x030D1A,main?0f:page==Page.Report?.67f:.88f);
            if(main)
            {
                subtitle.text="追光任务     /     晨班  "+(mission.NextShift+1).ToString("00");
                Hint("");
            }
            if(page==Page.Pause)
            {
                shift.text=mission.FullPatrol?"追光任务  ·  完整巡检":"舱内演示";
                elapsed.text=$"巡检 {mission.FixedCount}/3     用时 {Mathf.FloorToInt(mission.ElapsedSeconds/60):00}:{(int)mission.ElapsedSeconds%60:00}";
                goal.text=air && air.IsOutside?"舱外核查  "+mission.CheckpointsCompleted+" / 3\n沿金色扶手移动，留意安全绳。":
                    !mission.IsPowerFixed?"能源柜 P-01\n先找回电池，保持通风负载。":
                    !mission.IsLifeFixed?"环控生保 L-02\n装好滤芯，检查两舱风量。":
                    !mission.IsBioFixed?"生物实验 B-03\n装好培养盒，留出根部通气空间。":
                    !mission.WindowOpenedThisRun?"观景穹顶\n靠近观察窗，面向舷窗停留。":"气闸舱\n穿好舱外服和头盔，再进行泄压。";
                snapshot.text=mission.FullPatrol?(mission.Shift.FieldRecord?"观测影像已存档":"观测影像尚未存档"):"本模式自动调校";
            }
            if(page==Page.Settings) UpdatePrefs();
            if(page==Page.Controls) Guide(0);
            if(page==Page.Quit || page==Page.Leave)
            {
                leaveTitle.text=page==Page.Leave?"返回主界面？":"退出游戏？";
                leaveNote.text=page==Page.Leave?"本班进度和拍摄的照片将被清空。":"下次启动时将保留你的游戏设置。";
                leaveVerb.text=page==Page.Leave?"确认返回":"退出游戏";
            }
        }
        internal void Hint(string id)
        {
            if(!guidance) return;
            guidance.text=id=="Btn_ShortPatrol"?"从装配开始，系统自动调校，完成三站即可交班。":
                id=="Settings"?"调整音量、字幕、视角与舱外滑行。":
                id=="Guide"?"查看键鼠、VR 操作和舱外作业流程。":
                id=="Exit"?"退出本次模拟。":"分配电力，记录观测，再前往舱外巡检。";
        }
        static readonly string[][] GuideData={
            new[]{"核心操控  /  10 键（键鼠）","W A S D · E / Q","水平移动与上浮下潜（舱外自动切慢移）","右键 / Tab","环视四周，Tab 切换自由视角","鼠标左键","统一主交互：抓件、按键、扶手、08 杆停靠","Space  /  C","蹬壁或扶手借力弹射  /  制动悬停","V  /  N  /  P","抬腕面板（戴盔后） /  导航  /  取景拍照","Esc","逐层关闭弹窗或暂停（不穿透）"},
            new[]{"头显操作   /   VR","手柄射线与扳机","指向屏幕或 08 杆停靠面板确认操作","握把键","近处握杆后拉，松开滑行。远处用射线激活。","左 / 右摇杆",Application.platform==RuntimePlatform.Android?"左杆移动，按下暂停。右杆转向；喷气时上下升降":"左杆移动，按下暂停。右杆左右转向","左手主键 / 次键","借力蹬离 / 制动（舱内外通用）","右手主键 / 次键","打开导航 / 进入摄影模式","左手腕表","点左手腕「腕表」展开，右上角点「关闭」收起"},
#if UNITY_ANDROID && !UNITY_EDITOR
            new[]{"手柄操作   /   视角与物品","右摇杆","左右转身；舱内上下抬头/低头，喷气时直接升降","俯仰回正","摇杆回中后，按一下右摇杆","拿起物品","中指按住侧握键，保持抓取","旋转物品","按住持物手的食指扳机，再拨右摇杆","恢复视角控制","松开扳机，右摇杆回中后再推","舱外升降","开启喷气后右摇杆上下推（低头前推也可下降）"},
#endif
            new[]{"舱外作业与辅助快捷键","左键（主交互）","沿 01–12 金杆攀爬（0 耗氮）；08 杆点面板停靠","V  抬腕总控","集中操作滤光镜、喷气、巡游、收绳、返舱","J  冷气背包","有限氮气推进（低量提示最近扶手，回闸补满）","B  /  T  /  R","辅助快捷：收绳 / 返舱 / 机械臂巡游","G  /  K  /  F","辅助快捷：滤光镜 / 讲解开关 / 08 停靠兼容","H / X / Z / 1-4","手册 / 放件 / 防回弹 / 气闸快捷（非必记）"},
            new[]{"惯性训练   /   选做","位置","飞控台 F-04 或生活舱锻炼区的屏幕","推离","一次冲量改变滑块的动量。","滑行","这个模拟忽略阻力，松手后速度保持不变。","反推","滑块中心进入绿区时，用相反的冲量停住。","增加载荷","再带上工具，对比两次的滑行速度。","舱外辅助","设置中可切换辅助减速和惯性保持。"},
            new[]{"追光任务   /   诊断要点","能源 P‑01","风机必须保留，暂卸补光→拍地球，暂卸相机→看幼苗。","生保 L‑02","隐藏目标配比，看 CO2 双灯与风压指针调平后试吹。","实验 B‑03","补水至目标区，过量回吸；补光状态跟随 P-01 选择。","观测记录","按 P 或 B-03 键取景实拍，照片存入交班报告。","出舱核查","08 杆点面板停靠，追光达标，看温区趋势调百叶。","交班复盘","用 4 选 1 实景诊断复盘本班数据，零失误获三星。"}
        };
        void Guide(int delta)
        {
            guidePage=(guidePage+delta+GuideData.Length)%GuideData.Length;
            var data=GuideData[guidePage];
            guideNumber.text=(guidePage+1).ToString("00")+"    /    "+GuideData.Length.ToString("00");
            guideTitle.text=data[0];
            for(int i=0;i<6;i++){commands[i].text=data[i*2+1]; descriptions[i].text=data[i*2+2];}
        }
        void Leave()
        {
            if(page==Page.Leave){ResumeTime();console.BackToMenu();return;}
            if(page!=Page.Quit) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
        void AnimatePages()
        {
            float t=still?0:Time.unscaledTime;
            horizon.anchoredPosition=new Vector2(shipX+Mathf.Sin(t*.085f)*10,shipY+Mathf.Sin(t*.13f)*6);
            if(panorama) panorama.SetFloat("_Clock",t);
            if(marker) marker.localRotation=Quaternion.Euler(0,0,t*4);
            if(ambience) ambience.volume=Mathf.MoveTowards(ambience.volume,page==Page.Home?.25f:.11f,Time.unscaledDeltaTime*.33f);
        }

        void BuildAudio()
        {
            feedback=gameObject.AddComponent<AudioSource>();
            feedback.playOnAwake=false; feedback.ignoreListenerPause=true;
            ambience=gameObject.AddComponent<AudioSource>();
            ambience.ignoreListenerPause=true; ambience.loop=true; ambience.playOnAwake=false;
            ambience.volume=0;
            hoverSound=Tone("Hover",.07f,740,false);
            touchSound=Tone("Accept",.23f,440,false);
            ambience.clip=Tone("Orbital dawn",16,55,true);

        }
        static AudioClip Tone(string id,float length,float freq,bool bed)
        {
            const int rate=24000;
            var data=new float[(int)(length*rate)];
            float Tau=2*Mathf.PI;
            for(int i=0;i<data.Length;i++)
            {
                float u=i/(float)data.Length;
                float t=i/(float)rate;
                float phase=t*Tau;
                data[i]=bed?
                    .102f*Mathf.Sin(phase*freq)+.092f*Mathf.Sin(phase*110)+
                    .075f*Mathf.Sin(phase*164.8125f)*(.52f+.46f*Mathf.Sin(u*Tau))+
                    .062f*Mathf.Sin(phase*220.1875f)*(.55f+.43f*Mathf.Cos(u*Tau*2))+
                    .036f*Mathf.Sin(phase*329.625f)*(.54f+.44f*Mathf.Sin(u*Tau*3)):
                    .17f*Mathf.Sin(Mathf.Min(u*12,1)*1.57f)*Mathf.Pow(1-u,3)*
                       (Mathf.Sin(phase*freq)+.57f*Mathf.Sin(phase*freq*1.5f));
            }
            var clip=AudioClip.Create(id,data.Length,1,rate,false);clip.SetData(data,0);return clip;
        }
        internal void Sound(bool activate)
        {
            if(feedback && (activate || Time.unscaledTime-entered>.13f))
                feedback.PlayOneShot(activate?touchSound:hoverSound,activate?.6f:.24f);
        }
    }

    internal sealed class OrbitMenuFocus:MonoBehaviour, IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler,IPointerUpHandler,ISelectHandler,IDeselectHandler
    {
        OrbitMenu owner;
        Image image,stripe;
        RectTransform ink;
        TMP_Text title;
        bool over,pressed,selected,hot,filled;
        float weight;
        public void Init(OrbitMenu menu,Image bg,RectTransform content,TMP_Text label,bool primary,bool solid)
        {
            owner=menu; image=bg; ink=content; title=label; hot=primary;filled=solid;
            float width=image.rectTransform.sizeDelta.x, height=image.rectTransform.sizeDelta.y;
            stripe=Box(transform,"Focus",3-width*.5f,0,5,height,Ice);
            Paint();
        }
        public void OnPointerEnter(PointerEventData e){ over=true; owner.Hint(name); owner.Sound(false); }
        public void OnPointerExit(PointerEventData e){over=pressed=false;owner.Hint("");}
        public void OnPointerDown(PointerEventData e){pressed=true;}
        public void OnPointerUp(PointerEventData e){pressed=false;}
        public void OnSelect(BaseEventData e){selected=true;owner.Hint(name);}
        public void OnDeselect(BaseEventData e){selected=false;}
        void OnDisable(){over=pressed=selected=false;weight=0;if(image && stripe) Paint();}
        void Update()
        {
            float target=over||selected?1:0;
            float before=weight;
            weight=Mathf.MoveTowards(weight,target,OrbitMenu.ReducedMotion?1:Time.unscaledDeltaTime*9f);
            if(before!=weight || pressed || ink.localScale.x!=1) Paint();
        }
        void Paint()
        {
            image.color=pressed?Hex(0x8CBFD5):hot?Color.Lerp(Hex(0xFFC170),Hex(0xFFE8B8),weight):
                Color.Lerp(Hex(0x34516B,filled?.48f:.025f),Hex(0x28647D,.89f),weight);
            stripe.color=hot?Hex(0xFFF4CB,weight):Hex(0x75ECFB,weight);
            ink.localScale=Vector3.one*(pressed?.968f:1);
            ink.anchoredPosition=new Vector2(!OrbitMenu.ReducedMotion && image.rectTransform.sizeDelta.x>350?weight*7:0,0);
        }
    }
}
