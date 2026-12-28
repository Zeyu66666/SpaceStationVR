# 《星穹巡检官 / 追光任务》阶段一总结报告与下阶段升级蓝图（新会话接力文档）

> **当前交付基线**：`Builds/StarPatrol_1216Look_HUD_ArmFix_08/SpaceStationVR.exe`  
> **对照原版基线**：`Builds/StarPatrol_Science_1216/SpaceStationVR.exe`（原样保留未改动）  
> **验收记录**：`Builds/StarPatrol_1216Look_HUD_ArmFix_08/Validation/1216_150719/events.txt`（**211/211 PASS，0 FAIL，0 运行时错误/异常**）  
> **目标真机平台**：PICO Neo 3（Android ARM64 / Multiview Single-Pass Stereo / 72Hz），现阶段暂无真机，采用 Windows x64 桌面预览 + 211 项 `OrbitPilot` 自动化回归 + 独立视觉审查闭环推进。

---

## 一、阶段一完成摘要

阶段一经过全面诊断、HUD 重制、审美回归 `1216` 写实摄影风格、攀爬大臂与腕环解剖精修、以及舱外空闲手防穿帮共 8 轮闭环迭代，最终产出 `_08` 版本并通过双独立视觉质检 **UNCONDITIONAL PASS**：

1. **PICO Single-Pass 安全的航天光学 HUD 重制（100% 零深度穿模）**
   - 新增立体安全叠加着色器：`Assets/_Project/Dawn/Resources/Orbit/VisorUIOverlay.shader`（`Overlay+20` / `ZTest Always` / `UNITY_VERTEX_OUTPUT_STEREO`）与 `VisorTMPOverlay.shader`（`Overlay+25`，兼容中文字体 `TMP_SubMeshUI`）。
   - 重构 `FlightPanel.cs`（`OpticalFrame` + `MakeVisorOverlay`，同步切换 UI 层避免 `Orbit_StillCamera` 拍进 HUD）、`OrbitView.cs`、`FlightVisor.cs`（左上 `LIFE // 生命保障` 与右上 `EVA // 环境状态` 精密遥测卡，针对线性色彩空间优化深海蓝底背 `0.935` 与亮底微标题对比度）、`EVAWristAndHelmetHUD.cs`（VR 舒适汇聚深度 `1.22 m` + 中心 60% 菲涅尔安全区；桌面抬腕右移避开热控按钮）、`FlightControlVoice.cs` + `StationOps.cs`（单行顶置飞控条 + 完成清屏）、`OrbitFieldNotes.cs`、`OrbitFinder.cs`、`FlightManual.cs`（底背 `0.955` / 按键胶囊 `0.97` 防亮白机柜透底）、`OrbitPlot.cs`（`ORB-CAM 50MM F/2.8` 轨道取景器，拍照隐藏双手）、`Stage5UIPolish.cs`。
2. **攀爬大臂 IK、同轴气密腕环与舱外防穿模（`Assets/_Project/Dawn/Orbit/OrbitCrew.cs`）**
   - 俯身攀爬肩颈基准从 `0.065 m` 下沉至解剖锁骨高度 `0.145 m`；大臂/小臂轴向缩放锁定 `[0.82, 1.14]`。
   - 用低位外展肘部极向量替代朝天 `+grip.normal`，并用 `closeIn = Clamp01(1 - standOff / 0.124)` 门控腕轴对齐，保证伸手不顶角、握持 `WristBend <= 17.8° < 22°` 与 `17.67–17.71 mm` 精确接触间隙。
   - 用 `Quaternion.FromToRotation(uDir, fDir) * upperFront` 沿肘铰链做平行输运，消除 90° 曲肘接缝奇点跳变。
   - 根治伸手 80° 折腕脱节（内腕柱探出）：伸手阶段用 `reachRot` 保持手套与小臂同轴，在离杆 ~`50 mm` 前通过 `SmoothStep(0, 1, InverseLerp(0, 0.55, closeIn))` 平滑过渡到 `RailPose`；为桌面非锁止手加装 `<= 12°`（舱外服）/ `<= 18°`（舱内服）气密腕环折角硬上限（不影响 VR 追踪手柄）。
   - `ProtectGlove` 缓存并剥离 `Orbit_` 前缀，对空闲手自动避让 `Orbit_RelayPod`（中继箱与拱形线缆）、滑行态 `Orbit_Hold01–12`（扶手端块）与 `Stage5Strut`（控制台斜撑，沿视平面外下方向侧移避免压近镜头），达成 19/19 腕环 + 肘部 + 避让全通过。
