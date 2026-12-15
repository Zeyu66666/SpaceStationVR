using SpaceStationVR.Interaction;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using static SpaceStationVR.Dawn.OrbitView;
using Symbol=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    /// <summary>A physical three-key instrument, shared between desktop ray and XR direct/ray interaction.</summary>
    public sealed class OrbitConsole : MonoBehaviour
    {
        static readonly string[] Part = { "电池", "滤芯", "培养盒" };
        static readonly string[] Next = { "合闸", "锁环", "自检" };
        static readonly string[] Heading = { "影区供电", "分配风量", "毛细供水" };
        static readonly string[] Lesson = {
            "空间站进入地影时，\n太阳翼发电量下降。\n电池为设备供电，负载越大，\n相同的电量能维持的时间越短。",
            "微重力下，自然对流很弱。\n风机吹走脸旁呼出的气体，\n专用装置再清除二氧化碳。\n滤芯本身不能制造氧气。",
            "微重力下，水很难靠重力流动。\n吸水芯靠毛细作用供水。\n水占满根区孔隙，空气减少，\n根也会缺氧。"
        };
        static readonly string[] Help = {
            "保留风机。点亮的按键表示通电。\n关补光灯可做地球摄影，\n关相机可做幼苗观察。",
            "左键分一格风给住舱，右键给实验舱。\n两色交界要对准白线。\n按中键试吹，确认两舱换气达标。",
            "按中键注水，再按一次停泵。\n瞄准绿色区，两侧键每次调 5%。\n水太多时，左键可回吸。"
        };
        readonly Transform[] keys = new Transform[3];
        readonly TMP_Text[] legends = new TMP_Text[3];
        readonly Image[] strips = new Image[3], pads = new Image[3], glyphs = new Image[3];
        OrbitSchematic diagram;
        readonly float[] pressed = { -2,-2,-2 };
        readonly bool[] over = new bool[3];
        StationMissionManager mission;
        StationOps.StationView st;
        OrbitShift shift;
        Transform fan, eye;
        TMP_Text mode, main, sub, note;
        OrbitGauge gauge;
        int page, lastHash = -1, lastRevision = -1;
        int i;
        float noticeUntil, nextRefresh, lastTrial;
        float nextInput;
        string notice = "";
        bool prevTrial, prevReady;
        public Transform Key(int k) => keys[k];
        public bool LessonOpen => page != 0;
        public string KeyText(int k) => legends[k] ? legends[k].text : "";
        public string Metric => main ? main.text : "";
        public string Instruction => note ? note.text : "";
        public bool CanTune => st.standby && !st.completed && !shift.Locked(i) && !shift.Guided && shift.Running;
        public Transform Focus => keys[1];

        public static OrbitConsole Install(Transform parent, StationOps.StationView station, StationMissionManager manager, Transform head)
        {
            var host = new GameObject("OrbitConsole_" + station.id);
            host.transform.SetParent(parent,false);
            var c = host.AddComponent<OrbitConsole>();
            c.st = station;
            c.i = station.index;
            c.eye = head;
            c.mission = manager;
            c.shift = manager.Shift;
            c.Build();
            return c;
        }

        void Build()
        {
            var position = i == 0 ? new Vector3(1.342f,.169f,.043f) :
                           i == 1 ? new Vector3(-1.342f,.169f,-2.657f) : new Vector3(-.353f,-.067f,-6.783f);
            var rotation = Quaternion.Euler(0, i == 0 ? 90 : i == 1 ? -90 : 180, 0);
            transform.SetPositionAndRotation(position,rotation);
            Model("Deck",transform,Vector3.zero,Quaternion.identity);
            if (i < 2)
            {
                foreach (var end in new[] { "_Cabinet_ScreenGlass", "_Cabinet_ScreenBezel" })
                {
                    var old = GameObject.Find(st.id+end);
                    if (old && old.TryGetComponent<Renderer>(out var r)) r.enabled=false;
                }
            }
            if (i == 1)
            {
                foreach (var end in new[] { "_Cabinet_SwitchPlate", "_Cabinet_Switches" })
                {
                    var old = GameObject.Find(st.id+end);
                    if (old && old.TryGetComponent<Renderer>(out var r)) r.enabled=false;
                }
                var pivot = new GameObject("Blower").transform;
                pivot.SetParent(transform,false);
                pivot.localPosition = new Vector3(.822f,-.124f,.034f);
                Model("Vent",pivot,Vector3.zero,Quaternion.identity);
                Model("Guard",pivot,Vector3.zero,Quaternion.identity);
                fan=Model("Rotor",pivot,Vector3.zero,Quaternion.identity);
            }

            st.panelAnchor=transform.TransformPoint(0,.063f,-.043f);
            st.panel=DawnFonts.WorldCanvas(transform,st.panelAnchor,rotation,680,292);
            st.panel.name="Orbit_Display_"+st.id;
            var root = st.panel.transform;
            FlightPanel.Panel(root,"Glass",0,0,680,292,FlightPanel.Face);
            FlightPanel.Panel(root,"Header",0,110,673,66,FlightPanel.Glass,2.55f);
            Box(root,"Light", -326,112,5,33,Ice);
            st.readout=Text(root,"Value","",-70,112,474,56,29,Paper);
            mode=Text(root,"Mode","",240,112,158,52,25,Ice,TextAlignmentOptions.Right);
            main=Text(root,"Metric","",0,42,638,61,40,Paper,TextAlignmentOptions.Center);
            gauge=Rect(root,"Gauge",0,-14,612,54).gameObject.AddComponent<OrbitGauge>();
            gauge.raycastTarget=false;
            gauge.shift=shift;
            gauge.station=i;
            sub=Text(root,"Meaning","",0,-66,630,45,28,Sky,TextAlignmentOptions.Center);
            note=st.subtitleLine=Text(root,"Action","",0,-116,636,48,30,Gold,TextAlignmentOptions.Center);
            diagram=Rect(root,"Diagram",-220,-31,188,188).gameObject.AddComponent<OrbitSchematic>();
            diagram.station=i;
            diagram.raycastTarget=false;
            diagram.gameObject.SetActive(false);
            for(int k=0;k<3;k++) BuildKey(k);
            mission.OnMissionResetEvent.AddListener(Clear);
            Clear();
        }

        void BuildKey(int k)
        {
            var go = new GameObject(k == 1 ? "Recall_"+st.id : "Orbit_"+st.id+"_Key"+k);
            var key = keys[k] = go.transform;
            key.SetParent(transform,false);
            key.localPosition = new Vector3((k-1)*.23f,-.157f,-.064f);
            go.layer=st.restart.gameObject.layer;
            go.AddComponent<BoxCollider>().size=new Vector3(.218f,.114f,.046f);
            var input=go.AddComponent<XRSimpleInteractable>();
            input.interactionLayers=st.restart.interactionLayers;
            ReachGate.EnsureOn(input);
            input.selectEntered.AddListener(_ => Press(k));
            // Press on select in XR. Desktop dispatches an activation without a selecting interactor.
            input.activated.AddListener(e => { if (e.interactorObject == null || !input.isSelected) Press(k); });
            input.firstHoverEntered.AddListener(_=>over[k]=true);
            input.lastHoverExited.AddListener(_=>over[k]=false);
            if (k==1) st.recall=go;
            Transform root=DawnFonts.WorldCanvas(key,key.position,key.rotation,192,79).transform;
            pads[k]=FlightPanel.Panel(root,"Face",0,0,199,83,FlightPanel.Key,1.91f);
            strips[k]=Box(root,"Signal",0,30,94,3,Ice);
            FlightKey.Connect(key,root,193,-78,.055f);
            glyphs[k]=FlightPanel.Icon(root,Symbol.Manual,-68,-1,36,Ice);
            legends[k]=Text(root,"Legend","",20,-2,132,56,29,Paper,TextAlignmentOptions.Center);
        }

        void OnDestroy()
        {
            if (mission) mission.OnMissionResetEvent.RemoveListener(Clear);
        }

        public void Clear()
        {
            page=0;
            noticeUntil=nextRefresh=nextInput=lastTrial=0;
            lastHash=lastRevision=-1;
            prevTrial=prevReady=false;
            for (int k=0;k<3;k++) pressed[k]=-2;
        }

        public void Notify(string message, float seconds=2.6f)
        {
            notice=message;
            noticeUntil=Time.time+seconds;
            lastHash=-1;
        }

        public void Removed()
        {
            shift.ResetDevice(i);
            Clear();
        }

        public void Inserted()
        {
            page=0;
            noticeUntil=0;
            lastHash=-1;
        }

        public bool CheckOperation()
        {
            if (!mission.FullPatrol || shift.Submit(i))
            {
                page=0;
                noticeUntil=0;
                return true;
            }
            page=0;
            Notify(shift.WhyBlocked(i));
            DawnAudio.PlayAt("warn",transform.position,.32f);
            return false;
        }

        void Press(int k)
        {
            if (!mission || !shift.Running || Time.unscaledTime < nextInput) return;
            nextInput=Time.unscaledTime+.115f;
            pressed[k]=Time.unscaledTime;
            st.lastTouchedAt=Time.time;
            lastHash=-1;
            noticeUntil=0;
            DawnAudio.PlayAt("beep",keys[k].position,.22f,.93f+k*.12f);
            if (page!=0)
            {
                if (k==1) page=0;
                else page=k==0?1:2;
                return;
            }
            if (!st.standby)
            {
                if (k==1)
                {
                    bool ok=StationOps.Instance.TryRecall(st.id);
                    Notify(ok ? Part[i]+"已送到手边，抓住后对准槽口" : "已在手中，瞄准槽口放入");
                }
                else page=k==0?1:2;
                return;
            }
            if (st.completed)
            {
                if (k==1) page=1;
                else if (k==0) page=2;
                else if(!shift.Guided)
                {
                    var recorder=mission.GetComponent<OrbitRecorder>();
                    if (!recorder) recorder=FindObjectOfType<OrbitRecorder>();
                    if (recorder) recorder.RequestCapture();
                }
                return;
            }
            if (CanTune)
            {
                if (!shift.Key(i,k) && !shift.Testing) Notify(shift.WhyBlocked(i));
                return;
            }
            if (k!=1) page=k==0?1:2;
            else if (!st.extra.animating) StationOps.Instance.HandleExtraActivated(st);
        }

        public void SetHover(int k,bool value) => over[k]=value;

        void LateUpdate()
        {
            if (!mission || !eye || !st.panel) return;
            if (i==1 && fan && (shift.Testing || st.completed))
                fan.Rotate(Vector3.forward, (shift.Testing?490:225)*Time.deltaTime, Space.Self);
            if (prevTrial && !shift.Testing && shift.TestComplete && i==1)
                DawnAudio.PlayAt(shift.Ventilated?"success":"warn",transform.position,.38f);
            prevTrial=shift.Testing;
            if (CanTune && shift.Ready(i) && !prevReady) DawnAudio.PlayAt("relay",transform.position,.28f,1.15f);
            prevReady=shift.Ready(i);
            if (Time.time<nextRefresh) return;
            nextRefresh=Time.time+.04f;
            bool close = (eye.position-transform.position).sqrMagnitude < 16f;
            bool held = st.zeroG && st.zeroG.IsGrabbed;
            if (held) { page=0; noticeUntil=0; }
            int hash=page*4096+(st.standby?1:0)+(st.completed?2:0)+(st.extra.done?4:0)+(st.extra.animating?8:0)+
                (noticeUntil>Time.time?16:0)+(held?32:0)+(close?64:0)+(shift.Running?128:0);
            if (lastRevision!=shift.Revision || hash!=lastHash)
            {
                lastRevision=shift.Revision;
                lastHash=hash;
                Refresh(held);
            }
            if (i==1 && shift.Testing && close && Time.time>lastTrial+.08f)
            {
                lastTrial=Time.time;
                gauge.SetVerticesDirty();
            }
            if (!close) return;
            for (int k=0;k<3;k++)
            {
                var down=Time.unscaledTime-pressed[k]<.15f;
                var color=down ? Hex(0xA5DCE3) : over[k] ? Hex(0xCEE9FF) : Color.white;
                if(pads[k].color!=color) pads[k].color=color;
            }
        }

        Symbol KeyMark(int k)
        {
            if(page!=0) return k==0?Symbol.Manual:k==1?Symbol.Again:Symbol.Tip;
            if(!st.standby) return k==0?Symbol.Manual:k==1?(st.zeroG && st.zeroG.IsGrabbed?Symbol.Check:Symbol.Fetch):Symbol.Tip;
            if(st.completed) return k==0?Symbol.Read:k==1?Symbol.Manual:shift.Guided || shift.FieldRecord?Symbol.Check:Symbol.Camera;
            if(!CanTune) return k==0?Symbol.Manual:k==1?Symbol.Switch:Symbol.Tip;
            if(i==0) return k==0?Symbol.Wind:k==1?Symbol.Sun:Symbol.Camera;
            if(i==1) return k==0?Symbol.Home:k==1?Symbol.Wind:Symbol.Test;
            return k==0?Symbol.Less:k==1?(shift.Pumping?Symbol.Terminate:Symbol.Pump):Symbol.More;
        }

        void Legend(int k, string text, Color light)
        {
            bool off=light==Muted;
            bool attention=k==1 && (page!=0 || (!st.standby && light==Gold) ||
                (st.standby && !st.completed && (!CanTune || (i==2 && shift.Pumping))));
            bool selected=page==1 && k==0 || page==2 && k==2;
            int style=attention?FlightPanel.Active:selected?FlightPanel.Blue:off?FlightPanel.Well:FlightPanel.Key;
            if(pads[k].sprite!=FlightPanel.Cell(style)) FlightPanel.Skin(pads[k],style,1.91f);
            legends[k].text=text;
            legends[k].color=attention?Ink:off?Sky:Paper;
            strips[k].color=attention?Hex(0xAB6F21):light;
            var icon=FlightPanel.Cell(32+(int)KeyMark(k));
            if(glyphs[k].sprite!=icon) glyphs[k].sprite=icon;
            glyphs[k].color=attention?Ink:light;
        }

        void Refresh(bool held)
        {
            gauge.standby=st.standby;
            gauge.online=st.completed;
            gauge.gameObject.SetActive(page==0);
            diagram.gameObject.SetActive(page==1);
            gauge.SetVerticesDirty();
            mode.text=page==0 ? "教学模拟" : page==1 ? "原理图解" : "操作提示";
            mode.color=page==0 && st.completed ? Mint : Ice;
            sub.gameObject.SetActive(page==0);
            note.color=Gold;
            main.color=Paper;
            main.rectTransform.anchoredPosition=page==1?new Vector2(105,-12):new Vector2(0,page==0?42:-10);
            main.rectTransform.sizeDelta=page==1?new Vector2(426,170):new Vector2(638,page==0?61:156);
            main.alignment=page==1?TextAlignmentOptions.Left:TextAlignmentOptions.Center;
            main.fontSizeMax=page==0?40:page==1?29:32;
            main.fontSizeMin=page==1?24:28;
            main.lineSpacing=page==0?0:5;
            note.rectTransform.anchoredPosition=new Vector2(page==1?101:0,-116);
            note.fontSizeMax=page==1?24:30;
            note.rectTransform.sizeDelta=new Vector2(page==1?423:636,48);
            if (page!=0)
            {
                main.text=page==1?Lesson[i]:Help[i];
                note.text="按中键返回设备";
                Legend(0,"学原理",Ice);
                Legend(1,"返回",Gold);
                Legend(2,"操作提示",Sky);
                return;
            }
            if (!st.standby)
            {
                main.text=i==0 ? "18.6 V   /   目标 28 V" : i==1 ? "流量仅 0.4 L/min" : "探头无信号";
                sub.text=i==0 ? "地影期，太阳翼供电不足" : i==1 ? "滤芯堵塞，循环风量下降" : "滑轨缺少带探头的培养盒";
                note.text=held?"对准下方亮起的槽口，放入"+Part[i]:"抓取"+Part[i]+"装入槽口，或按中键召回";
                Legend(0,"学原理",Sky);
                Legend(1,held?"已取件":"召回"+Part[i],held?Mint:Gold);
                Legend(2,"操作提示",Sky);
            }
            else if (st.completed || shift.Guided)
            {
                main.text=i==0 ? (shift.Guided ? "电池接入   28 V" : shift.Subject+"   "+shift.Consumption+" W") :
                    i==1 ? "住舱 "+shift.AirLeft+" 格     实验舱 "+shift.AirRight+" 格" : "根区含水率  "+shift.Water+"%";
                main.color=Mint;
                sub.text=i==0?"同样的电量，负载越大，续航越短": i==1?"微重力下靠风机带走呼出的气体":"根部也需要空气，水过多会缺氧";
                if(st.completed)
                {
                    note.color=Mint;
                    note.text=i==0?"供电恢复，留意走廊灯带":i==1?"风机运转，换气恢复":shift.Guided?"培养盒已上线，根区供水正常":shift.FieldRecord?"已将照片存入本次交班报告":shift.EarthMission ? "供水正常，补光暂停，开窗拍摄地球" : "补光已开启，对准幼苗拍摄";
                    Legend(0,"操作回顾",Sky);
                    Legend(1,"学原理",Ice);
                    Legend(2,shift.Guided?"已完成":shift.FieldRecord?"已记录":shift.EarthMission?"拍地球":"拍幼苗",Gold);
                }
                else
                {
                    note.text="演示已自动调校，按红钮或中键启动";
                    Legend(0,"学原理",Sky);
                    Legend(1,"启动",Gold);
                    Legend(2,"操作提示",Sky);
                }
            }
            else if (!CanTune)
            {
                main.text=st.extra.animating ? "正在"+Next[i]+"…" : "调校通过";
                sub.text=i==0 ? "电池接入母线，电流开始流向负载" : i==1 ? "锁环密封，避免空气绕过滤芯" : "接通探头，读取根区含水率";
                note.text=st.extra.animating?"检查机构动作": "按红钮或中键"+(i==2?"启动监测":"重启设备");
                Legend(0,"学原理",Sky);
                Legend(1,st.extra.animating?"请稍候":"启动",Gold);
                Legend(2,"操作提示",Sky);
            }
            else
            {
                bool ready=shift.Ready(i);
                mode.text=Heading[i];
                note.color=ready ? Mint : Gold;
                if (i==0)
                {
                    main.text="负载 "+shift.Consumption+" W   /   上限 "+shift.Capacity+" W";
                    main.color=shift.Consumption>shift.Capacity ? Coral : ready ? Mint : Paper;
                    sub.text=ready?"本班选择了"+shift.Subject:"保留风机，再选一项研究设备";
                    note.text=!shift.Has(OrbitShift.Fan)?"风机必须通电，按左键开启": shift.Consumption>shift.Capacity ?
                        "点击下方开关，断开一项负载":"开启补光灯或相机";
                    Legend(0,"风机 "+shift.FanWatts+"W",shift.Has(OrbitShift.Fan)?Ice:Muted);
                    Legend(1,"补光 "+shift.LampWatts+"W",shift.Has(OrbitShift.Grow)?Mint:Muted);
                    Legend(2,"相机 "+shift.CameraWatts+"W",shift.Has(OrbitShift.Camera)?Gold:Muted);
                    for (int k=0;k<3;k++) if (!shift.Has(1<<k)) Legend(k,k==0?"风机 关":k==1?"补光 关":"相机 关",Muted);
                }
                else if (i==1)
                {
                    main.text=$"住舱 {shift.AirLeft} / {shift.Demand} 格      实验舱 {shift.AirRight} / {10-shift.Demand} 格";
                    sub.text=shift.Testing?"示踪气流通过滤芯…":ready?"两舱换气达标":"风量共 10 格，白线标出所需比例";
                    note.text=shift.TestComplete||shift.Testing?shift.WhyBlocked(i):"按左右键分配风量，中键试吹";
                    Legend(0,"给住舱 +1",Ice);
                    Legend(1,shift.Testing?"试吹中":"试吹",ready?Mint:Paper);
                    Legend(2,"给实验舱 +1",Gold);
                }
                else
                {
                    main.text=$"含水 {shift.Water}%    目标 {shift.Low}–{shift.High}%";
                    sub.text=shift.Water>shift.High?"水占满孔隙会让根部缺氧":"水沿吸水芯进入根区";
                    note.text=shift.Pumping?"按中键停泵，左右键微调":shift.Water>shift.High?"按左键回吸，降到绿色范围":"按中键开泵，在绿色范围内停泵";
                    Legend(0,"回吸 5%",Sky);
                    Legend(1,shift.Pumping?"停泵":"开泵",shift.Pumping?Gold:Ice);
                    Legend(2,"点滴 5%",Ice);
                }
                if (ready) note.text="达标，按红钮"+Next[i]+(i==0?"":"，再按一次启动");
            }
            if (!held && noticeUntil>Time.time)
            {
                note.text=notice;
                note.color=notice.Contains("已送到") || notice.Contains("已在手中") ? Mint : Coral;
            }
        }
    }
}
