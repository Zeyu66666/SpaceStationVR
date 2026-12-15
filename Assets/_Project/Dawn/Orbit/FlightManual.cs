using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // Compact desktop reference. The card never installs a raycaster or a collider.
    internal sealed class FlightManual
    {
        readonly RectTransform root, card, cross, reach;
        readonly Image dot, ring;
        readonly TMP_Text heading;
        readonly TMP_Text[] key = new TMP_Text[10], action = new TMP_Text[10];
        int mode = -1;
        float until;
        readonly Camera eye;

        public FlightManual(Camera camera)
        {
            eye=camera;
            var head=camera.transform;
            var c=DawnFonts.WorldCanvas(head,head.position,head.rotation,1600,900);
            c.name="Orbit_Desktop";
            c.sortingOrder=60;
            root=(RectTransform)c.transform;
            root.localPosition=Vector3.forward*.21f;
            root.localRotation=Quaternion.identity;
            card=Rect(root,"FlightManual",0,0,510,586);
            FlightPanel.Panel(card,"Casing",0,0,510,586,FlightPanel.LargeCase,2.2f);
            FlightPanel.Icon(card,FlightPanel.Symbol.Manual,-197,234,42,Ice);
            heading=Text(card,"Mode","",-20,234,287,53,32,Paper);
            Text(card,"Help","H   收起",169,234,115,42,23,Sky,TextAlignmentOptions.Right);
            Box(card,"Ruling",0,192,439,2,Tile);
            for(int i=0;i<key.Length;i++)
            {
                float top=160-i*44;
                FlightPanel.Panel(card,"Key", -154,top,128,38,FlightPanel.Lens,3f).color=Hex(0x345169);
                key[i]=Text(card,"KeyName","",-154,top,118,37,22,Paper,TextAlignmentOptions.Center);
                action[i]=Text(card,"Action","",69,top,280,38,23,Paper);
            }
            cross=Rect(root,"Reticle",0,0,30,30);
            ring=FlightPanel.Icon(cross,FlightPanel.Symbol.Aim,0,0,30,Paper);
            dot=Box(cross,"Dot",0,0,3,3,Paper);
            reach=Rect(root,"Reach",0,-103,348,60);
            FlightPanel.Panel(reach,"Glass",0,0,348,60,FlightPanel.Glass,2.7f);
            FlightPanel.Icon(reach,FlightPanel.Symbol.Aim,-132,0,34,Gold);
            Text(reach,"Distance","距离过远，请靠近操作",20,0,264,48,23,Paper,TextAlignmentOptions.Center);
            Hide();
        }

        public void Dispose() { if(root) Object.Destroy(root.gameObject); }
        public void TooFar() { until=Time.unscaledTime+1.65f; }
        public void Hide() { until=0; if(root) root.gameObject.SetActive(false); }

        void Row(int n,string k,string a)
        {
            key[n].text=k;
            action[n].text=a;
        }

        void Page(bool outside,bool helmet,bool zero,bool held)
        {
            int state=(outside?1:0)+(helmet?2:0)+(zero?4:0)+(held?8:0);
            if(mode==state) return;
            mode=state;
            heading.text=outside?"舱外作业":helmet?"气闸整备":zero?"微重力操作":"舱内漫游";
            Row(0,"右键拖动","环视四周");
            Row(1,"Tab","切换指针与自由视角");
            Row(2,"左键",held?"对准插槽装入部件":outside?"操作设备或抓金色扶手":"抓取、读表、操作设备");
            Row(3,"WASD",outside?"低速微调，背包可加速":zero?"借力改变方向":"前后左右移动");
            Row(4,"E  /  Q",outside?"缓慢上浮  /  下潜":"上浮  /  下潜");
            if(outside)
            {
                Row(5,"V  /  G","抬腕  /  切换滤光镜");
                Row(6,"J / N / K","背包 / 导航 / 装置讲解");
                Row(7,"空格  /  C","松手借力  /  辅助制动");
                Row(8,"F  /  R","08 号杆停靠  /  机械臂巡游");
                Row(9,"B  /  T","收回系绳  /  请求返舱");
            }
            else
            {
                Row(5,zero?"空格  /  C":"C",zero?"蹬壁  /  制动":"停止滑行");
                Row(6,helmet?"V  /  G":"V",helmet?"抬腕  /  切换滤光镜":"切换微重力与漫游");
                Row(7,"X","轻放手中部件");
                Row(8,"N","开关任务导航");
                Row(9,"P","进入或退出取景");
            }
        }

        public void Draw(bool help,bool locked,bool interactive,bool outside,bool helmet,bool zero,bool held)
        {
            bool warning=Time.unscaledTime<until;
            bool show=help||locked||warning;
            if(root.gameObject.activeSelf!=show) root.gameObject.SetActive(show);
            if(!show) return;
            float unit=Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f)*.42f/900f;
            root.localScale=Vector3.one*unit;
            card.gameObject.SetActive(help);
            if(help)
            {
                card.anchoredPosition=new Vector2(Mathf.Min(0,282-450*eye.aspect),9);
                Page(outside,helmet,zero,held);
            }
            reach.gameObject.SetActive(warning);
            cross.gameObject.SetActive(locked);
            if(!locked) return;
            ring.color=interactive?Ice:Hex(0xDBE8EF,.68f);
            ring.rectTransform.sizeDelta=Vector2.one*(interactive?29:21);
            dot.color=interactive?Gold:Paper;
        }
    }
}