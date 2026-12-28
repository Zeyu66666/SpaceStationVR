# 阶段二 C · P1 同机位复测

2026-12-17　Unity 2022.3.62f3　Windows x64　第三班　1600 × 900

[启动标准版](../Builds/StarPatrol_2C_P1_R2/SpaceStationVR.exe) ｜ [修前开门](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/hatch.mp4) ｜ [修后开门](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/hatch.mp4) ｜ [修后动作合辑](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/motion.mp4) ｜ [验收索引](Phase2A_Summary_and_Phase2B_Roadmap.md)

本轮在 P0 R3 的基础上加装测试机位并保存修前记录，再用相同路线复拍。历史二 A R2 参考图包括[出舱口](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/hatch.png)、[手册](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/manual.png)、[生物舱](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/BioLab.png)、[桁架](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/truss.png)、[热控](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/thermal.png)。表中修前指本次改动前的 Windows 版本。工程机位会拍到玩家模型，第一人称画面以左侧录像为准。

## 舱口与关节

门盘先解锁，再转到 174°，末段铰座沿双轨向外滑移 216 mm。门背补了观察窗压圈、紧固件与铰接座。两个铭牌随顶舱框正向安装。舱口使用独立视角，把每眼视线映射至地球和星空，极区与经度跟随当前轨道。舱外地球半径和拍照机位保持原值。

| 全开机位 | 修前 | 标准版 R2 | Lite R2 |
|---|---:|---:|---:|
| 全屏门盘投影 | 3467 / 14400（24.1%） | 1964 / 14400（13.6%） | 1994 / 14400（13.8%） |
| 中心区域投影 | 511 / 3680（13.9%） | 0 / 3680 | 0 / 3680 |
| 攀出时最小头部间隙 | 188 mm | 441 mm | 441 mm |
| 攀梯段最大腕角 | 21.26° | 17.8° | 17.8° |

用玩家相机 160 × 90 条射线与门盘平面求交，中心取 80 × 46 格。该值估计圆形门盘的投影，不含门轨和梯子。开门录像从泄压前开始，右侧固定机位可见整个动作。头部间隙从瞄准已开启的出口到抵达舱外逐帧计算，按眼点外扩 150 mm，修后计入铰座。没有测量开门途中玩家主动靠近门盘的情形。[全开画面](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/hatch.png)能看清出口、梯杆、地球和星空。[01 号外杆](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/hold1.png)在爬出后可见，C7-01 仍缺同框证据。

首次把攀梯动作纳入轨迹复测时，[149 条手部样本](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/alerts.csv)超过 18°。攀梯时沿用抓杆的肘部定位约束，修后标准版和 Lite 均未超限。[修前动作合辑](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/motion.mp4)与修后合辑均为无声双机位，每侧 640 × 360，约每 80 ms 同步采样，按时间戳编码为 25 fps，剪去未录制的段落。标准版开门片段 10.88 秒，动作合辑 97.08 秒，均已解码检查。

## 同机位图证

| 位置 | 改动前 | 本轮 | 复查结果 |
|---|---|---|---|
| 舱门 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/hatch.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/hatch.png) | 上方 PRESSURE SEAL 和下方 ORBITAL 07 正向，右侧门盘移出中心。 |
| 手册 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/manual.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/manual.png) | 正文完整。[转头后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/manual-turn.png)可见飞控台下方柜门，对照[原斜板](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/manual-turn.png)。 |
| 环控过道 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-aisle-forward.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-aisle-forward.png) | 右侧两段踢脚板改直并退到设备后方。另见[上线前](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/LifeSupport.png)、[上线后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/LifeSupport-online.png)、[反向](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-aisle-aft.png)。 |
| 波形屏 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-lab-side.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-lab-side.png) | 保留实时玻璃，补空心框、后壳和两处固定座。[另一侧斜视](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-lab-rear.png)，两屏框均通过尺寸和朝向检查。 |
| 三柜 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-plate-1.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-plate-1.png) | 主铭牌原已分开，纠正下柜贴图引用。[P-01 / 78128](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-plate-0.png)、[L-02 / 78129](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-plate-1.png)、[B-03 / 78130](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-plate-2.png)。 |
| 气闸 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-pressure-id.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-pressure-id.png) | A-05 气闸控制替换 OPTICAL。 |
| 储物柜 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-lockers1.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-lockers1.png) | 两侧各六个柜位，按位置编号。另见对面一排[修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-lockers-1.png)与[修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-lockers-1.png)。 |
| 中继设备 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-relay-pair.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-pair.png) | 同框 D-01 与 D-02，四台分别编号，保留原有抓杆和避障逻辑。 |
| 入壁接头 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-relay-a.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-a.png) | 每台三根管线，两端加压接件和护套。逐台斜视 [D-01](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-a.png)、[D-02](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-b.png)、[D-03](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-c.png)、[D-04](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-relay-d.png)。D-03 有支杆经过前景，入壁端可见。 |
| 扶手端帽 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/hold1.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/hold1.png) | 按出舱方向统一纵向端帽。新增远端特写 [01](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-shoe-1.png)、[02](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-shoe-2.png)、[03](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-shoe-3.png)、[04](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-shoe-4.png)，另见 [10 号支线](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/hold10.png)。 |
| 背脊 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-spine.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-spine.png) | 两侧增加三角撑，保留抓点、触发器和巡游轨迹。 |
| 热控盒 | [修前](../Builds/StarPatrol_2C_P1_Before/Validation/1217_131600/ext-cool-under.png) | [修后](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-cool-under.png) | 补安装裙边、锁紧件与两路护线。 |

