using SpaceStationVR.EVA;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;
using Symbol=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    // Sleek Aerospace Optical Visor readouts: frameless precision telemetry in VR safe zone.
    internal sealed class FlightVisor
    {
        readonly TMP_Text oxygenText, pressureText, pulse, environment, quantity, amount, nitrogenValue, filter;
        readonly Image emblem, bar, nitrogenIcon, nitrogenBar;
        readonly TMP_Text alert;
        readonly Image[] units=new Image[12];
        readonly Transform rootCanvas;

        static Image PrepareOpticalCard(TMP_Text text, Color accent, string microTag)
        {
            var rect=(RectTransform)text.transform.parent;
            rect.sizeDelta=new Vector2(272,146);
            // High-contrast deep obsidian-navy fill so text stays crisp over sunlit white hull & clouds in Linear/ACES
            var oldBg=rect.GetComponent<Image>();
            if(oldBg)
            {
                oldBg.sprite=null;
                oldBg.type=Image.Type.Simple;
                oldBg.color=new Color(0.018f,0.042f,0.076f,0.935f);
                oldBg.raycastTarget=false;
            }
            var frame=FlightPanel.OpticalFrame(rect,"OpticalTrim",0,0,272,146,accent,0f,true,11f);
            frame.color=Color.clear;
            frame.transform.SetAsFirstSibling();

            // Comfortable 10px internal padding clear of top-left corner brackets
            var tag=Text(rect,"MicroTag",microTag,4,53,236,18,13,new Color(0.76f,0.92f,1.0f,0.96f),TextAlignmentOptions.Left);
            tag.characterSpacing=5;
            Box(rect,"HeaderRule",2,41,240,1.2f,new Color(accent.r,accent.g,accent.b,0.28f));

            text.rectTransform.sizeDelta=new Vector2(118,26);
            text.rectTransform.anchoredPosition=new Vector2(61,23);
            text.alignment=TextAlignmentOptions.Right;
            text.font=DawnFonts.Get();
            text.enableWordWrapping=false;
            text.enableAutoSizing=false;
            text.fontSize=21;
            text.fontStyle=FontStyles.Bold;
            text.color=Paper;
            return oldBg;
        }

        static TMP_Text Name(Transform parent, Symbol icon, string caption, float y, Color accent)
        {
            FlightPanel.Icon(parent,icon,-103,y,20,accent);
            return Text(parent,"Channel",caption,-47,y,74,24,17,Hex(0xB4D4E6));
        }

        static TMP_Text Number(Transform parent,string value,float y)
        {
            var t=Text(parent,"Value",value,61,y,118,26,20,Paper,TextAlignmentOptions.Right);
            t.fontStyle=FontStyles.Bold;
            return t;
        }

        public FlightVisor(TMP_Text left,TMP_Text right,TMP_Text warning)
        {
            PrepareOpticalCard(left,Ice,"LIFE  //  生命保障");
            PrepareOpticalCard(right,Ice,"EVA   //  环境状态");
            Transform suit=left.transform.parent, eva=right.transform.parent;
            rootCanvas=suit.parent;

            oxygenText=left;
            Name(suit,Symbol.Wind,"氧量",23,Ice);
            oxygenText.text="99.6 %";
            oxygenText.color=Ice;
            Name(suit,Symbol.Suit,"服内压",-4,Ice);
            pressureText=Number(suit,"40.4 kPa",-4);
            Name(suit,Symbol.Heart,"心率",-31,Coral);
            pulse=Number(suit,"72 bpm",-31);
            for(int i=0;i<units.Length;i++)
                units[i]=Box(suit,"Oxygen",-106f+i*19.3f,-56,15.5f,3.4f,Ice);

            environment=right;
            environment.rectTransform.anchoredPosition=new Vector2(61,24);
            Name(eva,Symbol.Orbit,"环境",24,Ice);
            emblem=FlightPanel.Icon(eva,Symbol.Reel,-103,0,20,Ice);
            quantity=Text(eva,"Channel","安全绳",-47,0,74,24,17,Hex(0xB4D4E6));
            amount=Number(eva,"",0);
            Box(eva,"Range",0,-14,232,3.0f,new Color(Sky.r,Sky.g,Sky.b,0.22f));
            bar=Box(eva,"Level",0,-14,232,3.0f,Ice);
            bar.rectTransform.pivot=new Vector2(0,.5f);
            bar.rectTransform.anchoredPosition=new Vector2(-116,-14);

            nitrogenIcon=FlightPanel.Icon(eva,Symbol.Jet,-103,-29,20,Ice);
            Text(eva,"N2Channel","氮气",-47,-29,74,24,17,Hex(0xB4D4E6));
            nitrogenValue=Number(eva,"100 %",-29);
            Box(eva,"N2Range",0,-43,232,3.4f,new Color(Sky.r,Sky.g,Sky.b,0.22f));
            nitrogenBar=Box(eva,"N2Level",0,-43,232,3.4f,Ice);
            nitrogenBar.rectTransform.pivot=new Vector2(0,.5f);
            nitrogenBar.rectTransform.anchoredPosition=new Vector2(-116,-43);

            Name(eva,Symbol.Sun,"滤光镜",-58,Gold);
            filter=Number(eva,"",-58);
            filter.fontSize=19;

            alert=warning;
            if(alert)
            {
                var slot=(RectTransform)alert.transform.parent;
                slot.sizeDelta=new Vector2(464,52);
                var bg=slot.GetComponent<Image>();
                if(bg)
                {
                    bg.sprite=null;
                    bg.type=Image.Type.Simple;
                    bg.color=new Color(0.14f,0.025f,0.035f,0.92f);
                    bg.raycastTarget=false;
                }
                var trim=FlightPanel.OpticalFrame(slot,"AlertTrim",0,0,464,52,Coral,0f,true,10f);
                trim.color=Color.clear;
                trim.transform.SetAsFirstSibling();
                FlightPanel.Icon(slot,Symbol.Reel,-198,0,26,Coral);
                alert.font=DawnFonts.Get();
                alert.rectTransform.anchoredPosition=new Vector2(18,0);
                alert.rectTransform.sizeDelta=new Vector2(382,42);
                alert.enableAutoSizing=true;
                alert.enableWordWrapping=false;
                alert.fontSizeMin=17;
                alert.fontSizeMax=21;
                alert.fontStyle=FontStyles.Bold;
                alert.alignment=TextAlignmentOptions.Center;
            }

            // Make entire helmet HUD stereo-safe ZTest Always overlay so hands/rails never clip it
            FlightPanel.MakeVisorOverlay(rootCanvas, 50, true);
        }

        public void Read(bool outside, EVASafetyTether tether, float kpa, bool visor, int bpm)
            => Read(outside, tether, kpa, visor, bpm, 99.6f, 40.4f, 100f);

        public void Read(bool outside, EVASafetyTether tether, float kpa, bool visor, int bpm, float oxygenPct, float suitKpa)
            => Read(outside, tether, kpa, visor, bpm, oxygenPct, suitKpa, 100f);

        public void Read(bool outside, EVASafetyTether tether, float kpa, bool visor, int bpm, float oxygenPct, float suitKpa, float nitrogenPct)
        {
            float o2=Mathf.Clamp(oxygenPct,10f,100f);
            if(oxygenText)
            {
                oxygenText.text=$"{o2:F1} %";
                oxygenText.color=o2<35f?Gold:Ice;
            }
            if(pressureText) pressureText.text=$"{suitKpa:F1} kPa";
            int lit=Mathf.Clamp(Mathf.CeilToInt((o2/100f)*units.Length),1,units.Length);
            Color unitOn=o2<35f?Gold:Ice;
            Color unitOff=new Color(Sky.r,Sky.g,Sky.b,0.16f);
            for(int i=0;i<units.Length;i++)
                if(units[i]) units[i].color=i<lit?unitOn:unitOff;

            pulse.text=bpm+" bpm";
            pulse.color=bpm>=104?Coral:bpm>=94?Gold:Paper;
            environment.text=outside?"舱外真空":kpa<=.05f?"气闸真空":kpa<101.25f?"变压中":"舱内空气";
            environment.color=outside?Ice:kpa<101.25f?Gold:Paper;
            bool line=outside && tether;
            quantity.text=line?"安全绳":"气闸压";
            amount.text=line?$"{tether.CurrentDistance:F1} m":$"{kpa:F1} kPa";
            var icon=FlightPanel.Cell(32+(int)(line?Symbol.Reel:Symbol.Exit));
            if(emblem.sprite!=icon) emblem.sprite=icon;
            var signal=line && tether.IsWarning ? (tether.IsClamped?Coral:Gold) : Ice;
            if(emblem.color!=signal) amount.color=emblem.color=bar.color=signal;
            float ratio=line?tether.CurrentDistance/Mathf.Max(.01f,tether.MaxTetherLength):kpa/101.3f;
            bar.rectTransform.sizeDelta=new Vector2(Mathf.Clamp01(ratio)*232,3.0f);

            float n2=Mathf.Clamp(nitrogenPct,0f,100f);
            Color n2Col=n2<=0.01f?Coral:n2<=25f?Gold:Ice;
            if(nitrogenValue)
            {
                nitrogenValue.text=n2<=0.01f?"耗尽":$"{Mathf.RoundToInt(n2)} %";
                nitrogenValue.color=n2Col;
            }
            if(nitrogenIcon) nitrogenIcon.color=n2Col;
            if(nitrogenBar)
            {
                nitrogenBar.color=n2Col;
                nitrogenBar.rectTransform.sizeDelta=new Vector2(Mathf.Clamp01(n2/100f)*232,3.4f);
            }

            filter.text=visor?"已开启":"待机";
            filter.color=visor?Gold:Hex(0xC8E2F0);
        }
    }
}