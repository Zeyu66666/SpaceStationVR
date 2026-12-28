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
            card=Rect(root,"FlightManual",0,0,486,556);
            FlightPanel.OpticalFrame(card,"Casing",0,0,486,556,Ice,0.955f,true,14f);
            FlightPanel.Icon(card,FlightPanel.Symbol.Manual,-196,232,32,Ice);
            heading=Text(card,"Mode","",-22,232,276,46,28,Paper);
            heading.fontStyle=FontStyles.Bold;
            Text(card,"Help","H   收起",166,232,110,36,20,Ice,TextAlignmentOptions.Right);
            Box(card,"Ruling",0,196,432,1.4f,new Color(Ice.r,Ice.g,Ice.b,0.34f));
            for(int i=0;i<key.Length;i++)
            {
                float top=164-i*42;
                var pill=Box(card,"Key",-148,top,126,32,Hex(0x0B1E30,0.97f));
                Box(pill.transform,"PillBorder",0,-15.5f,126,1.2f,new Color(Ice.r,Ice.g,Ice.b,0.48f));
                key[i]=Text(card,"KeyName","",-148,top,118,32,20,Ice,TextAlignmentOptions.Center);
                key[i].fontStyle=FontStyles.Bold;
                action[i]=Text(card,"Action","",68,top,276,34,21,Paper);
            }
            cross=Rect(root,"Reticle",0,0,30,30);
            ring=FlightPanel.Icon(cross,FlightPanel.Symbol.Aim,0,0,28,Paper);
            dot=Box(cross,"Dot",0,0,3,3,Paper);
            reach=Rect(root,"Reach",0,-103,332,48);
            FlightPanel.OpticalFrame(reach,"Glass",0,0,332,48,Gold,0.88f,true,9f);
            FlightPanel.Icon(reach,FlightPanel.Symbol.Aim,-134,0,26,Gold);
            Text(reach,"Distance","距离过远，请靠近操作",16,0,256,40,21,Paper,TextAlignmentOptions.Center);
            FlightPanel.MakeVisorOverlay(root, 60, true);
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
            heading.text=outside?"舱外核心 10 键":helmet?"气闸整备":zero?"舱内核心 10 键":"舱内漫游";
            Row(0,"W A S D","沿视线移动（舱外低速微调）");
            Row(1,"E  /  Q","上浮  /  下潜");
            Row(2,"右键 / Tab","环视  /  切换自由视角");
            Row(3,"左键（主）",held?"对准插槽装入部件":outside?"扶手、设备、08 杆点面板停靠":"抓取、装槽、扶手、操作设备");
            Row(4,"空格  /  C",outside?"松手借力  /  制动悬停":"蹬壁弹射  /  制动悬停");
            if(outside)
            {
                Row(5,"V","抬腕总控（氮气/滤光/收绳/返舱）");
                Row(6,"N  /  Esc","任务导航  /  逐层返回与暂停");
                Row(7,"辅助：J / G","冷气喷气（有限氮气）/ 滤光镜");
                Row(8,"辅助：B / T","安全绳回卷  /  请求返舱");
                Row(9,"辅助：R/K/F","巡游 / 装置讲解 / 08 停靠兼容");
            }
            else
            {
                Row(5,"V",helmet?"抬腕面板（滤光/脱服）":"切换微重力借力 / 自由漫游");
                Row(6,"N  /  P","任务导航  /  开启观测取景");
                Row(7,"Esc","逐层关闭弹窗  /  暂停菜单");
                Row(8,"辅助：X / H","轻放手中部件  /  开关速查");
                Row(9,"辅助：1–4","气闸穿服/戴盔/泄压/出舱（均可点）");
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