3. **100% 保留并锁定 `1216` 写实摄影画质**
   - 按玩家审美偏好完整还原 `URP-Renderer.asset`、`StationLightingAtmosphere.cs`、`StationMissionManager.cs`、`FlightFinish.shader`、`OrbitalHorizon.shader`、`MuseumPBRTextureGenerator.cs`（并通过 `Phase1AssetRefresh.Restore1216` 还原锻金 MLI 与深空星空贴图/材质）、`EVAOverlayVignette.shader` 与 `EVAScreenFader.cs`（关闭无用全屏头盔暗边/金膜叠加层以节省 PICO 填充率）。
4. **修复高影响非美术硬 Bug**
   - `EVAAudioAtmosphere.cs`：豁免头盔内 `FlightControlVoice`，修复真空中 5 条舱外教学语音被静音的 Bug。
   - `EVAStage4Controller.cs`：远距（`>= 3.2 m`）控制台保持刚体固定，近距锁定零横滚（`euler.z = 0`）防 VR 眩晕。
   - `Stage5ArtDirector.cs` & `OrbitHardware.cs`：睡舱/气闸加 `OrbitHabitat` 防冲突守卫；隐藏走廊漂浮杂物（顶部工具棒、悬浮苹果、悬浮蓝笔）。
   - `OrbitTruss.cs`、`OrbitConsole.cs`、`OrbitMenuViews.cs`：统一 01–08 纵杆轴向；修正手动拖杆按钮标签与图标；修复主菜单设置/退出错配图标。
   - `StationQualityProfile.cs`：修复 PCVR 双倍超采样隐患（`eyeTextureResolutionScale` × `urp.renderScale`）。

---

## 二、新会话执行铁律（不可破坏的 4 条红线）

1. **严守 `1216` 写实摄影美术风格**：绝对不要强行开启过饱和 ACES 滤镜、浓重 Bloom 或游戏感暗角；任何视觉增强都必须服从“真实 NASA 航天器摄影质感、精致克制”。
2. **100% PICO Neo 3 VR 兼容**：禁用 `Screen Space - Overlay`；头锁 UI 必须走 `VisorUIOverlay`/`VisorTMPOverlay`（含 `UNITY_VERTEX_OUTPUT_STEREO`）并位于安全深度 `1.22 m` / 中心 60% 甜点区；禁止向 VR 追踪手柄写 IK。
3. **211 项 `OrbitPilot` 回归门禁**：改动后必须通过 `OrbitBuild.Windows`（StrictMode 0 errors）+ 完整 `OrbitPilot` 回归验证（若重做某个玩法导致旧断言过时，须同步升级对应自动化断言，保证全程 0 报错 0 异常）。
4. **独立视觉质检闭环**：涉及 3D 交互、UI 排布、手臂/设备姿态改动必须用子代理审片核验腕环、肘部、穿模与构图。

---

## 三、下阶段升级路线图（阶段二 → 阶段三）

### 阶段二 A：真实断电演出、近地轨道新天体 & 把 3 个高光时刻还给 3D 世界（最高优先级）
1. **一进游戏的“真实断电危机 → 分段通电高潮”与物理开关联动（严守 1216 写实质感，不开过饱和 ACES）**：
   - 初始 `P-01` 欠压（`18.6 V`）时将主顶灯压暗至 ~`18–25%` 真实应急低照度，仅保留克制的琥珀指示光与可辨识局部照明，让玩家一开局就直觉感受到空间站断电应急状态。
   - 修复合闸瞬间唤醒 `CabinPowerCascade` 与沉睡的 34 条飞控语音：**走廊灯带由近及远分段亮起 + 继电器合闸声效 + 飞控语音祝贺**，自然过渡回当前完美的 `1216` 写实白光照度；同步体现“背阳面热控”真实阴影对比。
   - 联动机柜 3D 物理翘板开关、锁环、风机叶片真实动作；将“红色急停蘑菇头一键跳过”语义修正为“自动辅助合闸”并如实计入独立维修率。
