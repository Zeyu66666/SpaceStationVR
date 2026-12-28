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
            "左键分一格风给住舱，右键给实验舱。\n观察两舱 CO2 灯色与风压平衡指针，\n调平至双灯转绿后按中键试吹确认。",
            "按中键注水，再按一次停泵。\n瞄准绿色区，两侧键每次调 5%。\n水太多时，左键可回吸。"
        };
        readonly Transform[] keys = new Transform[3];
        readonly TMP_Text[] legends = new TMP_Text[3];
        readonly Image[] strips = new Image[3], pads = new Image[3], glyphs = new Image[3];
        GameObject co2Row;
        readonly Image[] co2Lamps = new Image[2];
        readonly TMP_Text[] co2Labels = new TMP_Text[2];
        Transform helpKey;
        Image helpPad;
        TMP_Text helpLabel;
        OrbitSchematic diagram;
        readonly float[] pressed = { -2,-2,-2 };
        readonly bool[] over = new bool[3];
        StationMissionManager mission;
        StationOps.StationView st;
        OrbitShift shift;
        Transform fan, eye;
        TMP_Text mode, main, sub, note;
        OrbitGauge gauge;
        public OrbitService Service {get; private set;}
        int page, lastHash = -1, lastRevision = -1;
        int i;
        float noticeUntil, nextRefresh, lastTrial;
        float nextInput;
        string notice = "";
        bool prevTrial, prevReady;
        public Transform Key(int k) => keys[k];
        public Transform HelpKey => helpKey;
        public Color Co2LampColor(int side) => side >= 0 && side < 2 && co2Lamps[side] ? co2Lamps[side].color : Color.clear;
        public string SubText => sub ? sub.text : "";
        public bool LessonOpen => page != 0;
        public string KeyText(int k) => legends[k] ? legends[k].text : "";
        public string Metric => main ? main.text : "";
        public string Instruction => note ? note.text : "";
        public const float ConsoleRayReach = 1.55f;
        static bool IsVR => Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive;

        static bool ReachAllows(IXRInteractor source, Transform target)
        {
            if (source == null || target == null) return true;
            var col = target.GetComponentInChildren<Collider>();
            if (col == null) return true;
            return source is XRRayInteractor ray
                ? PhysicalReach.CanReach(ray.transform, col, ConsoleRayReach) && !PhysicalReach.BlockedByWall(ray.transform, col)
                : PhysicalReach.HandCanReach(source.transform, col);
        }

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
            if (i == 1)
            {
                co2Row = Rect(root, "Co2Indicators", 0, 44, 646, 44).gameObject;
                for (int s = 0; s < 2; s++)
                {
                    float sx = s == 0 ? -244f : 244f;
                    var badge = Rect(co2Row.transform, s == 0 ? "Co2Left" : "Co2Right", sx, 0, 152, 40);
                    FlightPanel.Panel(badge, "Well", 0, 0, 152, 40, FlightPanel.Well, 2.2f);
                    co2Lamps[s] = Box(badge, "Lamp", -56, 0, 14, 14, Gold);
                    co2Labels[s] = Text(badge, "Tag", s == 0 ? "住舱 CO2" : "实验 CO2", 12, 0, 118, 34, 19, Paper, TextAlignmentOptions.Center);
                }
                co2Row.SetActive(false);

                // Compact header help key inside the display bezel (does not enlarge console bounds).
                var hRect = Rect(root, "Orbit_" + st.id + "_Help", 246, 112, 128, 44, -4);
                helpKey = hRect;
                helpPad = FlightPanel.Panel(hRect, "Cap", 0, 0, 128, 44, FlightPanel.Key, 2.1f);
                FlightPanel.Icon(hRect, Symbol.Tip, -42, 0, 22, Ice);
                helpLabel = Text(hRect, "Label", "求助提示", 16, 0, 88, 36, 20, Paper, TextAlignmentOptions.Center);
                var hGo = hRect.gameObject;
                hGo.layer = st.restart.gameObject.layer;
                hGo.AddComponent<BoxCollider>().size = new Vector3(128, 44, 28);
                var hInput = hGo.AddComponent<XRSimpleInteractable>();
                hInput.interactionLayers = st.restart.interactionLayers;
                ReachGate.EnsureOn(hInput, ConsoleRayReach);
                hInput.selectEntered.AddListener(e => PressHelp(e.interactorObject));
                hInput.activated.AddListener(e => { if (e.interactorObject == null || !hInput.isSelected) PressHelp(e.interactorObject); });
                FlightKey.Connect(hRect, hRect, 128, 44, .05f);
                hGo.SetActive(false);
            }
            for(int k=0;k<3;k++) BuildKey(k);
            Service=OrbitService.Install(st,shift,eye);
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
            ReachGate.EnsureOn(input, ConsoleRayReach);
            input.selectEntered.AddListener(e => Press(k, e.interactorObject));
            // Press on select in XR. Desktop dispatches an activation without a selecting interactor.
            input.activated.AddListener(e => { if (e.interactorObject == null || !input.isSelected) Press(k, e.interactorObject); });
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
            if(shift.Running && !shift.Guided)
                FlightControlVoice.Teach(i==0?"lab_power":i==1?"lab_air":"lab_root");
            page=0;
            noticeUntil=0;
            lastHash=-1;
        }

        public bool CheckOperation(bool assisted=false)
        {
            if (!mission.FullPatrol || shift.Submit(i,assisted))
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

        public void PressHelp() => PressHelp(null);

        void PressHelp(IXRInteractor source)
        {
            if (!mission || !shift.Running || Time.unscaledTime < nextInput) return;
            if (!CanTune || shift.Ready(i)) return;
            if (helpKey && !ReachAllows(source, helpKey))
            {
                Notify("距离过远，请靠近操作", 2.0f);
                DawnAudio.PlayAt("warn", helpKey.position, .28f);
                return;
            }
            nextInput = Time.unscaledTime + .14f;
            st.lastTouchedAt = Time.time;
            shift.RequestHelp(i);
            lastHash = -1;
            noticeUntil = 0;
            DawnAudio.PlayAt("beep", transform.position, .22f, 1.12f);
        }

        void Press(int k, IXRInteractor source = null)
        {
            if (!mission || !shift.Running || Time.unscaledTime < nextInput) return;
            if (!ReachAllows(source, keys[k]))
            {
                Notify("距离过远，请靠近操作", 2.0f);
                DawnAudio.PlayAt("warn", keys[k].position, .28f);
                return;
            }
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
                if (shift.Ready(i))
                {
                    if (k == 0) page = 1;
                    else if (k == 2) page = 2;
                    else if (Service)
                    {
                        Service.ToggleBraceLock();
                        Notify(Service.Locked ? "已锁防回弹，可随时松手换手" : "已解除防回弹锁定", 2.0f);
                    }
                    return;
                }
                bool changed = shift.Key(i, k);
                if (i == 1 && changed)
                {
                    if (k == 1 && shift.Testing)
                        DawnAudio.PlayAt(shift.AirLeft == shift.Demand ? "airflow_ok" : "airflow_skew", transform.position, .28f, 1f);
                    else if (k != 1)
                    {
                        float bal = 1f - Mathf.Clamp01(Mathf.Abs(shift.AirLeft - shift.Demand) / 5f);
                        DawnAudio.PlayAt("vent_shift", transform.position, .22f, .84f + .32f * bal);
                    }
                }
                if (!changed && !shift.Testing) Notify(shift.WhyBlocked(i));
                return;
            }
            if (k!=1) page=k==0?1:2;
            else if (!st.extra.animating) StationOps.Instance.HandleExtraActivated(st);
        }

        public void SetHover(int k,bool value) => over[k]=value;

        void LateUpdate()
        {
            if (!mission || !eye || !st.panel) return;
            if (i==1 && fan)
            {
                var bus=CabinPowerCascade.Instance;
                float rpm=shift.Testing?490f:st.completed?225f:bus?bus.FanSpeed*134f:0;
                if(rpm>0) fan.Rotate(Vector3.forward,rpm*Time.deltaTime,Space.Self);
            }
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
                (noticeUntil>Time.time?16:0)+(held?32:0)+(close?64:0)+(shift.Running?128:0)+(Service && Service.Locked?256:0);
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
            if(shift.Ready(i)) return k==0?Symbol.Manual:k==1?Symbol.Lock:Symbol.Tip;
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
            bool manual=page==0 && CanTune && shift.Ready(i);
            bool l2Tuning = i == 1 && page == 0 && CanTune && !manual;
            if (co2Row) co2Row.SetActive(l2Tuning);
            if (helpKey) helpKey.gameObject.SetActive(l2Tuning);
            mode.gameObject.SetActive(!l2Tuning);
            Service.gameObject.SetActive(manual);
            main.gameObject.SetActive(!manual);
            gauge.gameObject.SetActive(page==0 && !manual);
            diagram.gameObject.SetActive(page==1);
            gauge.SetVerticesDirty();
            mode.text=page==0 ? (st.completed && !shift.Guided ? ((shift.AssistedMask & (1<<i))!=0?"辅助完成":"手动完成") : "教学模拟") : page==1 ? "原理图解" : "操作提示";
            mode.color=page==0 && st.completed ? Mint : Ice;
            sub.gameObject.SetActive(page==0 && !manual);
            note.color=Gold;
            main.color=Paper;
            main.rectTransform.anchoredPosition=page==1?new Vector2(105,-12):new Vector2(0,page==0?42:-10);
            main.rectTransform.sizeDelta=page==1?new Vector2(426,170):new Vector2(l2Tuning?322:638,page==0?61:156);
            main.alignment=page==1?TextAlignmentOptions.Left:TextAlignmentOptions.Center;
            main.fontSizeMax=page==0?(l2Tuning?32:40):page==1?29:32;
            main.fontSizeMin=page==1?24:l2Tuning?22:28;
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
                note.text=held?"对准下方亮起的槽口，放入"+Part[i]:
                    (IsVR?"抓取"+Part[i]+"装入槽口，或点中间键召回":"抓取"+Part[i]+"装入槽口，或按中键召回");
                Legend(0,"学原理",Sky);
                Legend(1,held?"已取件":"召回"+Part[i],held?Mint:Gold);
                Legend(2,"操作提示",Sky);
            }
            else if (st.completed || shift.Guided)
            {
                main.text=i==0 ? (shift.Guided ? "电池接入   28 V" : shift.Subject+"   "+shift.Consumption+" W") :
                    i==1 ? "住舱 "+shift.AirLeft+" 格     实验舱 "+shift.AirRight+" 格" : "根区含水率  "+shift.Water+"%";
                main.color=Mint;
                sub.text=i==0 ? (shift.Guided ? "同样的电量，负载越大，续航越短" : $"已暂卸{shift.ShedDeviceName}（释放 {shift.ShedWatts}W）· 太阳翼需 ≥ {shift.MinimumSolarWatts}W") :
                    i==1 ? "微重力下靠风机带走呼出的气体" :
                    shift.Guided ? "根部也需要空气，水过多会缺氧" :
                    shift.EarthMission ? $"P-01 已暂卸补光灯（节电 {shift.LampWatts}W）· 科学相机在线" : "P-01 已暂卸科学相机 · B-03 补光供电中";
                if(st.completed)
                {
                    note.color=Mint;
                    note.text=i==0 ? (shift.Guided ? "供电恢复，留意走廊灯带" : shift.EarthMission ? "复电完成 · 补光暂停，准备穹顶地球摄影" : "复电完成 · 相机卸载，准备 B-03 幼苗观察") :
                        i==1 ? "风机运转，两舱换气平衡" :
                        shift.Guided ? "培养盒已上线，根区供水正常" :
                        shift.FieldRecord ? "已将照片存入本次交班报告" :
                        shift.EarthMission ? "供水正常，补光暂停 · 开穹顶窗拍地球" :
                        (IsVR ? "补光已开启 · 对准幼苗按右手 B 键拍摄" : "补光已开启 · 对准幼苗按 P 或右键拍摄");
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
                    sub.text=shift.Consumption==0?"无负载，风机停转":
                        shift.Consumption>shift.Capacity ? $"超限 {shift.Consumption-shift.Capacity} W · 关补光→拍地球 / 关相机→看幼苗" :
                        $"已卸{shift.ShedDeviceName}（省 {shift.ShedWatts}W）· 续航 {7200/shift.Consumption} 分 → {shift.Subject}";
                    note.text=!shift.Has(OrbitShift.Fan)?"风机必须通电，按左键开启": shift.Consumption>shift.Capacity ?
                        "点击下方开关，暂卸一项科研负载":"开启补光灯或相机";
                    Legend(0,"风机 "+shift.FanWatts+"W",shift.Has(OrbitShift.Fan)?Ice:Muted);
                    Legend(1,"补光 "+shift.LampWatts+"W",shift.Has(OrbitShift.Grow)?Mint:Muted);
                    Legend(2,"相机 "+shift.CameraWatts+"W",shift.Has(OrbitShift.Camera)?Gold:Muted);
                    for (int k=0;k<3;k++) if (!shift.Has(1<<k)) Legend(k,k==0?"风机 关":k==1?"补光 关":"相机 关",Muted);
                }
                else if (i==1)
                {
                    // B1-01/B1-02: hide target grid count & white target line in Full Patrol;
                    // communicate imbalance via dual-cabin CO2 lamps, balance pointer, airflow sound & layered hints.
                    int diff = shift.AirLeft - shift.Demand;
                    main.text=$"住舱 {shift.AirLeft} 格 · 实验 {shift.AirRight} 格";
                    if (co2Row)
                    {
                        Color leftCol = diff < 0 ? (diff <= -2 ? Coral : Gold) : diff == 0 ? Mint : Ice;
                        Color rightCol = diff > 0 ? (diff >= 2 ? Coral : Gold) : diff == 0 ? Mint : Ice;
                        co2Lamps[0].color = leftCol;
                        co2Lamps[1].color = rightCol;
                        co2Labels[0].text = diff < 0 ? "住舱 CO2 ↑" : diff == 0 ? "住舱 CO2 绿" : "住舱 CO2 稳";
                        co2Labels[1].text = diff > 0 ? "实验 CO2 ↑" : diff == 0 ? "实验 CO2 绿" : "实验 CO2 稳";
                        co2Labels[0].color = diff < 0 ? leftCol : diff == 0 ? Mint : Paper;
                        co2Labels[1].color = diff > 0 ? rightCol : diff == 0 ? Mint : Paper;
                    }
                    if (helpPad)
                    {
                        FlightPanel.Skin(helpPad, shift.L2HelpUsed ? FlightPanel.Blue : FlightPanel.Key, 2.1f);
                        helpLabel.text = shift.L2HelpUsed ? "已求助" : "求助提示";
                        helpLabel.color = shift.L2HelpUsed ? Ice : Paper;
                    }
                    if (shift.L2HelpUsed)
                    {
                        sub.text = diff < 0 ? "指引：住舱 CO2 偏高，按左键给住舱 +1 格" :
                            diff > 0 ? "指引：实验舱 CO2 偏高，按右键给实验舱 +1 格" :
                            "指引：两舱 CO2 灯已转绿，按中键试吹确认";
                    }
                    else if (shift.L2Mistakes > 0 && shift.TestComplete && !shift.Ventilated)
                    {
                        sub.text = diff < 0 ? "试吹异常：住舱换气偏弱，呼出 CO2 积聚" : "试吹异常：实验舱换气偏弱，呼出 CO2 积聚";
                    }
                    else
                    {
                        sub.text = diff == 0 ? "两舱 CO2 灯同绿、风压指针居中，可试吹确认" : "观察两侧 CO2 灯色与下方风压平衡指针";
                    }
                    note.text=shift.Testing ? "试吹中，监听气流并观察风压指针" :
                        shift.TestComplete ? shift.WhyBlocked(i) : "左右键调配风量，中键试吹验证";
                    Legend(0,"给住舱 +1",Ice);
                    Legend(1,shift.Testing?"试吹中":"试吹",ready?Mint:Paper);
                    Legend(2,"给实验舱 +1",Gold);
                }
                else
                {
                    main.text=$"含水 {shift.Water}%    目标 {shift.Low}–{shift.High}%";
                    string powerNote = shift.Guided ? "" : shift.EarthMission ? "（补光已暂卸）" : "（补光供电中）";
                    sub.text=shift.Water>shift.High?$"孔隙被水填满，根部缺氧{powerNote}":$"吸水芯供水{powerNote}   空气孔隙 {100-shift.Water}%";
                    note.text=shift.Pumping?"按中键停泵，左右键微调":shift.Water>shift.High?"按左键回吸，降到绿色范围":"按中键开泵，在绿色范围内停泵";
                    Legend(0,"回吸 5%",Sky);
                    Legend(1,shift.Pumping?"停泵":"开泵",shift.Pumping?Gold:Ice);
                    Legend(2,"点滴 5%",Ice);
                }
                if (ready)
                {
                    mode.text="手动维修";
                    note.text=i==0?"上推手柄合闸 · 红钮自动辅助合闸":(i==1?"顺时针旋紧锁环":"向右推入插头")+"，或按红钮辅助";
                    // Replace stale tuning keys so bottom row never contradicts the manual repair screen
                    Legend(0,"学原理",Sky);
                    bool locked = Service && Service.Locked;
                    Legend(1,locked?"已锁防回弹":"拖动锁定",locked?Mint:Gold);
                    Legend(2,"操作提示",Sky);
                }
            }
            if (!held && noticeUntil>Time.time)
            {
                note.text=notice;
                note.color=notice.Contains("已送到") || notice.Contains("已在手中") ? Mint : Coral;
            }
        }
    }
}
