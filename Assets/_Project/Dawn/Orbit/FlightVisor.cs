using SpaceStationVR.EVA;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;
using Symbol=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    // Head-fixed readouts share the original helmet canvas and its visibility rules.
    // Three aligned lines leave the area between them free for transmissions.
    internal sealed class FlightVisor
    {
        readonly TMP_Text pulse, environment, quantity, amount, filter;
        readonly Image emblem, bar;
        readonly TMP_Text alert;
        readonly Image[] units=new Image[12];

        static void Prepare(TMP_Text text)
        {
            var rect=(RectTransform)text.transform.parent;
            rect.sizeDelta=new Vector2(267,129);
            var bg=rect.GetComponent<Image>();
            FlightPanel.Skin(bg,FlightPanel.Glass,2f);
            bg.raycastTarget=false;
            bg.color=new Color(1,1,1,.97f);
            text.rectTransform.sizeDelta=new Vector2(122,32);
            text.rectTransform.anchoredPosition=new Vector2(51,32);
            text.alignment=TextAlignmentOptions.Right;
            text.font=DawnFonts.Get();
            text.enableWordWrapping=false;
            text.enableAutoSizing=false;
            text.fontSize=24;
            text.color=Paper;
        }

        static TMP_Text Name(Transform parent, Symbol icon, string caption, float y, Color accent)
        {
            FlightPanel.Icon(parent,icon,-100,y,27,accent);
            return Text(parent,"Channel",caption,-44,y,76,33,20,Sky);
        }

        static TMP_Text Number(Transform parent,string value,float y) =>
            Text(parent,"Value",value,51,y,122,32,23,Paper,TextAlignmentOptions.Right);

        public FlightVisor(TMP_Text left,TMP_Text right,TMP_Text warning)
        {
            Prepare(left);
            Prepare(right);
            Transform suit=left.transform.parent, eva=right.transform.parent;
            Name(suit,Symbol.Wind,"氧量",32,Ice);
            left.text="100 %";
            left.color=Ice;
            Name(suit,Symbol.Suit,"服内压",1,Ice);
            Number(suit,"40.0 kPa",1);
            Name(suit,Symbol.Heart,"心率",-30,Coral);
            pulse=Number(suit,"76 bpm",-30);
            for(int i=0;i<units.Length;i++)
                units[i]=Box(suit,"Oxygen",-104.5f+i*19,-51,16,4,Ice);

            environment=right;
            Name(eva,Symbol.Orbit,"环境",32,Ice);
            emblem=FlightPanel.Icon(eva,Symbol.Reel,-100,1,27,Ice);
            quantity=Text(eva,"Channel","安全绳",-44,1,76,33,20,Sky);
            amount=Number(eva,"",1);
            Name(eva,Symbol.Sun,"滤光镜",-30,Gold);
            filter=Number(eva,"",-30);
            Box(eva,"Range",0,-51,224,4,Tile);
            bar=Box(eva,"Level",0,-51,224,4,Ice);
            bar.rectTransform.pivot=new Vector2(0,.5f);
            bar.rectTransform.anchoredPosition=new Vector2(-112,-51);
            alert=warning;
            if(!alert) return;
            var slot=(RectTransform)alert.transform.parent;
            slot.sizeDelta=new Vector2(464,66);
            var bg=FlightPanel.Skin(slot.GetComponent<Image>(),FlightPanel.Glass,2.2f);
            bg.color=Color.white;
            bg.raycastTarget=false;
            FlightPanel.Icon(slot,Symbol.Reel,-192,0,33,Coral);
            alert.font=DawnFonts.Get();
            alert.rectTransform.anchoredPosition=new Vector2(24,0);
            alert.rectTransform.sizeDelta=new Vector2(374,56);
            alert.enableAutoSizing=true;
            alert.enableWordWrapping=false;
            alert.fontSizeMin=18;
            alert.fontSizeMax=23;
            alert.alignment=TextAlignmentOptions.Center;
        }

        public void Read(bool outside, EVASafetyTether tether, float kpa, bool visor, int bpm)
        {
            pulse.text=bpm+" bpm";
            environment.text=outside?"舱外真空":kpa<=.05f?"气闸真空":kpa<101.25f?"变压中":"舱内空气";
            bool line=outside && tether;
            quantity.text=line?"安全绳":"气闸";
            amount.text=line?$"{tether.CurrentDistance:F1} m":$"{kpa:F1} kPa";
            var icon=FlightPanel.Cell(32+(int)(line?Symbol.Reel:Symbol.Exit));
            if(emblem.sprite!=icon) emblem.sprite=icon;
            var signal=line && tether.IsWarning ? Gold:Ice;
            if(emblem.color!=signal) amount.color=emblem.color=bar.color=signal;
            float ratio=line?tether.CurrentDistance/Mathf.Max(.01f,tether.MaxTetherLength):kpa/101.3f;
            bar.rectTransform.sizeDelta=new Vector2(Mathf.Clamp01(ratio)*224,4);
            filter.text=visor?"已开启":"已关闭";
            filter.color=visor?Gold:Paper;
        }
    }
}