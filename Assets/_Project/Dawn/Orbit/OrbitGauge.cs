using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // A single mesh per instrument. The marks, fill and target never depend on text width.
    public sealed class OrbitGauge : Image
    {
        public OrbitShift shift;
        public int station;
        public bool standby, online;

        int tick;
        void Update()
        {
            if(shift==null || !standby || online || station==0 || !shift.Running) return;
            int frame=(int)(Time.time*20);
            if(tick==frame) return;
            tick=frame;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (shift == null) return;
            if (station == 0)
            {
                float factor = 597f / (shift.Capacity + 44);
                float limit = shift.Capacity * factor;
                float fan = shift.Has(OrbitShift.Fan) ? shift.FanWatts * factor : 0;
                float light = shift.Has(OrbitShift.Grow) ? shift.LampWatts * factor : 0;
                float cam = shift.Has(OrbitShift.Camera) ? shift.CameraWatts * factor : 0;
                Fill(vh,-300,300,-16,16,Tile);
                if (standby)
                {
                    Fill(vh,-300,-300+fan,-16,16,Ice);
                    Fill(vh,-300+fan,-300+fan+light,-16,16,Mint);
                    Fill(vh,-300+fan+light,-300+fan+light+cam,-16,16,Gold);
                    if (shift.Consumption > shift.Capacity)
                    {
                        for (float x=limit-300;x<factor*shift.Consumption-304;x+=10)
                            Fill(vh,x,x+4,-16,16,Coral);
                    }
                    Fill(vh,limit-305,limit-295,-23,23,Ink);
                    Fill(vh,limit-302,limit-298,-25,25,Paper);
                }
                else
                {
                    Fill(vh,-300,72,-16,16,Gold);
                    Fill(vh,260,264,-24,24,Paper);
                }
            }
            else if (station == 1)
            {
                for (int i=0;i<10;i++)
                {
                    float x = -300 + i*60;
                    var color = !standby ? (i<2 ? Gold : Tile) : i < shift.AirLeft ? Ice : Gold;
                    if (shift.Testing && i >= Mathf.FloorToInt(shift.FlowProgress*10)) color = Tile;
                    Fill(vh,x+3,x+57,-11,19,color);
                }
                if (standby)
                {
                    // Air tracers leave the central manifold in proportion to each cabin's flow.
                    for(int side=0;side<2;side++)
                    {
                        int flow=side==0?shift.AirLeft:shift.AirRight;
                        for(int n=0;n<flow;n++)
                        {
                            float phase=Mathf.Repeat(n/(float)flow+Time.time*(shift.Testing?1.3f:.35f),1);
                            float x=side==0?-300+60*flow*(1-phase):300-60*flow*(1-phase);
                            Fill(vh,x-5,x+5,-2,10,Ink);
                        }
                    }
                    if(shift.Guided)
                    {
                        // Guided training keeps the explicit target line; Full Patrol hides it (B1-01).
                        float m = -300+60*shift.Demand;
                        Fill(vh,m-4,m+4,-25,25,Paper);
                    }
                    else
                    {
                        // Differential wind-pressure balance meter (B1-02): deflects toward the over-served
                        // side and centers cleanly in the green zero mark only when both cabins balance.
                        Fill(vh,-152,152,-25,-17,Slate);
                        Fill(vh,-16,16,-26,-16,Hex(0x2F785A));
                        for(int t=-2;t<=2;t++)
                            Fill(vh,t*64-1.5f,t*64+1.5f,-27,-15,t==0?Mint:Muted);
                        int diff=shift.AirLeft-shift.Demand;
                        float ratio=Mathf.Clamp(diff/4f,-1f,1f);
                        float sway=shift.Testing?Mathf.Sin(Time.time*14f)*4f:0f;
                        float px=Mathf.Clamp(ratio*128f+sway,-144f,144f);
                        Color needleCol=diff==0?Mint:(Mathf.Abs(diff)==1?Gold:Coral);
                        Fill(vh,px-4.5f,px+4.5f,-29,-13,Ink);
                        Fill(vh,px-2.5f,px+2.5f,-28,-14,needleCol);
                    }
                }
            }
            else
            {
                Fill(vh,-300,300,-16,16,Tile);
                float low = -300+shift.Low*6;
                float high = -300+shift.High*6;
                Fill(vh,low,high,-22,22,Hex(0x327960));
                Fill(vh,low-2,low+2,-25,25,Mint);
                Fill(vh,high-2,high+2,-25,25,Mint);
                float value = -300+shift.Water*6;
                if (standby)
                {
                    Fill(vh,-300,value,-11,11,value > high ? Coral : Ice);
                    for(int n=0;n<20;n++)
                    {
                        float x=-285+n*30;
                        Fill(vh,x-7,x+7,-6,6,x<value?Hex(0x247E99):Paper);
                    }
                    if(shift.Pumping)
                    {
                        float drop=Mathf.Lerp(-300,value,Mathf.Repeat(Time.time*1.4f,1));
                        Fill(vh,drop-6,drop+6,-9,9,Paper);
                    }
                    Fill(vh,value-3,value+3,-20,20,Paper);
                }
                for (int i=1;i<20;i++) Fill(vh,-302+i*30,-298+i*30,-17,-10,Ink);
            }
        }

        static void Fill(VertexHelper vh, float left, float right, float bottom, float top, Color c)
        {
            if (right <= left) return;
            int i=vh.currentVertCount;
            vh.AddVert(new Vector3(left,bottom),c,Vector2.zero);
            vh.AddVert(new Vector3(left,top),c,Vector2.up);
            vh.AddVert(new Vector3(right,top),c,Vector2.one);
            vh.AddVert(new Vector3(right,bottom),c,Vector2.right);
            vh.AddTriangle(i,i+1,i+2);
            vh.AddTriangle(i,i+2,i+3);
        }
    }
}