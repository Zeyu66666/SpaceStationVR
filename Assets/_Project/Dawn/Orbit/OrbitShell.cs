using SpaceStationVR.EVA;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // Centreline of a tensioned line on the two coaxial modules. The same
    // envelope is used for a safe path home, with extra room for the astronaut.
    // A caller owns each buffer. No per-frame allocations or physics meshes.
    internal sealed class OrbitShell
    {
        internal const int Last=48;
        internal readonly Vector3[] path=new Vector3[Last+1];
        readonly float[] along=new float[Last+1];
        internal float Length=>along[Last];
        internal static float Radius(Vector3 point)=>Mathf.Sqrt(point.x*point.x+point.y*point.y);
        // The FBX axes run through y=.28 and .08, not the world origin.
        // Use the outer silhouette of the pressure barrel and its raised bands
        // for the cable. The handrail sight line must still reach the tube itself.
        internal static float Skin(Vector3 p)
        {
            float legacy=EVASpaceLocomotion.HullEnvelope(p.z);
            if(p.z>7.98f) return legacy;
            float shoulder=Mathf.Clamp01((p.z-1.35f)/1f);
            float centre=.28f-.20f*shoulder;
            float shell=2.86f-.84f*shoulder;
            if(p.z< -5.35f) shell-=.15f*Mathf.Clamp01((-p.z-5.35f)/1.5f);
            float s=p.y/Mathf.Max(.0001f,Radius(p));
            // Using the tangent bound r + h*sin(a) conservatively encloses
            // an offset cylinder. Allow 9 cm for the raised large hoops.
            return Mathf.Max(legacy,shell+centre*s+.09f*(1-shoulder));
        }
        internal static Vector3 Outside(Vector3 p,float clearance)
        {
            float minimum=Skin(p)+clearance;
            float r2=p.x*p.x+p.y*p.y;
            if(r2>=minimum*minimum) return p;
            if(r2<.000001f) return new Vector3(0,minimum,p.z);
            float scale=minimum/Mathf.Sqrt(r2);
            return new Vector3(p.x*scale,p.y*scale,p.z);
        }

        internal float Fit(Vector3 a,Vector3 b,float clearance)
        {
            path[0]=a;
            path[Last]=b;
            float ra=Radius(a),rb=Radius(b);
            float angle=Mathf.Atan2(a.y,a.x);
            float turn=Mathf.Atan2(a.x*b.y-a.y*b.x,a.x*b.x+a.y*b.y);
            float around=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.64f,2.58f,Mathf.Abs(turn)));
            // Use the shorter angular arc if the straight chord runs through the axis.
            // Relax back towards a straight, taut line up to the shell contact points.
            for(int i=1;i<Last;i++)
            {
                float u=(float)i/Last;
                var p=Vector3.LerpUnclamped(a,b,u);
                if(around>0)
                {
                    float phi=angle+turn*u,r=ra+(rb-ra)*u;
                    p.x+=(Mathf.Cos(phi)*r-p.x)*around;
                    p.y+=(Mathf.Sin(phi)*r-p.y)*around;
                }
                path[i]=Outside(p,clearance);
            }
            for(int n=0;n<5;n++)
            {
                for(int j=1;j<Last;j++)
                {
                    int i=(n&1)==0?j:Last-j;
                    Vector3 p=(path[i-1]+path[i+1])*.5f;
                    path[i]=Outside(p,clearance);
                }
            }
            // Guard the two sharp steps of the envelope even when a segment
            // straddles their maximum. Never move the two physical clips.
            for(int i=1;i<=Last;i++)
            {
                var prev=path[i-1];
                var next=path[i];
                float lo=Mathf.Min(prev.z,next.z),hi=Mathf.Max(prev.z,next.z);
                float seam=lo<1.35f && hi>1.35f?1.35f:lo<7.98f && hi>7.98f?7.98f:float.NaN;
                if(float.IsNaN(seam)) continue;
                float u=(seam-prev.z)/(next.z-prev.z);
                var mid=Vector3.LerpUnclamped(prev,next,u);
                var adjust=Outside(mid,clearance)-mid;
                if(i>1) path[i-1]+=adjust*(i==Last?1/Mathf.Max(.08f,1-u):1);
                if(i<Last) path[i]+=adjust*(i==1?1/Mathf.Max(.08f,u):1);
            }
            along[0]=0;
            for(int i=1;i<=Last;i++) along[i]=along[i-1]+Vector3.Distance(path[i-1],path[i]);
            return Length;
        }

        internal Vector3 At(float distance)
        {
            if(distance<=0) return path[0];
            if(distance>=Length) return path[Last];
            int lo=0,hi=Last;
            while(hi-lo>1)
            {
                int mid=(lo+hi)/2;
                if(along[mid]<distance) lo=mid; else hi=mid;
            }
            return Vector3.LerpUnclamped(path[lo],path[hi],
                Mathf.InverseLerp(along[lo],along[hi],distance));
        }
    }
}
