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
                    Fill(vh,x+3,x+57,-16,16,color);
                }
                if (standby)
                {
                    float m = -300+60*shift.Demand;
                    Fill(vh,m-4,m+4,-25,25,Paper);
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