2. **新增真实近地轨道天体与空间奇观（NASA 实拍级，零科幻出戏、PICO 极低开销）**：
   - **写实月球**：地球弧线斜上方悬置带环形山细节与精准太阳明暗交界线（Terminator）的冷银色残月/凸月，穹顶取景与舱外漫步皆可见。
   - **物理太阳圆盘**：在真实日光方向渲染刺眼锐利的白金太阳圆盘与克制光学微晕，与太阳翼追光方位 100% 同步。
   - **地球气辉、极光与夜侧城市微光**（直接融进 `OrbitalHorizon.shader`，零额外 DrawCall）：在保留 `1216` 日出地球基调上，补充极细腻的大气边缘淡绿气辉（Airglow）、高纬微弱极光帷幕及夜侧隐约城市灯光带。
   - **远轨伴飞微星 / 货运飞船航行微灯**：远方安全轨道缓缓滑过的反光伴飞星或货运飞船微弱频闪航行灯，增加轨道生态鲜活感（严禁添加紫色幻想星云或巨型假行星）。
3. **真实 3D 机械臂运货（重做 `cargo`）**：
   - 将控制面板瘦身为侧下方紧凑仪表，**把画面主角还给真实 3D 巨型机械臂（`OrbitTruss` 的 `RmsSleeve`/`RmsPiston`）、可夹取货箱与地球/月球背景**；按肩/肘直接驱动 3D 机械臂末端运动，配激光对准反馈与金属锁扣声光；三班次给予不同目标构型（告别写死 `(30°, 45°)`）。
4. **巨型 3D 太阳翼追光 & 热控百叶实物展开**：
   - 缩小遮挡 65% 视野的巨大浮空平板为侧挂控制盒，调角度时让玩家直视 3D 巨型太阳翼对准物理太阳盘旋转、高光扫过光伏晶格与发电曲线飙升；热控辐射翼呈现清晰的 3D 展开/收拢机械运动与温度响应。

### 阶段二 B：让玩法真正“要动脑、有张力、有代入感”
4. **去掉“答案剧透”，建立轻度真实的故障推理**：
   - `L-02 环控`：藏掉直白的 `住舱 3 / 6 格` 答案文本，改以 CO₂ 指示灯、风压表偏摆与气流反馈引导玩家试吹调平。
   - `热控`：按钮上方不直接印 `"选展开"`，让玩家看当前温升趋势与安全温区自主决策。
   - `P-01 供电`：强化“关相机 vs 关补光”对后续工位的真实可见耦合。
5. **把“假仪表”与“隐形安全绳”变活**：
   - 接通 `FlightVisor` 的氧气缓慢消耗、服内压微波动、运动/绳长告警时的心率联动与呼吸音（温和告警、不卡关）。
   - 在视野下方腰环/手腕附近渲染**实体可见的 EVA 安全绳与金属挂钩**及张力收绳反馈。
   - 为 `J` 键喷气背包引入有限冷气氮气余量（回气闸可补给），让 12 根金杆攀爬成为核心体验而非被一键跳过。
6. **操控大瘦身（31 键 → ~10 核心键）+ 沉浸式收官交班简报**：
   - 化解 `V` / `Space` / `Esc` 键位冲突，把 `08` 号扶手停靠 `F` 键收编为自然上下文交互。
   - 将结尾纯文字 A/B 二选一升级为 **3~4 选 1 的实景仪表故障诊断**，并在最终交班报告卡展示**玩家亲手拍的穹顶地球照片、独立手修率、零失误星级、任务用时与签收印章**。

