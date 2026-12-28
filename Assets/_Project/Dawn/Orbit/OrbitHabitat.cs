using System;
using UnityEngine;
using SpaceStationVR.Integration;
using static SpaceStationVR.Dawn.FlightHardware;

namespace SpaceStationVR.Dawn
{
    // Geometry is installed independently from gameplay. The original rail, grab and
    // navigation colliders retain their transforms and registered interaction layers.
    public sealed class OrbitHabitat : MonoBehaviour
    {
        Transform cabin;
        public void Install()
        {
            cabin=GameObject.Find("SpaceStation_Interior")?.transform;
            if(!cabin || !Prepare("Quarters")) return;
            foreach(var r in cabin.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n=r.name;
                if(n=="Wall_LowerKick_R_1" || n=="Wall_LowerKick_R_2")
                {
                    // The original 42 degree kick panels projected through the
                    // flight desk and the end of L-02. Keep the liner behind them.
                    var t=r.transform;
                    t.rotation=Quaternion.identity;
                    t.position+=new Vector3(-1.82f-r.bounds.center.x,-1.09f-r.bounds.center.y,0);
                }
                if(n=="Cupola_SideGlass_R" || n=="Cupola_SideGlass_L")
                {
                    var glass=r.transform;
                    var normal=glass.right;
                    if(Vector3.Dot(normal,-r.bounds.center)<0) normal=-normal;
                    var casing=Part("TelemetryFrame",cabin,Vector3.zero,false);
                    // In this imported FBX the local Y axis runs along the
                    // wide edge. Project station up into the face instead.
                    casing.SetPositionAndRotation(r.bounds.center,Quaternion.LookRotation(normal,Vector3.up));
                }
                if(n.StartsWith("Galley_",StringComparison.Ordinal) ||
                   n.StartsWith("Hygiene_",StringComparison.Ordinal) ||
                   n.StartsWith("SleepCabin1_",StringComparison.Ordinal) ||
                   n.StartsWith("SleepCabin2_",StringComparison.Ordinal) ||
                   n.StartsWith("Hab_Overhead",StringComparison.Ordinal) ||
                   n.StartsWith("PayloadBay_",StringComparison.Ordinal) ||
                   n.StartsWith("CTB_",StringComparison.Ordinal) ||
                   n=="Station_Decal_07" || n=="Station_Decal_08" || n=="Station_Decal_05")
                    r.enabled=false;
            }
            var galley=Bay("MessRack",-1.18f,0,5.7f);
            var bunk=Bay("CrewBunk",.98f,0,5.7f);
            Part("CrewBadge",Bay("CabinDoor",1.008f,0,4.4f),Vector3.zero);
            Part("Sanitation",Bay("CabinDoor",-1.008f,0,4.4f),Vector3.zero);
            var rack=Bay("StowRack",1.45f,0,-2.35f);
            for(int row=0;row<3;row++)
            {
                for(int col=0;col<3;col++)
                {
                    if(row==0 && col!=2 || row==1 && col==1) continue;
                    float y=row==0?-.013f:row==1?-.524f:-1.119f;
                    var bag=Part("CargoBag"+(col+2*row)%3,rack,new Vector3((col-1)*.46f,y,-.012f));
                    bag.Rotate(0,0,Mathf.Sin(3+row+col*7)*2);
                }
            }
            for(int j=0;j<3;j++) for(int side=-1;side<=1;side+=2)
                Bay("OverheadBin"+(side>0?j:5-j),.974f*side,1.293f,5.666f-1.25f*j,28*side);
            if(!Lite)
            {
                Fill(galley,new Vector3(0,.67f,-.446f),new Color(1,.849f,.688f),1.61f,.74f);
                Fill(bunk,new Vector3(0,.58f,-.24f),new Color(.80f,.883f,1),1.42f,.51f);
                Fill(rack,new Vector3(0,.324f,-.566f),new Color(.856f,.921f,1),1.718f,.86f);
            }

            if(Prepare("Passage"))
            {
                Passage();
                gameObject.AddComponent<OrbitAirlock>().Install(cabin);
            }
            foreach(var prop in FindObjectsOfType<StationAmbientZeroGProp>())
            {
                if(prop.name=="Ambient_Clipboard_Hab") prop.MovePocket(new Vector3(.693f,-.33f,3.545f));
                if(prop.name=="Ambient_WaterDrop_Galley") prop.MovePocket(new Vector3(-.535f,.145f,5.236f));
                if(prop.name=="Ambient_Strap_Habitation") prop.MovePocket(new Vector3(.789f,-.659f,6.014f));
            }
        }

        void Passage()
        {
            foreach(var r in cabin.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n=r.name;
                if(n.StartsWith("Exercise_") || n.StartsWith("MedBay_") || n.StartsWith("Conduit_") ||
                    n.StartsWith("Cabin_QuiltPad_") || n=="Deck_CenterGrate" || n=="Ceiling_ECLSS_Vents" ||
                    n=="Hab_CeilingVents") r.enabled=false;
            }
            var fit=Bay("ExerciseBay",-1.504f,0,3.024f);
            var owner=StarPatrol.UI.StationMissionManager.Instance;
            if(owner) OrbitInertia.Attach(fit,owner,true);
            var med=Bay("CrewMed",1.57f,0,3.024f);
            if(!Lite)
            {
                Fill(fit,new Vector3(.146f,.491f,-.71f),new Color(.71f,.86f,1),1.45f,1.06f);
                Fill(med,new Vector3(-.09f,.546f,-.74f),new Color(.70f,.86f,1),1.62f,1.41f);
            }
            for(int s=-1;s<=1;s+=2)
            {
                Bay("Liner",2.077f*s,.036f,-4.295f);
                for(int j=0;j<4;j++)
                    Bay("PipeTray",1.841f*s,1.273f,.505f-j*1.541f,34*s);
            }
            // Orient the plate surface normal towards the aisle.
            var deck=Group("Walkway",cabin,new Vector3(0,-1.54f,0),Quaternion.Euler(-90,0,0));
            var ceiling=Group("Canopy",cabin,new Vector3(0,2.079f,0),Quaternion.Euler(90,0,0));
            for(int j=0;j<18;j++)
                Part("HeelGrid",deck,new Vector3(0,7.46f-j,0),false);
            for(int j=0;j<6;j++)
                Part("ReturnStrip",ceiling,new Vector3(0,-4.45f+j,0),false);
            var vent=Group("Ventilation",cabin,new Vector3(0,1.622f,0),Quaternion.Euler(90,0,0));
            for(int j=0;j<4;j++)
            {
                var segment=Part("ReturnStrip",vent,new Vector3(0,3.086f+j,0),false);
                segment.localScale=new Vector3(.702f,1,1);
            }
        }

        Transform Bay(string name,float x,float y,float z,float tilt=0)
        {
            var mount=Group(name+"Mount",cabin,new Vector3(x,y,z),Quaternion.Euler(0,x>0?90:-90,0)*Quaternion.Euler(tilt,0,0));
            Part(name,mount,Vector3.zero);
            return mount;
        }

        static void Fill(Transform mount,Vector3 local,Color tone,float radius,float intensity)
        {
            var lamp=new GameObject("Bounced task light",typeof(Light)).GetComponent<Light>();
            lamp.transform.SetParent(mount,false);
            lamp.transform.localPosition=local;
            lamp.type=LightType.Point;
            lamp.shadows=LightShadows.None;
            lamp.color=tone;
            lamp.range=radius;
            lamp.intensity=intensity;
        }
    }
}
