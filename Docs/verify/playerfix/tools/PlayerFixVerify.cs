using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceStationVR.EVA;
using SpaceStationVR.EVA.EditorTools;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceStationVR.PlayerFix
{
    /// <summary>玩家实测修复回归：真实相机视线 + 桌面射线点击穿服/戴盔/泄压/出舱，并输出同视角截图。</summary>
    [InitializeOnLoad]
    public static class PlayerFixVerify
    {
        const string Armed = "[PFV] Armed";
        static IEnumerator active;
        static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        static double started;
        static float waitGame;
        static readonly StringBuilder report = new StringBuilder();
        static readonly List<string> shots = new List<string>();
        static string outDir;
        static int pass, fail;

        static Camera cam;
        static Transform rig;
        static EVAAirlockSequence airlock;
        static EVASuitController suit;
        static StationMissionManager mission;
        static EVADesktopPreviewController desktop;
        static EVASpaceLocomotion loco;
        static StationMicroGravityPlayer mover;

        static PlayerFixVerify()
        {
            EditorApplication.playModeStateChanged += OnPlay;
        }

        public static void BatchRun()
        {
            EditorSceneManager.OpenScene(EVASpacewalkBuilder.MainScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Armed, true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlay(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Armed, false))
            {
                SessionState.SetBool(Armed, false);
                active = Run();
                started = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Pump;
                EditorApplication.update += Pump;
            }
        }

        static void Pump()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Pump; return; }
            if (EditorApplication.timeSinceStartup - started > 240) { Finish(1); return; }
            if (waitGame > 0)
            {
                if (Time.time < waitGame) return;
                waitGame = -1;
            }
            try
            {
                var cur = stack.Count > 0 ? stack.Peek() : active;
                if (cur == null || !cur.MoveNext())
                {
                    if (stack.Count > 0) { stack.Pop(); return; }
                    active = null;
                    Finish(fail > 0 ? 1 : 0);
                    return;
                }
                if (cur.Current is IEnumerator nested) { stack.Push(nested); return; }
                if (cur.Current is float f) waitGame = Time.time + f;
            }
            catch (Exception e)
            {
                report.AppendLine("EXCEPTION " + e);
                active = null;
                stack.Clear();
                Finish(1);
            }
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Pump;
            Directory.CreateDirectory(outDir);
            report.AppendLine();
            report.AppendLine("RESULT pass=" + pass + " fail=" + fail + " exit=" + code);
            report.AppendLine("SHOTS " + string.Join(",", shots));
            File.WriteAllText(Path.Combine(outDir, "PlayerFixVerifyResult.txt"), report.ToString());
            Debug.Log("[PFV] " + report);
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }

        static void Check(bool ok, string label)
        {
            if (ok) pass++; else fail++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + label);
        }

        static IEnumerator Run()
        {
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Docs", "verify", "playerfix");
            Directory.CreateDirectory(outDir);
            yield return 4.0f;

            cam = Camera.main;
            var rigGo = GameObject.Find("VR_Player_Rig");
            rig = rigGo ? rigGo.transform : null;
            var eva = GameObject.Find("EVA_SystemRoot");
            if (eva)
            {
                airlock = eva.GetComponent<EVAAirlockSequence>();
                suit = eva.GetComponent<EVASuitController>();
                loco = eva.GetComponent<EVASpaceLocomotion>();
            }
            mission = UnityEngine.Object.FindObjectOfType<StationMissionManager>();
            desktop = UnityEngine.Object.FindObjectOfType<EVADesktopPreviewController>();
            mover = UnityEngine.Object.FindObjectOfType<StationMicroGravityPlayer>();
            if (mover) mover.enabled = false;
            if (desktop) desktop.enabled = false;
            Check(cam && rig && airlock && suit && mission, "运行场景引用就绪");
            if (!cam || !rig || !airlock || !suit || !mission) yield break;

            // 玩家实际入口：全息终端上的“完整巡检”按钮。
            var holo = UnityEngine.Object.FindObjectOfType<HoloUIManager>();
            var startButton = holo != null && holo.welcomePanel != null
                ? holo.welcomePanel.transform.Find("Btn_Start")?.GetComponent<Button>() : null;
            Check(startButton != null, "全息终端完整巡检按钮存在");
            if (startButton != null) startButton.onClick.Invoke();
            yield return .8f;
            Check(mission.IsMissionRunning && mission.FullPatrol, "玩家点击完整巡检后任务启动");
            var voice = SpaceStationVR.Dawn.FlightControlVoice.Instance;
            if (voice != null) voice.SetSubtitlesVisible(false);

            // 1. 开窗前：同一机位（穹顶）
            yield return View(new Vector3(0f, -1.55f, -6.70f), new Vector3(0f, 0.10f, -8.20f));
            Shot("v01_window_closed");
            Check(!mission.WindowFullyOpen, "开窗前遮光板保持关闭");
            yield return View(new Vector3(0.30f, -1.55f, -5.85f), new Vector3(0.45f, -0.30f, -6.72f));
            Shot("v01b_bio_box");

            // 2. 气闸回望走廊（玩家截图 P4 同机位）
            yield return View(new Vector3(0f, -1.55f, 9.35f), new Vector3(0f, -0.15f, 7.45f));
            Shot("v01c_airlock_back");

            // 3. 无服状态：控制台只给短前置
            yield return View(new Vector3(0f, -1.55f, 8.25f), new Vector3(-1.22f, -0.45f, 7.55f));
            Shot("v02_console_no_suit");
            Check(airlock.ConsoleStatus.Contains("舱外服"), "无服时显示缺少舱外服");
            bool clicked = ClickAt("泄压按钮(未穿服)", airlock.DepressurizeButtonTransform.position);
            yield return .4f;
            Check(!clicked || airlock.CurrentState == EVAAirlockState.PressurizedIndoors, "未穿服泄压被挡住");
            Check(airlock.ConsoleStatus.Contains("舱外服"), "拒绝后仍是短前置");

            // 3. 玩家射线穿服 + 戴盔
            var suitGo = GameObject.Find("EVA_Suit_Display");
            Check(suitGo != null, "整备架舱外服存在");
            if (suitGo != null)
            {
                yield return View(new Vector3(0f, -1.55f, 8.00f), suitGo.transform.position + new Vector3(0f, 0.25f, 0f));
                ClickAt("舱外服", suitGo.transform.position + new Vector3(0f, 0.25f, 0f));
                yield return .5f;
            }
            Check(suit.IsSuitWorn, "玩家射线点击后穿上舱外服");

            var helmetGo = GameObject.Find("EVA_Helmet_Prop");
            if (helmetGo != null)
            {
                yield return View(new Vector3(0f, -1.55f, 8.00f), helmetGo.transform.position);
                ClickAt("头盔", helmetGo.transform.position);
                yield return .5f;
            }
            Check(suit.IsHelmetOn, "玩家射线点击后戴上头盔");
            yield return View(new Vector3(0f, -1.55f, 8.25f), new Vector3(-1.22f, -0.45f, 7.55f));
            Shot("v03_console_missing_repair");
            Check(airlock.ConsoleStatus.Contains("维修"), "未维修时显示缺少维修");

            // 4. 穿服俯视：只显示小电控台
            yield return View(new Vector3(0f, -1.55f, 8.80f), new Vector3(0f, -1.2f, 8.20f));
            Shot("v04_chest_down");
            var chest = GameObject.Find("EVA_FP_ChestDCM_Root");
            Check(chest != null && chest.transform.localScale.x < .8f, "胸前电控台已缩小");
            yield return View(new Vector3(0f, -1.55f, 8.80f), new Vector3(0f, -0.2f, 7.20f));
            Shot("v05_chest_forward");
            Check(chest == null || !chest.activeInHierarchy, "平视时电控台不挡视线");

            // 5. 完成三站 + 开窗
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            float t = 0f;
            // 玩家按原流程走到穹顶、面向舷窗；ViewAndReturnDirector 在 0.55s 驻留后开窗。
            yield return View(new Vector3(0f, -1.55f, -6.70f), new Vector3(0f, 0.10f, -8.20f));
            t = 0f;
            while (!mission.WindowFullyOpen && t < 14f) { t += .15f; yield return .15f; }
            Check(mission.WindowFullyOpen, "穹顶驻留后舷窗开启");
            Shot("v06_window_open");
            yield return .4f;

            // 6. 开窗后：控制台就绪
            yield return View(new Vector3(0f, -1.55f, 8.25f), new Vector3(-1.22f, -0.45f, 7.55f));
            Shot("v07_console_ready");
            Check(airlock.ConsoleStatus.Contains("就绪") || airlock.ConsoleStatus.Contains("泄压"), "开窗后显示可泄压");
            Check(airlock.DepressurizeButtonTransform != null, "泄压按钮可定位");

            // 7. 玩家射线泄压
            clicked = ClickAt("泄压按钮", airlock.DepressurizeButtonTransform.position);
            t = 0f;
            while (airlock.CurrentState == EVAAirlockState.PressurizedIndoors && t < 3f) { t += .1f; yield return .1f; }
            Check(airlock.CurrentState == EVAAirlockState.Depressurizing, "玩家射线启动泄压");
            t = 0f;
            while (airlock.CurrentState != EVAAirlockState.DepressurizedIndoors && t < 8f) { t += .2f; yield return .2f; }
            Check(airlock.CurrentState == EVAAirlockState.DepressurizedIndoors, "泄压到 0 kPa");
            yield return View(new Vector3(0f, -1.55f, 8.25f), new Vector3(-1.22f, -0.45f, 7.55f));
            Shot("v08_console_vacuum");
            Check(airlock.ConsoleStatus.Contains("出舱"), "真空后控制台指向出舱口");

            // 8. 抬头看门口方向 + 射线出舱
            yield return View(new Vector3(0f, -1.55f, 8.55f), new Vector3(0f, 1.15f, 8.45f));
            Shot("v09_exit_cue");
            var exitGo = GameObject.Find("EVA_ExitControl");
            Check(exitGo != null, "出舱口可点击面存在");
            bool exitClicked = false;
            if (exitGo != null)
            {
                exitClicked = ClickAt("出舱口", exitGo.transform.position);
                t = 0f;
                while (!airlock.IsOutside && t < 3f) { t += .1f; yield return .1f; }
            }
            if (!airlock.IsOutside)
            {
                var ladder = GameObject.Find("EVA_Airlock_Ladder");
                if (ladder != null)
                {
                    yield return View(new Vector3(0f, -1.55f, 7.70f), ladder.transform.position);
                    ClickAt("爬梯", ladder.transform.position);
                }
            }
            t = 0f;
            while (!airlock.IsOutside && t < 8f) { t += .2f; yield return .2f; }
            Check(airlock.IsOutside, "玩家操作完成出舱（exitClick=" + exitClicked + "）");
            yield return 1.2f;
            Shot("v10_exterior");
            Check(loco != null && loco.IsExteriorActive, "舱外移动激活");

            report.AppendLine("ConsoleStatus=" + airlock.ConsoleStatus + " state=" + airlock.CurrentState);
        }

        static IEnumerator View(Vector3 rigPos, Vector3 lookAt)
        {
            if (!cam || !rig) yield break;
            rig.position = rigPos;
            yield return null;
            Vector3 p = cam.transform.position;
            Vector3 d = lookAt - p;
            if (d.sqrMagnitude > 1e-5f)
                cam.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            yield return null;
            yield return null;
        }

        static bool ClickAt(string label, Vector3 world)
        {
            if (desktop == null || cam == null) return false;
            Vector3 p = cam.transform.position;
            Vector3 d = world - p;
            if (d.sqrMagnitude > 1e-5f)
                cam.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            Vector3 screen = cam.WorldToScreenPoint(world);
            float sw = Mathf.Max(1, cam.pixelWidth);
            float sh = Mathf.Max(1, cam.pixelHeight);
            if (screen.z <= 0f || screen.x < 0 || screen.x > sw || screen.y < 0 || screen.y > sh)
            {
                report.AppendLine("CLICK " + label + " offscreen at " + screen.ToString("F0") + " px=" + sw + "x" + sh);
                return false;
            }
            bool ok = desktop.TryAimAndDispatch(world);
            report.AppendLine("CLICK " + label + " ok=" + ok + " blocked=" + desktop.LastActionBlockedByReach
                + " reason=" + desktop.LastBlockReason + " dist=" + Vector3.Distance(p, world).ToString("F2"));
            return ok && !desktop.LastActionBlockedByReach;
        }

        static void Shot(string name)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            rt.Release();
            UnityEngine.Object.Destroy(rt);
            shots.Add(name);
            report.AppendLine("SHOT " + name + " cam=" + cam.transform.position.ToString("F2"));
        }
    }
}