### 阶段二 C：“一眼觉得精致”的写实级建模、材质与细节清扫（补齐原诊断报告全部未改 P1，严守 1216 摄影质感）
7. **出舱口第一眼 & 空间站桁架巨物感（`hatch.png` / `truss.png`）**：
   - 优化 `hatch.png` 舱门开启角度/构图避免发黄大圆门糊脸、翻正倒置的 `ORBITAL 07` 与 `PRESSURE SEAL` 贴纸、改善透过圆口外望的星空/地球景深感。
   - 在舱外主干补建真实比例轻量 **3D 太空桁架结构** 与加强筋，微调地球曲率尺度，彻底建立空间站“巨物感”。
8. **消灭“自拍杆立牌”与悬浮按钮（`arm.png` / `thermal.png`）**：
   - 在已修复零横滚不乱转的基础上，把黑色光杆 `Stage5Strut` 升级为带法兰底座/关节/走线护套的航天设备支架；给热控下方悬浮的 `收拢/展开` 按钮补实体控制盒与托臂。
9. **统一材质精工度（不改 1216 摄影影调）**：
   - 统一 `FlightFinish`（袖子）与 `SuitSurface`（手套）的白平衡/粗糙度，消除手腕材质断层；
   - 升级太阳翼硅晶格法线与日光掠射高光（`solar.png`）；
   - 升级热控辐射器比例与工业白陶瓷质感，去掉玩具感红蓝条纹（`thermal.png`）；
   - 弱化舱内壁板“卫生间瓷砖”均匀方格感，消除 MLI 金箔笔直 UV 拼接缝（保留 1216 温和写实金箔质感）。
10. **剩余穿帮与贴纸复读清扫 + 穹顶窗框 + 三班次差异化**：
    - 清理 3 处剩余静态穿帮：`manual.png` 右下角灰色斜板、`LifeSupport-online.png` 过道深灰斜板、`BioLab.png` 右上角无厚度复古示波器屏幕。
    - 机柜独立序列号（告别全贴 `SN 78129`）、修正气闸 `OPTICAL` 错标、修复储物柜 `11/12` 重复、相邻 `D-01` 中继箱区分编号（`D-01`/`D-02`）并给黑胶管补**舱壁金属法兰接头**、核查扶手远端端帽倒字。
    - 精修穹顶观景窗多面骨架与克制玻璃微反光；为 Shift 1/2/3 增加轻度事件与光照差异化。

### 阶段三：PICO Neo 3 真机适配与 72Hz 冲刺
8. 核查 Android ARM64 / PICO OpenXR Loader 配置与 Single-Pass Instanced Stereo；VR 端射线交互距离优化至舒适 `1.8–2.4 m` 并补齐讲解开关/微重力切换；72Hz 帧预算与真机双目融合/防眩晕实测微调。

---

## 四、技术备忘（Windows PowerShell 5.1 自动化构建与验收）

- **Unity 路径**：`D:\unity\2022.3.62f3\Editor\Unity.exe`
- **关键坑点**：不要使用 `Start-Process -Wait`（Roslyn `VBCSCompiler` 子进程会导致无限挂起）；务必使用 `[System.Diagnostics.ProcessStartInfo]` + `[System.Diagnostics.Process]::Start($psi)` + `$p.WaitForExit()`，并设置 `WorkingDirectory = 'd:\jianmo\大作业\SpaceStationVR'` 配合 `-projectPath .` 避开中文路径 CLI 编码问题。
- **打包命令参数**：`-batchmode -nographics -quit -projectPath . -executeMethod SpaceStationVR.Dawn.EditorTools.OrbitBuild.Windows -orbitOut <新目录名> -logFile Logs\build_<新目录名>.log`（`OrbitBuild.Windows` 拒绝覆盖已有 `SpaceStationVR.exe`，每次用新目录名）。
- **211 项全流程验收参数**：`-batchmode -orbitPilot -handsOn -rails -motionProbe -shift2 -screen-width 1600 -screen-height 900 -logFile Validation\player.log`。
