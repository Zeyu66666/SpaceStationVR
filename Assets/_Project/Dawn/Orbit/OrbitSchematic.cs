using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // One small procedural drawing in each lesson. No extra camera or render texture.
    public sealed class OrbitSchematic : Image
    {
        public int station;
        float next;
        VertexHelper pen;
        static readonly Color Graph=Hex(0x254254);
        static readonly Color Edge=Hex(0x769AAF);

        void Update()
        {
            if(station==3 || Time.unscaledTime<next) return;
            next=Time.unscaledTime+.0625f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            pen=vh;
            if(station==3)
            {
                Circle(0,0,57,Sky,6);
                Circle(0,0,22,Ice,4);
                pen=null;
                return;
            }
            for(int i=-4;i<=4;i++) Line(21*i,-90,21*i,90,1,Graph);
            for(int i=-4;i<=4;i++) Line(-92,21*i,92,21*i,1,Graph);
            float t=Time.unscaledTime;
            if(station==0) Charge(t);
            else if(station==1) Circulate(t);
            else Grow(t);
            pen=null;
        }

        void Charge(float t)
        {
            // The solar array disappears into the station's shadow. The lower branch carries load.
            Circle(-54,51,16,Gold,4);
            for(int j=0;j<8;j++)
            {
                Vector2 d=Polar(j*45);
                Stroke(new Vector2(-54,51)+d*22,new Vector2(-54,51)+d*28,3,Gold);
            }
            for(int j=-1;j<=1;j++) Line(-21,51+j*11,2,51+j*11,2,Muted);
            for(int i=0;i<4;i++) for(int j=0;j<2;j++) Fill(13+i*19,32+j*21,16,18,Edge);
            Line(11,28,84,76,5,Ink);
            Line(12,31,84,79,3,Coral);
            Fill(-84,-65,86,52,Paper);
            Fill(-80,-61,78,44,Ink);
            Fill(2,-48,6,18,Paper);
            for(int i=0;i<4;i++) Fill(-76+i*18,-57,14,36, i<4-(int)(t*.65f%3)?Mint:Tile);
            Line(11,-39,41,-39,3,Gold);
            Arrow(13+(t*24)%19,-39,1,Gold);
            Fan(63,-39,20,t*84);
        }

        void Circulate(float t)
        {
            Fan(0,0,30,t*104);
            for(int sign=-1;sign<=1;sign+=2)
            {
                for(int j=0;j<3;j++)
                {
                    int y=sign*(48+10*j);
                    Line(-63,y,63,y,2,Edge);
                    Arrow(sign*(-57+Mathf.Repeat(t*46+16*j,114)),y,sign,Ice);
                }
                Line(sign*72,-51,sign*72,51,3,Edge);
                for(int j=-2;j<3;j++)
                {
                    float y=j*12;
                    Line(sign*57,y-3,sign*82,y+3,4,sign>0?Mint:Gold);
                }
            }
            for(int i=0;i<3;i++)
            {
                float x=Mathf.Repeat(t*25+i*12,36);
                Fill(-59+x*.7f,-12+i*10,5,5,Gold);
                Fill(31+x*.7f,-12+i*10,5,5,Mint);
            }
        }

        void Grow(float t)
        {
            // Liquid bridges in the wick. Air-filled pores remain above the water line.
            for(int x=-78;x<=74;x+=28) for(int y=-4;y<=24;y+=25)
                Circle(x+(y<0?6:0),y,9,Edge,3);
            Line(-80,-12,-80,-76,4,Paper);
            Line(80,-12,80,-76,4,Paper);
            Line(-80,-76,80,-76,4,Paper);
            Fill(-78,-74,156,35,Hex(0x185468));
            Line(-77,-39,77,-39,3,Ice);
            Fill(-13,-65,26,60,Edge);
            for(int i=0;i<3;i++)
            {
                float h=-66+Mathf.Repeat(t*25+20*i,60);
                Fill(-8,h,16,10,Ice);
            }
            Line(2,51,2,14,5,Mint);
            Line(2,20,-23,-5,3,Mint);
            Line(2,27,27,3,3,Mint);
            Line(15,14,42,8,3,Mint);
            for(int s=-1;s<=1;s+=2)
            {
                Vector2 last=new Vector2(2,39);
                for(int i=1;i<=16;i++)
                {
                    float u=i/16f;
                    Vector2 p=new Vector2(2+u*48*s,39+(s==1?38:28)*u);
                    Stroke(last,p,2+21*Mathf.Sin(u*Mathf.PI),Mint);
                    last=p;
                }
            }
        }

        void Arrow(float x,float y,float d,Color c)
        {
            Line(x-8*d,y-6,x,y,4,c);
            Line(x-8*d,y+6,x,y,4,c);
        }

        void Fan(float x,float y,float r,float angle)
        {
            Circle(x,y,r,Paper,3);
            Vector2 h=new Vector2(x,y);
            for(int i=0;i<5;i++)
            {
                float a=angle+i*72;
                Stroke(h+Polar(a)*r*.16f,h+Polar(a+30)*r*.76f,r*.26f,Ice);
            }
        }

        static Vector2 Polar(float a)=>new Vector2(Mathf.Cos(a*Mathf.Deg2Rad), Mathf.Sin(a*Mathf.Deg2Rad));
        void Circle(float x,float y,float radius,Color color,float width)
        {
            Vector2 p=new Vector2(x,y);
            Vector2 prev=p+Vector2.right*radius;
            for(int i=1;i<=24;i++)
            {
                Vector2 v=p+Polar(15*i)*radius;
                Stroke(prev,v,width,color);
                prev=v;
            }
        }

        void Fill(float x,float y,float w,float h,Color c)=>Line(x,y+h*.5f,x+w,y+h*.5f,h,c);
        void Line(float x,float y,float xx,float yy,float w,Color c)=>Stroke(new Vector2(x,y),new Vector2(xx,yy),w,c);
        void Stroke(Vector2 a,Vector2 b,float w,Color c)
        {
            Vector2 n=new Vector2(a.y-b.y,b.x-a.x).normalized*(w*.5f);
            int i=pen.currentVertCount;
            pen.AddVert(a-n,c,Vector2.zero);
            pen.AddVert(a+n,c,Vector2.up);
            pen.AddVert(b+n,c,Vector2.one);
            pen.AddVert(b-n,c,Vector2.right);
            pen.AddTriangle(i,i+1,i+2);
            pen.AddTriangle(i,i+2,i+3);
        }
    }
}