using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // Resolution independent expedition badge. Coordinates below describe the insignia on a 256-unit grid.
    public sealed class OrbitPatch : Image
    {
        float scale;
        VertexHelper vh;
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            vh=helper;
            var rect=rectTransform.rect;
            scale=Mathf.Min(rect.width,rect.height)/256;
            var sea=Hex(0x173F5A);
            var dawn=Hex(0xFC934A);
            var white=Hex(0xFFF1D4);
            Disc(Vector2.zero,120,Hex(0x092032));
            Arc(0,0,116,118,0,360,Hex(0x78ABBC));
            Arc(0,0,107,111,19,154,Gold);
            Arc(0,0,107,111,158,219,Sky);
            Arc(0,0,107,111,223,375,Sky);
            for(int i=0;i<36;i++) Arc(0,0,98,102,i*10,i*10+1,Muted,2);
            Disc(new Vector2(-32,14),33,dawn);
            Disc(new Vector2(-32,14),25,Gold);
            // Tangent horizon in three bands.
            for(int i=0;i<64;i++)
            {
                float t0=(i/32f-1)*.49f,t1=((i+1)/32f-1)*.49f;
                Vector2 a=new Vector2(177*Mathf.Sin(t0),177*Mathf.Cos(t0)-185);
                Vector2 b=new Vector2(177*Mathf.Sin(t1),177*Mathf.Cos(t1)-185);
                Vector2 da=new Vector2(a.x,-Mathf.Sqrt(Mathf.Max(0,90*90-a.x*a.x)));
                Vector2 db=new Vector2(b.x,-Mathf.Sqrt(Mathf.Max(0,90*90-b.x*b.x)));
                Quad(a,b,db,da,sea);
                Quad(a,b,b+Vector2.up*7,a+Vector2.up*7,Ice);
                Quad(a+Vector2.up*9,b+Vector2.up*9,b+Vector2.up*12,a+Vector2.up*12,white);
            }
            Arc(0,-209,182,184,69,105,Hex(0x4F96A9));
            Arc(0,-235,183,185,83,105,Hex(0x4F96A9));
            for(int i=0;i<84;i++)
            {
                float t=i/84f;
                Color c=Color.Lerp(Muted,white,t);
                Vector2 a=Orbit(t),b=Orbit((i+1)/84f);
                Vector2 n=new Vector2(b.y-a.y,-b.x+a.x).normalized*(1+1.65f*t);
                Quad(a+n,b+n,b-n,a-n,c);
            }
            Vector2 core=Orbit(.89f);
            Bar(core,new Vector2(.8f,.6f),32,8,Ink);
            Bar(core,new Vector2(.8f,.6f),27,6,white);
            for(int j=-1;j<=1;j+=2)
            {
                var pivot=core+new Vector2(-.6f,.8f)*(15*j);
                Bar(pivot,new Vector2(.8f,.6f),22,12,Gold);
                Bar(pivot,new Vector2(.8f,.6f),18,8,sea);
                Bar(pivot,new Vector2(-.6f,.8f),9,2,Gold);
            }
            Glint(-47,58,7,white);
            Glint(-2,72,4,Ice);
            Glint(42,-43,8,white);
            Glint(69,-36,3,Ice);
            Disc(new Vector2(21,61),2,white);
            Disc(new Vector2(-72,24),2,white);
            Disc(new Vector2(-27,-64),2,white);
            vh=null;
        }
        static Vector2 Orbit(float t)
        {
            var p=new Vector2(Mathf.Cos(3.43f+t*3.52f)*108,Mathf.Sin(3.43f+t*3.52f)*29);
            return new Vector2(.785f*p.x-.619f*p.y,.619f*p.x+.785f*p.y);
        }
        void Glint(float x,float y,float r,Color c)
        {
            var v=new Vector2(x,y);
            Quad(v+Vector2.up*r,v+Vector2.right*r*.22f,v-Vector2.up*r,v-Vector2.right*r*.22f,c);
            Quad(v+Vector2.right*r*.78f,v+Vector2.up*r*.24f,v-Vector2.right*r*.78f,v-Vector2.up*r*.24f,c);
        }
        void Bar(Vector2 p,Vector2 dir,float w,float h,Color c)
        {
            Vector2 x=dir*(w*.5f),y=new Vector2(-dir.y,dir.x)*(h*.5f);
            Quad(p-x-y,p-x+y,p+x+y,p+x-y,c);
        }
        void Disc(Vector2 p,float r,Color col) => Arc(p.x,p.y,0,r,0,360,col,r>40?96:48);
        void Arc(float x,float y,float r1,float r2,float from,float to,Color col,int n=96)
        {
            var p=new Vector2(x,y);
            Vector2 a=new Vector2(Mathf.Cos(from*Mathf.Deg2Rad),Mathf.Sin(from*Mathf.Deg2Rad));
            for(int i=1;i<=n;i++)
            {
                float theta=Mathf.Lerp(from,to,i/(float)n)*Mathf.Deg2Rad;
                Vector2 b=new Vector2(Mathf.Cos(theta),Mathf.Sin(theta));
                Quad(p+a*r1,p+a*r2,p+b*r2,p+b*r1,col);
                a=b;
            }
        }
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color col)
        {
            int n=vh.currentVertCount;
            vh.AddVert(a*scale,col,Vector2.zero);
            vh.AddVert(b*scale,col,Vector2.zero);
            vh.AddVert(c*scale,col,Vector2.zero);
            vh.AddVert(d*scale,col,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2);
            vh.AddTriangle(n,n+2,n+3);
        }
    }
}