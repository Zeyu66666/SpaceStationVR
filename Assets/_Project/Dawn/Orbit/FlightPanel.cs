using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // One atlas is shared by the HMD, machine controls, the handheld and both mission screens.
    internal static class FlightPanel
    {
        public const int Key=0, Active=1, Blue=2, Alloy=3, Well=4, Lens=5,
            Case=6, LargeCase=7, Glass=8, Dot=9, Face=10, Chrome=11;
        public enum Symbol { Orbit, Manual, Aim, Test, Again, Menu, Check, Next, Close, Switch, Sun, Home, Jet, Reel,
            Comms, Camera, Shut, Open, Minus, Plus, Route, Joint, Heart, Lock, Suit, Helmet, Exit, Sprout, Wind, Power, Heat, Flag, Vent, Fill, Droplet, Read, Tip, Fetch, Pump, Terminate, Down, Up, More, Less, Flow, Pause, Film, Compass }
        static Texture2D sheet;
        static readonly Dictionary<int,Sprite> cells = new Dictionary<int,Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { sheet=null; cells.Clear(); }

        public static Sprite Cell(int id)
        {
            if(cells.TryGetValue(id,out var found) && found) return found;
            if(!sheet) sheet=Resources.Load<Texture2D>("Orbit/Instruments");
            if(!sheet) return null;
            int x,y,w,h;
            float border;
            if(id>=32)
            {
                int slot=id-32;
                x=slot%16*128;
                y=512+slot/16*128;
                h=w=128; border=0;
            }
            else if(id<6) { x=id*320; y=0; w=312; h=144; border=36; }
            else { x=(id-6)*336; y=160; w=328; h=304; border=58; }
            var s=Sprite.Create(sheet,new Rect(x,1024-y-h,w,h),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*border);
            s.name="Orbital / "+id;
            return cells[id]=s;
        }

        public static Image Skin(Image image, int style, float density=1.65f)
        {
            image.sprite=Cell(style);
            image.type=Image.Type.Sliced;
            image.pixelsPerUnitMultiplier=density;
            return image;
        }

        public static Image Panel(Transform parent,string name,float x,float y,float w,float h,int style,float density=1.65f)
        {
            return Skin(Box(parent,name,x,y,w,h,Color.white),style,density);
        }

        public static Image Icon(Transform parent,Symbol mark,float x,float y,float side,Color tone)
        {
            var icon=Box(parent,"Symbol_"+mark,x,y,side,side,tone);
            icon.sprite=Cell(32+(int)mark);
            return icon;
        }

        public static void Button(Button b,bool primary)
        {
            var img=b.GetComponent<Image>();
            Skin(img,primary?Active:Key,1.72f);
            img.color=Color.white;
            img.raycastTarget=true;
            b.transition=Selectable.Transition.ColorTint;
            b.targetGraphic=img;
            var tint=b.colors;
            tint.normalColor=Color.white;
            tint.highlightedColor=primary?new Color(1.1f,1.15f,1.23f):new Color(1.28f,1.42f,1.48f);
            tint.selectedColor=Color.white;
            tint.pressedColor=primary?Hex(0xCDBAA1):Hex(0x90C5D8);
            tint.disabledColor=Hex(0x848D97);
            tint.colorMultiplier=1;
            tint.fadeDuration=.085f;
            b.colors=tint;
            var pulse=b.GetComponent<CockpitPress>();
            if(!pulse) pulse=b.gameObject.AddComponent<CockpitPress>();
            pulse.Attach(b);
        }

        // Non-interactive decoration runs in the same canvas as the caption. XRI continues to own hits.
        public static void Bezel(TMP_Text label,Symbol symbol,float w,float h,bool primary=false,float size=27)
        {
            if(!label) return;
            var canvas=label.transform.parent;
            Panel(canvas,"Keycap",0,0,w,h,primary?Active:Key,1.45f);
            var ink=primary?Ink:Paper;
            Icon(canvas,symbol,-w*.5f+h*.59f,0,h*.44f,primary?Ink:Ice);
            label.font=DawnFonts.Get();
            label.transform.SetAsLastSibling();
            label.rectTransform.sizeDelta=new Vector2(w-h*.95f,h*.86f);
            label.rectTransform.anchoredPosition=new Vector2(h*.34f,0);
            label.enableAutoSizing=true;
            label.fontSizeMin=size*.69f;
            label.fontSizeMax=label.fontSize=size;
            label.enableWordWrapping=false;
            label.alignment=TextAlignmentOptions.Center;
            label.color=ink;
        }
    }

    internal sealed class CockpitPress : MonoBehaviour, IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler,IPointerUpHandler
    {
        Button action;
        bool hover,pressed;
        public void Attach(Button b) { action=b; }
        void OnDisable() { pressed=hover=false; transform.localScale=Vector3.one; }
        public void OnPointerEnter(PointerEventData e) { hover=true; enabled=true; }
        public void OnPointerExit(PointerEventData e) { hover=false; pressed=false; }
        public void OnPointerDown(PointerEventData e) { pressed=true; }
        public void OnPointerUp(PointerEventData e) { pressed=false; }
        void Update()
        {
            float target=!action || !action.interactable?1f:pressed?.966f:hover?1.023f:1f;
            float value=transform.localScale.x;
            if(Mathf.Abs(value-target)<.0001f) return;
            float v=Mathf.MoveTowards(value,target,.75f*Time.unscaledDeltaTime);
            transform.localScale=new Vector3(v,v,1);
        }
    }
}