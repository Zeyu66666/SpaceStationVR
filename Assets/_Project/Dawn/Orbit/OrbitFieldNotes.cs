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
        readonly Camera camera;
        readonly bool xr;
        bool muted;
        int state=-1;
        public int Device {get;private set;}

        public OrbitFieldNotes(Camera view,bool headset)
        {
            camera=view;
            xr=headset;
            var head=camera.transform;
            canvas=DawnFonts.WorldCanvas(head,head.position,head.rotation,1120,116);
            canvas.name="Orbit_FieldNotes";
            var root=canvas.transform;
            root.localRotation=Quaternion.identity;
            FlightPanel.Panel(root,"Glass",0,0,1120,116,FlightPanel.Glass,2.2f);
            icon=FlightPanel.Icon(root,FlightPanel.Symbol.Joint,-495,0,55,Ice);
            title=Text(root,"Device","",-366,19,174,42,30,Ice,TextAlignmentOptions.Center);
            Text(root,"Toggle",xr?"舱外课堂":"K  开关讲解",-366,-21,174,36,22,Sky,TextAlignmentOptions.Center);
            Box(root,"Separator",-255,0,2,68,Muted);
            principle=Text(root,"Principle","",145,21,737,45,30,Paper);
            example=Text(root,"Reading","",145,-22,737,40,27,Gold);
            Hide();
        }

        public void Dispose(){ if(canvas) Object.Destroy(canvas.gameObject); }
        public void Hide()
        {
            if(canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
            Device=0;
        }

        bool Facing(Transform target,int id)
        {
            if(!target || !target.gameObject.activeInHierarchy) return false;
            var delta=target.position-camera.transform.position;
            return delta.sqrMagnitude<(Device==id?4f:3.24f) &&
                Vector3.Dot(camera.transform.forward,delta.normalized)>(Device==id?.69f:.80f);
        }

        public void Show(EVAStage4Controller station,OrbitShift shift)
        {
            var kb=UnityEngine.InputSystem.Keyboard.current;
            if(!xr && kb!=null && kb.kKey.wasPressedThisFrame) muted=!muted;
            if(muted){Hide();return;}
            int id=Facing(station.ArmLocked?station.ArmTourControl:station.ArmDockControl,1)?1:
                Facing(station.SolarGroupTransform,2)?2:Facing(station.ThermalControl,3)?3:0;
            if(id==0){Hide();return;}

            // Size against the actual field of view, including settings changes.
            float depth=xr?.92f:.27f;
            float height=xr?.94f:2*depth*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            canvas.transform.localPosition=new Vector3(0,height*(xr?-.31f:-.421f),depth);
            canvas.transform.localScale=Vector3.one*(height/1000f)*Mathf.Min(1,camera.aspect*.84f);
            int value=id==1?(station.ArmLocked?1:0):id==2?shift.SolarAngle:
                Mathf.RoundToInt(shift.ApparatusTemperature)*4+(shift.HeatMeasured?2:0)+(shift.LouversOpen?1:0);
            if(Device==id && state==value) return;
            Device=id; state=value;
            canvas.gameObject.SetActive(true);
            var symbol=id==1?FlightPanel.Symbol.Joint:id==2?FlightPanel.Symbol.Sun:FlightPanel.Symbol.Heat;
            icon.sprite=FlightPanel.Cell(32+(int)symbol);
            if(id==1)
            {
                title.text="机械臂";
                principle.text="机械臂能把航天员送到舱外维修点。";
                example.text=station.ArmLocked?"双脚已固定，双手可以腾出来操作工具。":"推设备时人也会后退，脚限位器能提供支撑。";
            }
            else if(id==2)
            {
                title.text="太阳翼";
                principle.text="太阳翼把光能转成电能。偏角越小，有效受光面积越大。";
                example.text=$"本次模拟   偏角 {Mathf.Abs(shift.SolarAngle)}°   输出 {shift.SolarWatts} W   正对时 {OrbitShift.SolarRating} W";
            }
            else
            {
                title.text="散热百叶";
                principle.text="真空中没有空气对流，散热器靠红外辐射排热。";
                if(shift.HeatMeasured || shift.HeatTrial)
                {
                    string effect=shift.LouversOpen?"展开后散热增加":"收拢后热量流失减慢";
                    example.text=$"{effect}    {shift.InitialTemperature} °C  →  {shift.ApparatusTemperature:F0} °C";
                }
                else
                {
                    string tip=shift.InitialTemperature>26?"展开百叶，露出更多散热面":"收拢百叶，减少热量流失";
                    example.text=$"初始 {shift.InitialTemperature} °C    {tip}。";
                }
            }
        }
    }
}
