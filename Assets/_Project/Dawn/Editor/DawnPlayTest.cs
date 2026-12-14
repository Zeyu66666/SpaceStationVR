using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SpaceStationVR.Dawn;
using SpaceStationVR.EVA;
using System.Linq;
using UnityEngine.XR.Interaction.Toolkit;
public static class DawnPlayTest
{
    const string Key="Dawn.Batch";
    public static void Run()
    {
        if (!Application.isBatchMode) return;
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying=true;
    }
    [InitializeOnLoadMethod]
    static void Init()
    {
        if (SessionState.GetBool(Key,false)) EditorApplication.update+=Tick;
    }
    static int stage;
    static double since;
    static void Tick()
    {
        if (!EditorApplication.isPlaying || !Application.isPlaying) return;
        if (since==0) since=EditorApplication.timeSinceStartup;
        if (EditorApplication.timeSinceStartup-since>100) {Finish(false);return;}
        if (stage==4) return;
        var d=Object.FindObjectOfType<DawnSequence>();
        if (!d || !Camera.main) return;
        var f=Object.FindObjectOfType<EVAScreenFader>();
        if (!f || f.CurrentFade>.04f) return;
        var eye=Camera.main.transform;
        if (stage==0 && d.Opening && d.Release==0 && eye.position.x>1)
        {
            Debug.Log("DAWN wake "+eye.position+" "+eye.forward);
            Capture("Wake");stage++;
        }
        if(stage==1 && d.Opening && d.Release>=.98f)
        {
            Debug.Log("DAWN open "+eye.position+" "+d.Release);
            Capture("Open");stage++;
        }
        if(!d.Opening && d.Release>=1){
            if (stage==2){stage++;return;}
            foreach(var rr in d.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Debug.Log("GLOVE "+rr.name+" "+rr.gameObject.activeInHierarchy+" "+rr.bounds+" "+rr.transform.root.name);
            Capture("Return");
            var pos=eye.position;
            var rot=eye.rotation;
            eye.SetPositionAndRotation(new Vector3(.44f,.025f,-2.29f),Quaternion.Euler(13,90,0));
            Capture("Storage");
            eye.SetPositionAndRotation(new Vector3(.025f,.13f,5.49f),Quaternion.Euler(9,90,0));
            Capture("Berth");
            eye.SetPositionAndRotation(new Vector3(-.75f,-.15f,.385f),Quaternion.Euler(25,-90,0));
            Capture("Flight");
            eye.SetPositionAndRotation(new Vector3(.63f,-.22f,-5.98f),Quaternion.Euler(22,164,0));
            Capture("Lab");
            eye.SetPositionAndRotation(new Vector3(-.16f,-.19f,8.85f),Quaternion.LookRotation(new Vector3(1.36f,-.19f,-1.41f)));
            Capture("Orion");
            var outside=d.gameObject.scene.GetRootGameObjects().First(o=>o.name=="SpaceStation_Exterior");
            bool active=outside.activeSelf;
            outside.SetActive(true);
            var gear=outside.GetComponentsInChildren<Renderer>(true);
            int rails=gear.Count(r=>r.name.StartsWith("EVA_GripBand_") && r.transform.parent.name.StartsWith("EVA_Handrail_"));
            int jaws=gear.Count(r=>r.name.StartsWith("Arm_Jaw_") && r.transform.parent.name=="Arm_EndEffector");
            bool foil=gear.Any(r=>r.name=="EVA_MLI_Detail" && r.transform.parent.name=="EVA_ExtInspect_Thermal");
            Debug.Log("DAWN rails "+rails+" jaws "+jaws+" thermal "+foil);
            eye.SetPositionAndRotation(new Vector3(-2.45f,3.6f,-1.1f),Quaternion.LookRotation(new Vector3(.8f,-.86f,-.1f)));
            Capture("Thermal");
            eye.SetPositionAndRotation(new Vector3(-.75f,3.75f,-4.62f),Quaternion.LookRotation(new Vector3(1,-.44f,.5f)));
            Capture("Gripper");
            eye.SetPositionAndRotation(new Vector3(.48f,2.96f,6.39f),Quaternion.LookRotation(new Vector3(-.48f,-.76f,0)));
            Capture("Rail");
            outside.SetActive(active);
            eye.SetPositionAndRotation(pos,rot);
            var wings=Object.FindObjectsOfType<SkinnedMeshRenderer>().Count(x=>x.name.StartsWith("Station_Berth_")&&x.GetBlendShapeWeight(0)>99);
            Debug.Log("DAWN restore "+d.transform.position+" "+eye.forward+" keys "+wings+" "+stage);
            bool initial = (rails==12 && jaws==3 && foil && stage==3 && wings==6 && Vector3.Distance(d.transform.position,new Vector3(0,-1.55f,2.2f))<.12f &&
              d.GetComponent<CharacterController>().enabled && Object.FindObjectOfType<SpaceStationVR.Integration.StationMicroGravityPlayer>()!=null);
            if (!initial) {Finish(false);return;}
            stage=4;
            d.StartCoroutine(Patrol(d));
        }
    }
    static System.Collections.IEnumerator Patrol(DawnSequence d)
    {
        var m=StarPatrol.UI.StationMissionManager.Instance;
        var ui=m.GetComponent<StarPatrol.UI.HoloUIManager>();
        var air=Object.FindObjectOfType<EVAAirlockSequence>();
        var suit=Object.FindObjectOfType<EVASuitController>();
        var checks=Object.FindObjectOfType<EVAInspectController>();
        var move=Object.FindObjectOfType<SpaceStationVR.Integration.StationMicroGravityPlayer>();
        var origin=d.transform.position;
        var eye=Camera.main.transform;
        bool ok=true;
        void Check(bool value,string label)
        {
            Debug.Log("PATROL "+label+" "+value);
            ok &= value;
        }
        Check(d.GetComponentsInChildren<SkinnedMeshRenderer>().Count(x=>x.name.StartsWith("Glove_Indoor"))==2,"cabin gloves");
        Check(move.TryPushOffLaunch(Vector3.back),"push");
        yield return new WaitForSeconds(.55f);
        Debug.Log("PATROL coast "+d.transform.position+" "+move.CurrentVelocity);
        Check(move.CurrentVelocity.magnitude>.65f && move.CurrentVelocity.magnitude<1 && d.transform.position.z<2,"coast");
        move.Brake();
        d.transform.position+=new Vector3(0,.55f,-1.12f)-eye.position;
        yield return null;
        Check(!move.TryPushOffLaunch(Vector3.up),"no midair kick");
        move.Brake();
        var rail=Object.FindObjectsOfType<SpaceStationVR.Integration.StationInteriorHandrail>()
            .Where(x=>x.ContactCollider).OrderBy(x=>Vector3.Distance(eye.position,x.ContactCollider.bounds.center)).First();
        move.GlideToHandrail(rail);
        float peak=0;float start=Time.time;
        while(move.IsGliding && Time.time-start<5)
        {
            peak=Mathf.Max(peak,move.CurrentVelocity.magnitude);
            yield return null;
        }
        Debug.Log("PATROL rail "+rail.name+" peak "+peak+" anchored "+move.IsAnchoredToHandrail);
        Check(peak>.01f && peak<=1.051f && !move.IsGliding && move.IsAnchoredToHandrail,"bounded glide");
        move.Brake();
        d.transform.position+=new Vector3(.85f,.10f,.35f)-eye.position;
        yield return null;
        Check(move.TryPushOffLaunch(Vector3.right),"wall test push");
        yield return new WaitForSeconds(1.25f);
        Debug.Log("PATROL wall "+eye.position+" speed "+move.CurrentVelocity);
        Check(eye.position.x<1.16f && move.CurrentVelocity.x<.03f,"contact normal");
        
        move.Brake();
        d.transform.position=origin;
        yield return null;
        ui.welcomePanel.transform.Find("Btn_Start").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return null;
        yield return null;
        Capture("Brief");
        Check(m.FullPatrol && m.IsMissionRunning && !air.IsMissionUnlocked,"begin");
        suit.EquipAllImmediate();
        yield return null;
        yield return null;
        Check(d.GetComponentsInChildren<SkinnedMeshRenderer>().Count(x=>x.name.StartsWith("EVA_Glove"))==2,"EVA gloves");
        Capture("EVAHands");
        Check(!air.TryStartDepressurize(.06f),"gate");
        suit.UnequipAll();
        d.transform.position+=new Vector3(.24f,.20f,-.03f)-eye.position;
        d.transform.rotation=Quaternion.Euler(0,90,0);
        yield return new WaitForSeconds(.25f);
        Capture("Fault");
        Check(m.IsDiagnosed(0),"diagnosis");
        d.transform.SetPositionAndRotation(origin,Quaternion.Euler(0,180,0));
        for(int round=0;round<2;round++)
        {
            // ZeroGProp.ReleaseSelection suppresses selection through the next physics tick.
            if (round>0)
            {

                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                yield return new WaitForSeconds(.12f);
                foreach(var piece in Object.FindObjectsOfType<SpaceStationVR.Interaction.ZeroGProp>())
                {
                    Debug.Log("PATROL pose "+piece.name+" spawn "+piece.SpawnPosition+" actual "+piece.transform.position+" inserted "+piece.IsInserted);
                    Check(!piece.IsInserted && Vector3.Distance(piece.transform.position,piece.SpawnPosition)<.12f,"part reset "+piece.name);
                }
            }
            var xr = Object.FindObjectOfType<XRInteractionManager>();
            string[] props = {"Prop_BatteryCell","Prop_O2Filter","Prop_SpacePlantBox"};
            string[] sockets = {"Socket_Power","Socket_LifeSupport","Socket_BioLab"};
            string[] buttons = {"Power_Restart_Button","LifeSupport_Restart_Button","BioLab_Launch_Button"};
            for(int i=0;i<3;i++)
            {
                var socket = GameObject.Find(sockets[i]).GetComponent<XRSocketInteractor>();
                var item = GameObject.Find(props[i]).GetComponent<XRGrabInteractable>();
                var button = GameObject.Find(buttons[i]).GetComponent<XRSimpleInteractable>();
                var attach = socket.attachTransform ? socket.attachTransform : socket.transform;
                var rb = item.GetComponent<Rigidbody>();
                if (rb) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.rotation = attach.rotation; }
                item.transform.rotation = attach.rotation;
                yield return null;
                bool accepted=xr.CanSelect((IXRSelectInteractor)socket,(IXRSelectInteractable)item);
                Debug.Log("PATROL canselect "+props[i]+" "+accepted+" angle="+Quaternion.Angle(item.transform.rotation,attach.rotation)+" selected="+item.isSelected+" socketOn="+socket.enabled);
                Check(accepted,"compatible "+props[i]);
                if (!accepted) { Finish(false); yield break; }
                if (rb) rb.position = attach.position;
                item.transform.SetPositionAndRotation(attach.position, attach.rotation);
                yield return new WaitForFixedUpdate();
                xr.SelectEnter((IXRSelectInteractor)socket,(IXRSelectInteractable)item);
                yield return new WaitForSeconds(.08f);
                button.activated.Invoke(new ActivateEventArgs { interactableObject = button });
                yield return null;
                Check(m.FixedCount==i+1,"install "+i);
            }
            Check(m.IsAllFixed && !m.IsMissionComplete && !air.IsMissionUnlocked,"delay result");
            var view = Object.FindObjectOfType<ViewAndReturnDirector>();
            Check(view && !view.SideScreenVisible && !view.PucksVisible,"no reveal before window");
            Check(!ui.ScienceHintVisible && !ui.IsScienceOpen(0) && !ui.IsScienceOpen(1) && !ui.IsScienceOpen(2),"no auto science hint");
            Check(m.CardsRead==0,"no auto science card");
            Check(!m.WindowOpenedThisRun && !m.IsWindowOpening,"window waits for player");
            Check(m.TryOpenWindow() && m.IsWindowOpening,"active open starts shutter");
            Check(!m.TryOpenWindow(),"window opens once per run");
            while(m.IsWindowOpening) yield return null;
            Check(m.WindowOpenedThisRun && air.IsMissionUnlocked,"window fully open unlocks formal EVA");
            if(round==0)
            {
                yield return new WaitForSeconds(3.6f);
                Check(view && view.SideScreenVisible,"side screen after open");
                yield return new WaitForSeconds(3.4f);
                Check(view && view.PucksVisible,"return path after open");
            }
            suit.EquipAllImmediate();
            Check(air.TryStartDepressurize(.08f),"depressurize");
            yield return new WaitForSeconds(.45f);
            Check(air.TryExitToExterior(.03f),"exit");
            yield return new WaitForSeconds(.5f);
            Check(air.IsOutside,"outside");
            if(round==0)
            {
                var s4 = Object.FindObjectOfType<EVAStage4Controller>();
                var rigT = GameObject.Find("VR_Player_Rig")?.transform;
                Check(s4 != null && rigT != null, "stage4 ready");
                if (s4 != null && rigT != null)
                {
                    rigT.position = s4.ArmDockControl.position - Vector3.up * 1.2f + Vector3.forward * .15f;
                    yield return new WaitForSeconds(.3f);
                    Check(!checks.IsCompleted(0), "靠近不自动完成");
                    s4.TryDock();
                    yield return new WaitForSeconds(1.4f);
                    Check(s4.ArmLocked && checks.IsCompleted(0), "arm dock");
                    rigT.position = s4.SolarTarget.position - Vector3.up * 1.2f + Vector3.forward * .15f;
                    yield return new WaitForSeconds(.3f);
                    s4.SelectSolarA();
                    yield return new WaitForSeconds(1.7f);
                    Check(s4.SolarStable && checks.IsCompleted(1), "solar A");
                    rigT.position = s4.ThermalTarget.position - Vector3.up * 1.2f + Vector3.forward * .15f;
                    yield return new WaitForSeconds(.3f);
                    s4.ToggleThermal();
                    yield return new WaitForSeconds(.45f);
                    Check(!checks.IsCompleted(2), "thermal open only");
                    s4.ToggleThermal();
                    yield return new WaitForSeconds(.9f);
                    Check(s4.ThermalDone && checks.IsCompleted(2), "thermal closed");
                }
            }
            Check(air.TryReturnAndRepressurize(.12f,.04f),"reenter");
            yield return new WaitForSeconds(.75f);
            while(m.IsWindowOpening) yield return null;
            Check(m.IsMissionComplete && !suit.IsSuitWorn && air.CurrentState==EVAAirlockState.PressurizedIndoors
                && m.Grade==(round==0?"S":"B") && m.resultPanel.activeSelf,"result "+m.Grade);
            d.transform.SetPositionAndRotation(origin,Quaternion.Euler(0,180,0));
            yield return null;
            yield return null;
            if(round==0) Capture("Report");
            ui.OnClickAssay();
            Check(checks.CompletedCount==0 && !air.IsMissionUnlocked && m.FixedCount==0 && m.CardsRead==0 && !m.resultPanel.activeSelf,"reset");
            Check(!m.WindowOpenedThisRun && !m.IsWindowOpening && m.Diagnosed==0,"window and diagnosis reset");
        }
        air.SetStaffMode(false);
        air.StartQuickEVADemo(.06f,.04f);
        yield return new WaitForSeconds(.35f);
        Check(!air.IsOutside && air.StatusBanner.Contains("工作人员"),"quick demo staff-only");
        air.SetStaffMode(true);
        air.StartQuickEVADemo(.06f,.04f);
        yield return new WaitForSeconds(.8f);
        Check(air.IsOutside && !air.IsMissionUnlocked && air.IsStaffDemo,"demo isolated");
        m.RestartMission();
        Check(!air.IsOutside && !suit.IsSuitWorn && !air.IsMissionUnlocked && !air.IsStaffDemo,"exterior reset");
        m.StartMission();
        m.CompleteBioRepair();m.CompletePowerRepair();m.CompleteLifeRepair();
        while(m.IsWindowOpening) yield return null;
        Check(!m.FullPatrol && m.IsMissionComplete && m.resultPanel.activeSelf,"short route");
        Finish(ok);
    }
    static void Capture(string n)
    {
        if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var cam=Camera.main;
        var old=cam.targetTexture;
        var active=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(960,600,24);
        var tex=new Texture2D(960,600,TextureFormat.RGB24,false);
        try {
            cam.targetTexture=rt;
            cam.Render();
            RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,960,600),0,0);
            tex.Apply();
            var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Docs/verify/dawn_playtest"));
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, n + ".png"), tex.EncodeToPNG());
        } finally {
            cam.targetTexture=old;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(tex);
        }
    }
    static void Finish(bool ok){
        SessionState.SetBool(Key,false);
        EditorApplication.update-=Tick;
        Debug.Log("DAWN PASS="+ok);
        EditorApplication.Exit(ok?0:1);
    }
}
