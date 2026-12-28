using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // One non-interactive UI mesh. Curves share their functions and inputs with
    // the station. Dotted marks are predictions; the solid marker is the reading.
    public sealed class OrbitPlot : MaskableGraphic
    {
        OrbitShift shift;
        int device;
        OrbitArray array;

        public void Read(int id,OrbitShift model,OrbitArray source=null)
        {
            device=id; shift=model; array=source;
            SetVerticesDirty();
        }

        void Segment(VertexHelper vh,Vector2 a,Vector2 b,float width,Color tone)
        {
            Vector2 n=Vector2.Perpendicular(b-a).normalized*(width*.5f);
            int i=vh.currentVertCount;
            vh.AddVert(a-n,tone,Vector2.zero);
            vh.AddVert(a+n,tone,Vector2.zero);
            vh.AddVert(b+n,tone,Vector2.zero);
            vh.AddVert(b-n,tone,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }

        // Allow room for a centred signed legend at each end of the axis.
        const float Span=116f;
        static float X(float t)=>Mathf.Lerp(-Span,Span,t);
        internal static float AngleX(float degrees)=>X((degrees+90f)/180f);
        static float Y(float v)=>Mathf.Lerp(-28,28,v);
        static Vector2 Watts(float angle)=>new Vector2(AngleX(angle),Y(OrbitShift.SolarOutput(angle)/OrbitShift.SolarRating));
        Vector2 Heat(float u,bool open)=>new Vector2(X(u),Y(shift.HeatPrediction(open,u)/42));
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if(shift==null) return;
            Color grid=new Color(Sky.r,Sky.g,Sky.b,0.16f);
            for(int k=0;k<=4;k++)
            {
                float x=X(k*.25f);
                Segment(vh,new Vector2(x,-28),new Vector2(x,28),1.2f,grid);
            }
            for(int r=1;r<=2;r++)
            {
                float y=Y(r/3f);
                Segment(vh,new Vector2(-Span,y),new Vector2(Span,y),1.0f,grid);
            }
            Segment(vh,new Vector2(-Span,-28),new Vector2(Span,-28),1.6f,new Color(Sky.r,Sky.g,Sky.b,0.42f));
            Vector2 point;
            if(device==2)
            {
                for(int deg=-90;deg<=90;deg+=90)
                {
                    float tick=AngleX(deg);
                    Segment(vh,new Vector2(tick,-28),new Vector2(tick,-32),1.6f,Sky);
                }
                float target=Y(shift.MinimumSolarWatts/(float)OrbitShift.SolarRating);
                Segment(vh,new Vector2(-Span,target),new Vector2(Span,target),1.6f,new Color(Paper.r,Paper.g,Paper.b,0.85f));
                for(int j=-90;j<90;j+=5) Segment(vh,Watts(j),Watts(j+5),3.2f,Ice);
                point=array?new Vector2(AngleX(array.WingAngle),Y(array.Output/OrbitShift.SolarRating)):Watts(shift.SolarAngle);
            }
            else
            {
                float safe=Y(21f/42);
                Segment(vh,new Vector2(-Span,safe),new Vector2(Span,safe),14,Hex(0x1E6B4F,0.48f));
                bool revealPredictions=shift.Guided || shift.ThermalHelpUsed || shift.ThermalMistakes>0 || shift.HeatMeasured;
                for(int j=0;j<40;j++)
                {
                    float a=j/40f,b=(j+1)/40f;
                    for(int side=0;side<2;side++)
                    {
                        bool open=side==0;
                        bool measured=open==shift.LouversOpen && b<=shift.HeatProgress && (shift.HeatTrial || shift.HeatMeasured);
                        if(measured) Segment(vh,Heat(a,open),Heat(b,open),4.0f,shift.ThermalWrongTrial?Coral:(open?Ice:Gold));
                        else if(revealPredictions && j%2==0) Segment(vh,Heat(a,open),Heat(b,open),2.2f,open?Ice:Gold);
                    }
                }
                point=new Vector2(X(shift.HeatProgress),Y(shift.ApparatusTemperature/42));
            }
            Segment(vh,new Vector2(point.x,-28),point,1.4f,new Color(Gold.r,Gold.g,Gold.b,0.75f));
            Segment(vh,point-Vector2.right*7,point+Vector2.right*7,14,Ink);
            Segment(vh,point-Vector2.right*4.5f,point+Vector2.right*4.5f,9,Paper);
        }
    }
}
