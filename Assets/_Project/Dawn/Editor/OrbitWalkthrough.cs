using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SpaceStationVR.EVA;
using UnityEngine.XR.Interaction.Toolkit;
using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpaceStationVR.Dawn.EditorTools
{
    // Reproducible views of MainStation. Keep output outside Assets to avoid a refresh on every shot.
    public static class OrbitWalkthrough
    {
        const string Key = "Orbit.Walkthrough";
        public static void Survey()
        {
            if (!Application.isBatchMode) return;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            foreach(var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach(var t in go.GetComponentsInChildren<Transform>(true))
                {
                    int missing=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    if(missing>0) Debug.LogWarning("[Orbit] Missing scripts "+t.name+" ×"+missing+" under "+t.root.name);
                }
            SessionState.SetBool(Key, true);
            Hook();
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            if (!SessionState.GetBool(Key, false)) return;
            EditorApplication.playModeStateChanged -= OnPlay;
            EditorApplication.playModeStateChanged += OnPlay;
        }

        static void OnPlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnPlay;
            SessionState.SetBool(Key, false);
            new GameObject("OrbitSurvey").AddComponent<OrbitSurvey>();
        }
    }

    public sealed class OrbitSurvey : MonoBehaviour
    {
        string dir;
        Transform rig, eye;
        Camera cam;
        EVADesktopPreviewController desktop;
        StationMissionManager mission;
        int failures;
        readonly StringBuilder checks = new StringBuilder();

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;

        void OnLog(string message, string trace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            {
                checks.AppendLine("ERROR  "+message);
                failures++;
            }
        }

        void Check(bool ok,string label)
        {
            checks.AppendLine((ok ? "PASS  " : "FAIL  ")+label);
            if (!ok)
            {
                failures++;
                Debug.Log("[Orbit] FAIL "+label);
            }
        }
        void Finish()
        {
            Debug.Log("[Orbit] checks="+checks.ToString().TrimEnd().Split('\n').Length+" failures="+failures);
            File.WriteAllText(Path.Combine(dir,"results.txt"),checks.ToString());
            int exit=failures==0 ? 0 : 1;
            EditorApplication.delayCall += () => EditorApplication.Exit(exit);
        }

        IEnumerator Start()
        {
            StartCoroutine(Timeout());
            var args = System.Environment.GetCommandLineArgs();
            int id = System.Array.IndexOf(args, "-orbitOut");
            dir = Path.Combine("Builds", "OrbitVerification", id > 0 ? Path.GetFileName(args[id + 1]) : "survey");
            Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(1.4f);
            cam = Camera.main;
            eye = cam.transform;
            rig = GameObject.Find("VR_Player_Rig").transform;
            Shot("wake");
            yield return new WaitForSeconds(6.5f);
            Shot("welcome");
            var patch=FindObjectOfType<OrbitPatch>();
            Check(patch && patch.canvasRenderer.materialCount>0, "mission insignia visible");
            var holo = FindObjectOfType<HoloUIManager>();
            mission=StationMissionManager.Instance;
            desktop=FindObjectOfType<EVADesktopPreviewController>();
            bool guided=args.Contains("-guided");
            bool linked=args.Contains("-flight") && !guided;
            if(args.Contains("-second") && !guided)
            {
                ClickMenu(holo.welcomePanel.transform.Find("Btn_Start").GetComponent<Button>());
                yield return new WaitUntil(()=>mission.IsMissionRunning);
                yield return new WaitForSeconds(.7f);
                holo.GetComponent<OrbitTerminal>().BackToMenu();
                yield return new WaitForSeconds(1.3f);
            }
            int expectedVariant=mission.NextShift;
            ClickMenu(holo.welcomePanel.transform.Find(guided ? "Btn_ShortPatrol":"Btn_Start").GetComponent<Button>());
            yield return new WaitUntil(()=>mission.IsMissionRunning);
            Check(mission.IsMissionRunning && mission.FullPatrol!=guided,"start via EventSystem");
            if (!mission.IsMissionRunning) { Finish(); yield break; }
            yield return new WaitForSeconds(.6f);
            Shot("start");
            var finder=FindObjectOfType<OrbitFinder>();
            finder.Toggle();
            yield return new WaitForSeconds(.2f);
            Check(finder.Navigating,"toggle mission guidance");
            Shot("navigation");
            desktop.SetManual(true);
            yield return null;
            Shot("manual");
            desktop.SetManual(false);
            finder.Toggle();
            Check(finder.Hidden,"quiet navigation");
            Stand(new Vector3(.02f,.11f,-3.96f),new Vector3(0,.05f,2.35f));
            yield return new WaitForSeconds(.22f);
            Shot("return");
            Stand(new Vector3(.01f,.12f,6.8f),new Vector3(0,-.24f,9.2f));
            yield return new WaitForSeconds(.25f);
            Shot("stage");
            Stand(new Vector3(.0f,.15f,3.56f),new Vector3(1.7f,0,4.8f));
            yield return new WaitForSeconds(.27f);
            Shot("hab");
            Stand(new Vector3(.065f,.0f,5.44f),new Vector3(-1f,.06f,5.28f));
            yield return new WaitForSeconds(.28f);
            Shot("galley");
            Stand(new Vector3(.27f,.166f,5.699f),new Vector3(-1.08f,.118f,5.687f));
            yield return new WaitForSeconds(.18f);
            Shot("mess",1920,1080);
            Stand(new Vector3(-.2f,.1f,3.02f),new Vector3(1.46f,.048f,3.014f));
            yield return new WaitForSeconds(.17f);
            Shot("medicine");
            Stand(new Vector3(.2f,.1f,3.02f),new Vector3(-1.46f,-.346f,3.014f));
            yield return new WaitForSeconds(.17f);
            Shot("fitness");
            Stand(new Vector3(.075f,.0f,5.09f),new Vector3(-.03f,-1.28f,2.3f));
            yield return new WaitForSeconds(.17f);
            Shot("passage");
            Stand(new Vector3(.03f,-.18f,8.7f),new Vector3(.0f,.0f,10.34f));
            yield return new WaitForSeconds(.17f);
            Shot("aft");
            Stand(new Vector3(.03f,-.18f,8.7f),new Vector3(1.52f,.0f,8.61f));
            yield return new WaitForSeconds(.17f);
            Shot("dock");
            Stand(new Vector3(.0f,.18f,8.78f),new Vector3(0,1.5f,8.6f));
            yield return new WaitForSeconds(.16f);
            Shot("zenith");
            Stand(new Vector3(-.465f,.091f,8.294f),new Vector3(-1.16f,-.096f,7.512f));
            yield return new WaitForSeconds(.16f);
            Shot("pressure-locked");
            Stand(new Vector3(-.26f,.05f,5.615f),new Vector3(1.12f,-.095f,5.54f));
            yield return new WaitForSeconds(.26f);
            Shot("berth");
            Stand(new Vector3(-.24f,-.04f,-1.6f),new Vector3(1.54f,-.15f,-2.21f));
            yield return new WaitForSeconds(.25f);
            Shot("stores");
            Stand(new Vector3(.0f,.25f,1.9f),new Vector3(0,-.38f,-5.0f));
            yield return new WaitForSeconds(.25f);
            Shot("aisle",1920,1080);
            Stand(new Vector3(0,-.19f,2.2f),new Vector3(0,-.19f,-4f));
            Dump();
            foreach (var st in StationOps.Instance.Stations)
            {
                int i = st.index;
                Vector3 to = i == 0 ? new Vector3(1.44f,-.09f,.53f) :
                             i == 1 ? new Vector3(-1.44f,-.09f,-2.14f) : new Vector3(0,-.38f,-6.75f);
                Vector3 pos = i == 0 ? new Vector3(.12f,.03f,.53f) :
                              i == 1 ? new Vector3(-.12f,.03f,-2.14f) : new Vector3(0,.03f,-5.42f);
                Stand(pos, to);
                yield return new WaitForSeconds(.38f);
                Shot(st.id);
                Stand(pos, st.prop.position);
                yield return new WaitForSeconds(.18f);
                Shot(st.id+"_part");
            }
            Stand(new Vector3(0,0,-3.9f), new Vector3(0,0,-8));
            yield return new WaitForSeconds(.35f);
            Shot("dome");
            Stand(new Vector3(-.25f,.06f,.35f),new Vector3(-1.6f,-.12f,.35f));
            yield return new WaitForSeconds(.27f);
            Shot("flight");
            Stand(new Vector3(0,0,3.75f), new Vector3(0,0,8));
            yield return new WaitForSeconds(.35f);
            Shot("airlock");
            if (args.Contains("-play"))
            {
                foreach (var st in StationOps.Instance.Stations) yield return Station(st,guided);
                Check(mission.IsAllFixed, "three physical repairs");
                if (mission.IsAllFixed)
                {
                    Stand(new Vector3(0,.22f,-5.97f),new Vector3(0,.46f,-8));
                    if (!guided)
                    {
                        var view=PhaseBinder.Instance.View;
                        var plate=GameObject.Find("Dawn_WindowOpenPlate");
                        if (!plate) yield return new WaitForSeconds(1f);
                        plate=GameObject.Find("Dawn_WindowOpenPlate");
                        if (plate)
                        {
                            Stand(new Vector3(-.67f,.1f,-6.18f),plate.transform.position);
                            yield return new WaitForSeconds(.18f);
                            Shot("port-key");
                            Click(plate.transform);
                        }
                        if (!mission.WindowOpenedThisRun)
                            Stand(new Vector3(0,.36f,-6.82f),new Vector3(0,.42f,-8));
                    }
                    yield return new WaitForSeconds(3.5f);
                    Check(mission.WindowFullyOpen,"cupola open");
                    Stand(new Vector3(0,.18f,-5.63f),new Vector3(0,.26f,-8));
                    yield return new WaitForSeconds(.15f);
                    Shot("view");
                    Stand(new Vector3(0,.43f,-6.45f),new Vector3(0,.44f,-8f));
                    yield return new WaitForSeconds(.16f);
                    Shot("vista",1920,1080);
                    if (!guided)
                    {
                        var rec=FindObjectOfType<OrbitRecorder>();
                        if (!rec.Photograph)
                        {
                            Stand(new Vector3(0,.29f,-6.16f),rec.Target);
                            rec.RequestCapture();
                            yield return new WaitForSeconds(.5f);
                            Shot("focus");
                            float photoEnd=Time.time+1.8f;
                            while(!rec.Photograph && Time.time<photoEnd) yield return null;
                        }
                        Check(rec.Photograph && mission.Shift.FieldRecord,"science observation saved");
                        yield return new WaitForSeconds(3.5f);
                        Shot("wing-briefing");
                        Stand(new Vector3(.45f,.31f,-6.32f),new Vector3(1.617f,.315f,-7.431f));
                        yield return new WaitForSeconds(.24f);
                        Shot("eva-brief");
                        if(linked)
                        {
                            Check(mission.Shift.Variant==expectedVariant,"mission variant "+expectedVariant);
                            yield return Airlock();
                            if(FindObjectOfType<EVAAirlockSequence>().IsOutside)
                                yield return SpaceStationVR.EVA.EditorTools.Stage4QuickVerify.ContinueFlight(dir,Check);
                            Check(mission.IsMissionComplete && mission.CheckpointsCompleted==3 &&
                                mission.Shift.SolarVerified && mission.Shift.ThermalVerified,"3/3 continuous arrival");
                        }
                        else if(args.Contains("-sign"))
                        {
                            // Isolate the report without claiming to have flown an exterior mission.
                            mission.FinishReturn(0f);
                            yield return new WaitForSeconds(.4f);
                        }
                    }
                }
            }
            if((args.Contains("-sign") || linked) && mission.IsMissionComplete)
                yield return Review(holo,guided);
            Debug.Log("[Orbit] survey finished " + dir);
            Finish();
        }

        IEnumerator Airlock()
        {
            var hatch=FindObjectOfType<EVAAirlockSequence>();
            var suit=FindObjectOfType<EVASuitController>();
            var equipment=GameObject.Find("EVA_Suit_Equip_Trigger").transform;
            var helm=GameObject.Find("EVA_Helmet_Prop").transform;
            var depress=GameObject.Find("EVA_Btn_Depressurize").transform;
            Check(hatch.HatchTravel==0,"pressure hatch sealed indoors");
            Check(hatch.IsMissionUnlocked && !suit.IsSuitWorn && !suit.IsHelmetOn,"formal unlock after window");
            Stand(new Vector3(0,-.13f,8.79f),new Vector3(0,.07f,7.43f));
            yield return new WaitForSeconds(.55f);
            Shot("prep");
            Stand(new Vector3(.21f,-.12f,8.47f),equipment.position);
            yield return new WaitForSeconds(.31f);
            Shot("suit");
            Click(equipment);
            yield return new WaitForSeconds(1.2f);
            Check(suit.IsSuitWorn && !suit.IsHelmetOn,"suit worn separately");
            Stand(new Vector3(.25f,.27f,8.41f),helm.position);
            yield return new WaitForSeconds(.34f);
            Shot("helmet");
            if(Environment.GetCommandLineArgs().Contains("-orbitR13XRAirlock"))
            {
                var cue=hatch.HelmetWearControl;
                var aim=OrbitAirlockXRCheck.CuePoint(cue,new Vector2(.86f,-.66f));
                Check(OrbitAirlockXRCheck.PressControl(cue,aim,aim-cue.forward*.63f+cue.right*.21f-cue.up*.13f,false),
                    "left tracked XRI ray clicks the oblique helmet cue edge");
            }
            else Click(helm);
            yield return new WaitForSeconds(.7f);
            Check(suit.IsHelmetOn,"helmet latched");
            Stand(new Vector3(-.38f,.14f,8.34f),new Vector3(-1.21f,-.072f,7.5f));
            yield return new WaitForSeconds(.38f);
            Shot("pressure");
            Click(depress);
            yield return new WaitForSeconds(.65f);
            Check(hatch.CurrentState==EVAAirlockState.Depressurizing,"pressure sequence started");
            Shot("pressure-fall");
            float end=Time.time+25f;
            while(Time.time<end && hatch.CurrentState==EVAAirlockState.Depressurizing) yield return null;
            Check(hatch.CurrentState==EVAAirlockState.DepressurizedIndoors,"pressure released");
            if(hatch.CurrentState!=EVAAirlockState.DepressurizedIndoors) yield break;
            var hatchButton=GameObject.Find("EVA_ExitControl").transform;
            Stand(new Vector3(0,.28f,8.74f),hatchButton.position);
            yield return new WaitForSeconds(.45f);
            Shot("ladder");
            Check(hatch.HatchTravel>.999f,"visible hatch fully opened after pressure release");
            bool useTracked=Environment.GetCommandLineArgs().Contains("-orbitR13XRAirlock");
            if(useTracked)
            {
                var aim=OrbitAirlockXRCheck.CuePoint(hatchButton,new Vector2(-.88f,.80f));
                Check(OrbitAirlockXRCheck.PressControl(hatchButton,aim,aim-hatchButton.forward*.77f+hatchButton.right*.28f-hatchButton.up*.15f,true),
                    "right tracked XRI ray clicks the oblique exit plaque edge");
            }
            else Click(hatchButton);
            float crossBy=Time.time+12f;
            while(!hatch.IsOutside && Time.time<crossBy) yield return null;
            var action=OrbitTraverse.Current;
            Check(hatch.IsOutside && action && action.Steps==3 && !action.Ascending &&
                FindObjectOfType<EVASpaceLocomotion>().IsExteriorActive && FindObjectOfType<EVASafetyTether>().IsTetherActive,
                (useTracked?"right XRI":"desktop ray")+" crossed hatch, three ladder grips, locomotion and safety line active");
        }

        IEnumerator Review(HoloUIManager holo,bool guided)
        {
            yield return new WaitForSeconds(.23f);
            int next=mission.NextShift;
            var log=holo.GetComponent<OrbitTerminal>();
            var panel=holo.resultPanel.transform;
            var rec=FindObjectOfType<OrbitRecorder>();
            Check(log && log.Signed && log.DisplaysPhoto!=guided,"report photo and signature");
            if(!log || !log.Signed) yield break;
            Stand(panel.position-panel.forward*1.43f,panel.position);
            yield return new WaitForSeconds(.23f);
            Shot("report");
            ClickMenu(panel.Find("Btn_ReportStudy").GetComponent<Button>());
            yield return new WaitForSeconds(.22f);
            var study=panel.Find("Study").GetComponent<OrbitReview>();
            int count=3+(mission.Shift.SolarVerified?1:0)+(mission.Shift.ThermalVerified?1:0);
            for(int i=0;i<count;i++)
            {
                Check(study.isActiveAndEnabled && study.Topic==i,"experiment "+i);
                if(!study.isActiveAndEnabled) yield break;
                var reading=study.Lesson;
                var wrong=study.transform.Find("Answer"+((reading.Answer+1)%study.OptionCount)).GetComponent<Button>();
                var right=study.transform.Find("Answer"+reading.Answer).GetComponent<Button>();
                ClickMenu(wrong);
                yield return new WaitForSeconds(.15f);
                Check(!mission.Shift.Studied(i),"retry offered "+i);
                Shot("retry"+i);
                ClickMenu(right);
                yield return new WaitForSeconds(.17f);
                Check(mission.Shift.Studied(i) && !right.interactable,"understood "+i);
                Shot("study"+i);
                var nextKey=study.transform.Find("Next").GetComponent<Button>();
                Check(nextKey.GetComponentInChildren<TMPro.TMP_Text>().text==(i+1<count?"下一题":"返回"),"experiment next label "+i);
                ClickMenu(nextKey);
                yield return new WaitForSeconds(.16f);
            }
            Check(!study.isActiveAndEnabled,"last lesson returns to report");
            Check(mission.Shift.Mastered==count && mission.CardsRead==3,"science tally distinct");
            Shot("signed");
            ClickMenu(panel.Find("Btn_Menu").GetComponent<Button>());
            yield return new WaitForSeconds(.6f);
            Check(!mission.IsMissionRunning && !mission.Shift.FieldRecord && !rec.Photograph && mission.Shift.Mastered==0 &&
                holo.welcomePanel.activeInHierarchy, "mode menu and privacy");
            Shot("replay");
            ClickMenu(holo.welcomePanel.transform.Find("Btn_Start").GetComponent<Button>());
            yield return new WaitForSeconds(.24f);
            Check(mission.FullPatrol && mission.Shift.Variant==next && !mission.IsAllFixed &&
                !mission.WindowOpenedThisRun && mission.Shift.HandledMask==0,"clean second round");
        }

        void ClickMenu(Button button)
        {
            var es=EventSystem.current;
            var p=new PointerEventData(es)
            {
                position=cam.WorldToScreenPoint(button.transform.position),
                button=PointerEventData.InputButton.Left,clickCount=1,eligibleForClick=true
            };
            var hits=new System.Collections.Generic.List<RaycastResult>();
            es.RaycastAll(p,hits);
            var handler=hits.Select(hit=>ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject))
                .FirstOrDefault(go=>go);
            Check(handler==button.gameObject,"menu hit "+button.name+" got "+(handler?handler.name:"none"));
            if (handler==button.gameObject) ExecuteEvents.Execute(handler,p,ExecuteEvents.pointerClickHandler);
        }

        void Click(Transform t)
        {
            var col=t.GetComponent<Collider>();
            Vector3 world=col?col.bounds.center:t.position;
            var v=cam.WorldToViewportPoint(world);
            if (v.z<=0 || v.x<=.01f || v.x>=.99f || v.y<=.01f || v.y>=.99f)
                eye.rotation=Quaternion.LookRotation(world-eye.position);
            Physics.SyncTransforms();
            bool hit=desktop.TryDispatchRay(cam.WorldToScreenPoint(world));
            var actual=desktop.HoveredColliderForTests;
            Check(hit && actual && (actual.transform==t || actual.transform.IsChildOf(t)) && !desktop.LastActionBlockedByReach,
                "ray "+t.name+" hit "+(actual?actual.name:"none")+" distance="+Vector3.Distance(world,eye.position).ToString("F2")+
                " blocked="+desktop.LastActionBlockedByReach);
        }

        IEnumerator Station(StationOps.StationView st, bool guided)
        {
            int i=st.index;
            string id=st.id;
            var deck=st.console;
            var shift=mission.Shift;
            Vector3 at = i==0 ? new Vector3(.34f,-.12f,.32f) :
                i==1 ? new Vector3(-.3f,-.12f,-2.27f) : new Vector3(0,-.09f,-5.64f);
            Vector3 to = i==0 ? new Vector3(1.4f,-.08f,.32f) :
                i==1 ? new Vector3(-1.36f,-.08f,-2.27f) : new Vector3(0,-.23f,-6.7f);
            Stand(at,to);
            yield return new WaitForSeconds(.4f);
            Click(deck.Key(0));
            yield return new WaitForSeconds(.25f);
            Check(deck.LessonOpen,id+" lesson");
            Shot(id+"_lesson");
            Click(deck.Key(1));
            yield return new WaitForSeconds(.2f);
            Click(deck.Key(1));
            yield return new WaitForSeconds(.22f);
            Check(Vector3.Distance(eye.position,st.prop.position)<.85f && !st.standby && !st.socket.hasSelection,id+" recalled without auto-insertion");
            Shot(id+"_recall");
            Click(st.prop);
            yield return new WaitForSeconds(.28f);
            Check(desktop.HeldProp && desktop.HeldProp.transform==st.prop,id+" grabbed");
            Shot(id+"_held");
            File.AppendAllText(Path.Combine(dir,"poses.txt"),id+" hold rot "+(Quaternion.Inverse(eye.rotation)*st.prop.rotation).eulerAngles+"\n");
            Click(st.socket.transform);
            yield return new WaitForSeconds(.38f);
            Check(st.standby && st.repair.IsModuleInserted && !st.completed,id+" inserted");
            Shot(id+"_in");
            var atSocket=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
            File.AppendAllText(Path.Combine(dir,"poses.txt"),id+" socket "+atSocket.position+" rot "+atSocket.rotation.eulerAngles+
                " installed "+st.prop.position+" rot "+st.prop.rotation.eulerAngles+
                " center "+st.prop.GetComponent<BoxCollider>().center+" size "+st.prop.GetComponent<BoxCollider>().size+"\n");
            if (!st.standby) yield break;
            if (!guided)
            {
                Click(st.restart.transform);
                yield return new WaitForSeconds(.5f);
                Check(!st.completed && !st.repair.OperationReady && !st.extra.animating,id+" rejects uncalibrated start");
                if(i==0)
                {
                    Click(deck.Key(System.Environment.GetCommandLineArgs().Contains("-earth")?1:2));
                }
                else if(i==1)
                {
                    Click(deck.Key(1));
                    yield return new WaitForSeconds(1.9f);
                    Check(shift.TestComplete && !shift.Ventilated,id+" wrong split rejected");
                    Shot("air-imbalance");
                    int steps=Mathf.Abs(shift.Demand-shift.AirLeft);
                    for(int k=0;k<steps;k++)
                    {
                        Click(deck.Key(shift.AirLeft<shift.Demand?0:2));
                        yield return new WaitForSeconds(.19f);
                    }
                    Click(deck.Key(1));
                    yield return new WaitForSeconds(1.9f);
                    Check(shift.Ventilated,id+" correct split tested");
                }
                else
                {
                    if (shift.Water<shift.Low)
                    {
                        Click(deck.Key(1));
                        yield return new WaitForSeconds(2.1f);
                        Shot("water-filling");
                        Check(shift.Pumping && shift.Water>30,id+" pumping");
                        Click(deck.Key(1));
                        yield return new WaitForSeconds(.2f);
                    }
                    for(int k=0;k<18 && !shift.Irrigated;k++)
                    {
                        Click(deck.Key(shift.Water<shift.Low?2:0));
                        yield return new WaitForSeconds(.18f);
                    }
                }
                yield return new WaitForSeconds(.38f);
                Check(shift.Ready(i),id+" calibration valid");
                Shot(id+"_ready");
            }
            Click(st.restart.transform);
            yield return new WaitForSeconds(.85f);
            if(!guided && i>0)
            {
                Check(st.extra.done && st.repair.OperationReady && !st.completed,id+" intermediate verification");
                Click(st.restart.transform);
                yield return new WaitForSeconds(.35f);
            }
            Check(st.completed && st.repair.HasRepairedThisRound,id+" online");
            Shot(id+"_done");
            if(!guided && i==2 && !shift.EarthMission)
            {
                var rec=FindObjectOfType<OrbitRecorder>();
                Stand(new Vector3(.36f,-.24f,-5.86f),rec.Target);
                rec.RequestCapture();
                yield return new WaitForSeconds(.48f);
                Shot("plants");
                yield return new WaitForSeconds(.82f);
                Check(rec.Photograph && shift.FieldRecord,"plant observation");
                Shot("nursery");
            }
        }

        IEnumerator Timeout()
        {
            yield return new WaitForSecondsRealtime(330f);
            Debug.LogError("[Orbit] timeout");
            EditorApplication.Exit(2);
        }

        void Stand(Vector3 from, Vector3 to)
        {
            rig.position += from - eye.position;
            eye.rotation = Quaternion.LookRotation(to - eye.position, Vector3.up);
            Physics.SyncTransforms();
        }

        void Dump()
        {
            var s = new StringBuilder();
            s.AppendLine("rig " + rig.position + " eye " + eye.position + " fov " + cam.fieldOfView);
            foreach (var st in StationOps.Instance.Stations)
            {
                s.AppendLine(st.id + " part " + st.prop.position + " socket " + st.socket.transform.position + " restart " + st.restart.transform.position + " extra " + st.extra.interactable.transform.position);
            }
            foreach (var t in FindObjectsOfType<Transform>(true).OrderBy(x => x.name))
            {
                if(t.TryGetComponent<OrbitGauge>(out var gauge)) s.AppendLine("Gauge triangles "+gauge.canvasRenderer.materialCount+" visible="+gauge.IsActive());
                if(t.name.StartsWith("Prop_") && t.TryGetComponent<Collider>(out var hitbox)) s.AppendLine("Grab "+t.name+" type "+hitbox.GetType().Name+" scale "+t.lossyScale);
                var r = t.GetComponent<Renderer>();
                var c = t.GetComponent<Collider>();
                var l = t.GetComponent<Light>();
                var cv = t.GetComponent<Canvas>();
                if (!r && !c && !cv && !l) continue;
                s.Append(t.gameObject.activeInHierarchy ? " " : "-").Append(t.name).Append(" @").Append(t.position.ToString("F3"));
                if (r) s.Append(r.enabled?" R ":" Hidden ").Append(r.bounds.center.ToString("F3")).Append(" + ").Append(r.bounds.size.ToString("F3")).Append(" ").Append(r.sharedMaterial ? r.sharedMaterial.name : "-");
                if (c) s.Append(" C ").Append(c.bounds.center.ToString("F3")).Append(" + ").Append(c.bounds.size.ToString("F3"));
                if (l) s.Append(" L ").Append(l.intensity).Append(" r ").Append(l.range);
                if (cv) s.Append(" UI ").Append(t.forward).Append(" ").Append(t.lossyScale.ToString("F5"));
                s.AppendLine(" in " + (t.parent ? t.parent.name : "scene"));
            }
            File.WriteAllText(Path.Combine(dir, "bounds.txt"), s.ToString());
        }

        void Shot(string name, int w = 1280, int h = 720)
        {
            Canvas.ForceUpdateCanvases();
            var target = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
            var before = cam.targetTexture;
            var active = RenderTexture.active;
            var texture = new Texture2D(w,h,TextureFormat.RGB24,false);
            var aspect = cam.aspect;
            try
            {
                cam.targetTexture = target;
                cam.aspect = w/(float)h;
                cam.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,w,h),0,0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = before;
                cam.aspect = aspect;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Destroy(texture);
            }
        }
    }
}