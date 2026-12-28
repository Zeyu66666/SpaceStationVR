using SpaceStationVR.EVA;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // Read-only visor strip. No selectable graphics or additional raycasters.
    internal sealed class OrbitFieldNotes
    {
        readonly Canvas canvas;
        readonly TMP_Text title, principle, example;
        readonly Image icon;
        readonly OrbitPlot chart;
        readonly TMP_Text caption;
        readonly RectTransform angleAxis;
        readonly Transform plot;
        float dwell, pushUntil;
        public void Push(){pushUntil=Time.time+3.4f;}
        public void Reset(){Hide();pushUntil=0;muted=false;}
        readonly Camera camera;
        readonly bool xr;
        bool muted, vrToggleWasDown;
        int state=-1;
        public int Device {get;private set;}

        public OrbitFieldNotes(Camera view,bool headset)
        {
            camera=view;
            xr=headset;
            var head=camera.transform;
            canvas=DawnFonts.WorldCanvas(head,head.position,head.rotation,1100,118);
            canvas.name="Orbit_FieldNotes";
            var root=canvas.transform;
            root.localRotation=Quaternion.identity;
            FlightPanel.OpticalFrame(root,"Glass",0,0,1100,118,Ice,0.88f,true,12f);
            icon=FlightPanel.Icon(root,FlightPanel.Symbol.Joint,-506,0,38,Ice);
            title=Text(root,"Device","",-402,16,154,34,25,Ice,TextAlignmentOptions.Center);
            title.fontStyle=FontStyles.Bold;
            Text(root,"Toggle",xr?"B  开关讲解":"K  开关讲解",-402,-18,158,28,18,Hex(0xB8DCEB),TextAlignmentOptions.Center);
            Box(root,"Separator",-310,0,1.4f,80,new Color(Ice.r,Ice.g,Ice.b,0.28f));
            principle=Text(root,"Principle","",-26,18,536,52,23,Paper);
            example=Text(root,"Reading","",-26,-23,536,42,21,Gold);
            principle.enableWordWrapping=true;
            example.enableWordWrapping=true;
            plot=Rect(root,"Experiment",392,0,286,98);
            Box(plot,"Ground",0,0,284,96,new Color(0.03f,0.07f,0.12f,0.88f));
            Box(plot,"PlotRuleT",0,48,284,1.2f,new Color(Ice.r,Ice.g,Ice.b,0.22f));
            Box(plot,"PlotRuleB",0,-48,284,1.2f,new Color(Ice.r,Ice.g,Ice.b,0.22f));
            chart=Rect(plot,"Graph",0,10,264,66).gameObject.AddComponent<OrbitPlot>();
            chart.raycastTarget=false;
            caption=Text(plot,"Axis","<color=#6BE6F7>展开</color>    <color=#F7B955>收拢</color>    时间 →",0,-34,274,24,16,Sky,TextAlignmentOptions.Center);
            angleAxis=Rect(plot,"AngleAxis",0,-35,284,24);
            for(int deg=-90;deg<=90;deg+=90)
                Text(angleAxis,"Tick"+deg,deg<0?"−90°":deg>0?"+90°":"0°",
                    OrbitPlot.AngleX(deg),0,50,23,17,Sky,TextAlignmentOptions.Center);
            FlightPanel.MakeVisorOverlay(root, 46, true);
            Hide();
        }

        public void Dispose(){ if(canvas) Object.Destroy(canvas.gameObject); }
        public void Hide()
        {
            // During shutdown the camera hierarchy can be destroyed before the recorder.
            if(canvas && canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
            Device=0;dwell=0;
        }

        bool Facing(Transform target,int id)
        {
            if(!target || !target.gameObject.activeInHierarchy) return false;
            var delta=target.position-camera.transform.position;
            return delta.sqrMagnitude<(Device==id?4f:3.24f) &&
                Vector3.Dot(camera.transform.forward,delta.normalized)>(Device==id?.69f:.80f);
        }

        public void Show(EVAStage4Controller station,OrbitShift shift,bool wrist,EVASafetyTether tether,EVASpaceLocomotion motor)
        {
            var kb=UnityEngine.InputSystem.Keyboard.current;
            bool toggle = !xr && kb!=null && kb.kKey.wasPressedThisFrame;
            if (xr)
            {
                // Left secondary (Y) is EVA brake; use Right secondary (B), which is unused outside.
                var rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
                bool bDown = rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool bVal) && bVal;
                if (bDown && !vrToggleWasDown) toggle = true;
                vrToggleWasDown = bDown;
            }
            if(toggle)
            {
                muted=!muted;
                if(muted && FlightControlVoice.Instance && FlightControlVoice.Instance.CurrentId.StartsWith("lab_"))
                    FlightControlVoice.CancelCurrentIf(FlightControlVoice.Instance.CurrentId);
            }
            if(muted){Hide();return;}
            int id=wrist?4:(Facing(station.ArmLocked?station.ArmTourControl:station.ArmDockControl,1) ||
                station.ArmLocked && station.Freight && Facing(station.Freight.Console,1))?1:
                Facing(station.SolarGroupTransform,2)?2:Facing(station.ThermalControl,3)?3:0;
            if(id==0 && tether && motor && (Time.time<pushUntil || tether.IsClamped)) id=5;
            if(id==0){Hide();return;}

            // Stereo-safe VR convergence depth (1.22m) and clean lower safe-zone placement
            float depth=xr?1.22f:.27f;
            float height=xr?1.18f:2*depth*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            canvas.transform.localPosition=new Vector3(0,height*(xr?-.29f:-.415f),depth);
            canvas.transform.localScale=Vector3.one*(height/1000f)*Mathf.Min(1,camera.aspect*.78f);
            var drive=station.ArrayDrive;
            int sunAngle=drive?Mathf.RoundToInt(drive.WingAngle):shift.SolarAngle;
            int measured=drive?drive.Reading:shift.SolarWatts;
            int value=id==5?Mathf.RoundToInt(motor.CurrentVelocity.magnitude*100)+200*Mathf.RoundToInt(tether.CurrentDistance*10)+(tether.IsClamped?1<<20:0):
                id==4?0:id==1?(station.Freight && station.Freight.Delivered?(station.Freight.Busy?3:4):station.Freight && station.Freight.Busy?2:station.ArmLocked?1:0):id==2?sunAngle*256+measured:
                Mathf.RoundToInt(shift.ApparatusTemperature)*64+(shift.HeatMeasured?2:0)+(shift.LouversOpen?1:0)+(shift.ThermalWrongTrial?4:0)+(shift.ThermalMistakes>0?8:0)+(shift.ThermalHelpUsed?16:0)+(shift.HeatTrial?32:0);
            if(Device!=id) dwell=0;
            if(dwell<.28f)
            {
                dwell+=Time.deltaTime;
                if(dwell>=.28f) FlightControlVoice.Teach(id==1?"lab_arm":id==2?"lab_solar":id==3?"lab_heat":id==4?"lab_suit":"lab_tether");
            }
            if(id==3 && shift.HeatTrial) chart.Read(id,shift);
            if(Device==id && state==value) return;
            bool changed=Device!=id;
            bool graph=id==2 || id==3;
            plot.gameObject.SetActive(graph);
            principle.rectTransform.anchoredPosition=new Vector2(graph?-26:104,18);
            example.rectTransform.anchoredPosition=new Vector2(graph?-26:104,-23);
            principle.rectTransform.sizeDelta=new Vector2(graph?536:802,52);
            example.rectTransform.sizeDelta=new Vector2(graph?536:802,42);
            if(graph)
            {
                chart.Read(id,shift,drive);
                if(changed)
                {
                    caption.gameObject.SetActive(id==3);
                    angleAxis.gameObject.SetActive(id==2);
                }
            }
            Device=id; state=value;
            canvas.gameObject.SetActive(true);
            if(changed) FlightPanel.MakeVisorOverlay(canvas.transform, 46, true);
            var symbol=id==1?FlightPanel.Symbol.Joint:id==2?FlightPanel.Symbol.Sun:id==3?FlightPanel.Symbol.Heat:id==4?FlightPanel.Symbol.Suit:FlightPanel.Symbol.Reel;
            icon.sprite=FlightPanel.Cell(32+(int)symbol);
            if(id==4)
            {
                title.text="航天服";
                principle.text="供氧维持呼吸，压力层保持内压，冷却回路带走体热。";
                example.text="对照头盔左上方的氧量、服内压和心率读数。";
            }
            else if(id==5)
            {
                title.text="安全绳";
                principle.text=tether.IsClamped?"绳已绷紧，向外运动受限，仍能沿切线移动。":
                    OrbitMenu.InertialEVA?"松手后保持惯性，反向制动能改变动量。":"辅助制动正在减速。真空本身不会产生空气阻力。";
                example.text=$"速度 {motor.CurrentVelocity.magnitude:F2} m/s     已放绳 {tether.CurrentDistance:F1} / {tether.MaxTetherLength:F0} m";
            }
            else if(id==1)
            {
                title.text="机械臂";
                principle.text="机械臂能把航天员送到舱外维修点。";
                example.text=value==4?"货箱已锁止，机械臂已归位。可登乘或继续巡检。":
                    value==3?"货箱已锁止，机械臂回程中。请等机械臂归位。":
                    value==2?"调肩、肘使两组角度对齐，光束由黄转绿后自动送入。":
                    station.ArmLocked?"选做货运。转向侧挂控制盒，按「夹取」提起黄箱。":"推设备时人也会后退，脚限位器能提供支撑。";
            }
            else if(id==2)
            {
                title.text="太阳翼";
                principle.text="偏角越接近 0°，功率越高。白线含回充预留。";
                example.SetText("偏角 {0}°    输出 {1} W    目标 {2} W",sunAngle,measured,shift.MinimumSolarWatts);
            }
            else
            {
                title.text="散热百叶";
                bool showCurves=shift.Guided || shift.ThermalHelpUsed || shift.ThermalMistakes>0 || shift.HeatMeasured;
                principle.text=showCurves?"真空靠红外辐射散热。虚线为预测，绿带为安全温区。":"真空靠红外辐射散热。观察当前温度、绿带与百叶开合状态。";
                if(shift.ThermalWrongTrial)
                {
                    example.SetText("温度继续偏离安全区    {0} °C  →  {1} °C    请立即反向调整",
                        Mathf.RoundToInt(shift.HeatOrigin),Mathf.RoundToInt(shift.ApparatusTemperature));
                }
                else if(shift.HeatMeasured || shift.HeatTrial)
                {
                    example.SetText(shift.LouversOpen?"展开后辐射散热增强    {0} °C  →  {1} °C":"收拢后热量流失减慢    {0} °C  →  {1} °C",
                        Mathf.RoundToInt(shift.HeatOrigin),Mathf.RoundToInt(shift.ApparatusTemperature));
                }
                else if(shift.Guided || shift.ThermalHelpUsed)
                {
                    string tip=shift.ApparatusTemperature>26?"按「展开」增大辐射散热":"按「收拢」减少热量流失";
                    example.text=$"当前 {Mathf.RoundToInt(shift.ApparatusTemperature)} °C · 指引：{tip}。";
                }
                else if(shift.ThermalMistakes>0)
                {
                    string why=shift.ApparatusTemperature>26?"收拢会减少散热导致升温":"展开会加快散热导致降温";
                    example.text=$"当前 {Mathf.RoundToInt(shift.ApparatusTemperature)} °C · {why}。";
                }
                else
                {
                    string stateText=shift.LouversOpen?"百叶展开":"百叶收拢";
                    string trendText=shift.ApparatusTemperature>26?"高于安全区 ↑":"低于安全区 ↓";
                    example.text=$"当前 {Mathf.RoundToInt(shift.ApparatusTemperature)} °C（{trendText}）· {stateText} · 目标 16–26 °C";
                }
            }
        }
    }
}
