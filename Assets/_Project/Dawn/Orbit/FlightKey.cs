using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // The mesh stays registered with XRI. Only the visible face and its illuminated rim travel.
    [DefaultExecutionOrder(1140)]
    public sealed class FlightKey : MonoBehaviour
    {
        Transform face;
        Image rim;
        Vector3 rest;
        float tap=-1f, strength, deflection;
        bool pointer, hand;

        public static void Connect(Transform target,Transform screen,float width,float height,float travel=.03f)
        {
            if(!target || !screen) return;
            var pick=target.GetComponent<XRSimpleInteractable>();
            if(!pick || target.TryGetComponent<FlightKey>(out _)) return;
            var fx=target.gameObject.AddComponent<FlightKey>();
            fx.face=screen;
            fx.rest=screen.localScale;
            fx.deflection=travel;
            fx.rim=Box(screen,"ActuatorLight",0,height*.406f,width*.61f,3,Ice);
            fx.rim.enabled=false;
            pick.firstHoverEntered.AddListener(_=>fx.hand=true);
            pick.lastHoverExited.AddListener(_=>fx.hand=false);
            pick.selectEntered.AddListener(_=>fx.Tap());
            pick.activated.AddListener(_=>fx.Tap());
        }

        public void Focus(bool value) { pointer=value; }
        public void Tap() { tap=Time.unscaledTime; }

        void OnDisable()
        {
            pointer=hand=false;
            tap=-1;
            strength=0;
            if(face) face.localScale=rest;
            if(rim) rim.enabled=false;
        }

        void LateUpdate()
        {
            if(!face || !rim) return;
            float age=Time.unscaledTime-tap;
            bool down=age<.18f;
            if(!down && !hand && !pointer && strength==0) return;
            strength=Mathf.MoveTowards(strength,down||hand||pointer?1:0,Time.unscaledDeltaTime*10);
            float compression=down?Mathf.Clamp01((.18f-age)/.12f):0;
            face.localScale=rest*(1+strength*.014f-deflection*compression);
            rim.enabled=strength>.01f;
            rim.color=new Color(.43f,.96f,1,strength*.94f);
        }
    }
}