- **热控标准版**　[正面](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/thermal.png)、[侧面](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-cool-side.png)、[底面](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-cool-under.png)、[收拢](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-heat-closed.png)、[展开](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-heat-open.png)。
- **热控 Lite**　[正面](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/thermal.png)、[侧面](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/ext-cool-side.png)、[底面](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/ext-cool-under.png)、[收拢](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/ext-heat-closed.png)、[展开](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/ext-heat-open.png)。
- **支架 C8-01**　[底座](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-dock-foot.png)、[转轴](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-dock-swivel.png)、[设备连接](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-dock-joint.png)、[远景](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/ext-dock-support.png)。独立支撑的净空复测通过，转轴锁扣和走线护套细节仍待补。
- **桁架 C7-04**　在同一导出脚本中移除新增三角撑后单独计数。每段标准版从 1,512 增至 4,208 个三角形，Lite 从 480 增至 1,432。18 段合计分别增加 48,528 和 17,136 个三角形。撑件并入原网格，未增加桁架渲染器。对接环加强筋和真机绘制成本仍需复核。

## 回归结果

| Windows 路线 | 通过 / 失败 | 证据 |
|---|---:|---|
| 标准版手修、夹取与回舱 | 330 / 0 | [事件](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/events.txt)，[原 211 项按序覆盖](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/baseline-coverage.csv)，[66,892 帧双手轨迹](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/summary.csv)，1,108 对图像 |
| Lite 12 杆、分支与回收 | 351 / 0 | [事件](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/events.txt)，[154,291 帧双手轨迹](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/summary.csv)。仅记录轨迹与定点图，包含 14 m 限位测试，游戏内记录 1 次安全告警 |
| 标准版机械臂巡游 | 268 / 0 | [事件](../Builds/StarPatrol_2C_P1_R2_RideCheck/Validation/1217_132844/events.txt)，[固定双脚](../Builds/StarPatrol_2C_P1_R2_RideCheck/Validation/1217_132844/lockedFeet.png)、[巡游中段](../Builds/StarPatrol_2C_P1_R2_RideCheck/Validation/1217_132844/scenic.png)。伸缩行程 0.416 m，峰值 0.429 m/s，安全绳最大 12.317 m，已回位 |

三个计数有重叠。[标准版](../Builds/StarPatrol_2C_P1_R2/Validation/1217_132734/alerts.csv)和[Lite](../Builds/StarPatrol_2C_P1_R2_LiteCheck/Validation/1217_132735/alerts.csv)的手部异常表均为 0 条，双臂接缝误差最大 0.001 mm，支架包络最小间隙分别为 240.57 mm 和 104.82 mm。这些数据只覆盖已记录的动作和支撑包络。

[Windows 构建记录](../Builds/StarPatrol_2C_P1_R2/build.txt)为 0 错误、5 警告，涉及 PICO App ID 未配置、HPE Outline 及 URP Terrain 等。[Android 着色器日志](../Logs/P1_R2_Android.log)中 GLES3 和 Vulkan 多视图共 18/18 组通过。Lite 在 Windows 上运行，尚未在 PICO Neo 3 头显试玩或测量帧率。

## 复现

在工程根目录使用 [回归脚本](../Tools/Orbit/verify_phase2b.ps1) 的 `-SkipBuild` 和 `-Slot StarPatrol_2C_P1_R2`，按下表分别传入 `-Pilot`。使用不同的 `-Label` 留存日志。用 [逐帧复核脚本](../Tools/Orbit/review_phase2c.py) 读取前两条路线的时间戳目录，标准版加 `--ffmpeg D:/MSST/env/ffmpeg.exe` 输出双机位视频。

| 路线 | 参数 |
|---|---|
| 标准 | `-handsOn -rails -motionProbe -shift2 -dual -p0 -p1` |
| Lite | `-orbitLite -rails -branches -jointProbe -motionProbe -shift2 -dual -p0 -p0TraceOnly -p1` |
| 巡游 | `-rails -ride -motionProbe -shift2 -dual -p1` |
