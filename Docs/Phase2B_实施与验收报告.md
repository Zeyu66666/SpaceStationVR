# 星穹巡检官 · 阶段二 B 实施与验收报告

2026-12-16　｜　Windows x64　｜　Unity 2022.3.62f3　｜　`StarPatrol_2B_R9`

**Windows 桌面端阶段二 B（B1–B4 共 22 项）全部自动化与独立双视角审片通过；首次玩家试玩与 PICO Neo 3 真机验收单列待测。** 最终候选 `StarPatrol_2B_R9` 通过 Unity StrictMode 构建（0 错误、1 警告）、18/18 移动端着色器变体编译、**14/14 条自动化路线全绿（累计 4,065 项 PASS / 0 FAIL / 0 运行时错误）**、标准第三班 **211/211 阶段一有序基线全覆盖**（总计 326 项 PASS，+115 项二 A / 二 B 检查），以及独立只读视觉复审 **GO（0 阻断、0 回归）**。

[启动程序](../Builds/StarPatrol_2B_R9/SpaceStationVR.exe) · [操控映射表（B4-01/02/03）](Phase2B_操控映射表.md) · [42 组双视角审片页](../Builds/StarPatrol_2B_R9/Validation/双视角审片_2B.html) · [211 项有序对照](verify/phase2b/baseline-coverage.csv) · [14 路线汇总](verify/phase2b/runs.csv) · [独立视觉审片记录](verify/phase2b/review-2B.txt) · [移动着色器记录](verify/phase2b/mobile.txt) · [StrictMode 构建记录](verify/phase2b/build.txt)

---

## 一、交付基线与四项红线核查

| 护栏基线 | 本轮实施与验证结果 | 证据链接 |
|---|---|---|
| **1216 摄影风格** | 完整保留线性色彩、中性白复电照明、金箔 MLI 与原星空，未叠加过饱和 ACES、重 Bloom 或暗角。独立视觉审片已复核 `Power-online.png`、`vista.png`、`truss.png`。 | [审片记录](verify/phase2b/review-2B.txt) |
| **PICO Neo 3 VR 路径** | 保留 PXR Multiview、ARM64、Linear、`VisorUIOverlay`/`VisorTMPOverlay`、`1.22 m` 面窗与中心安全区；桌面 IK 不改写 VR 追踪手柄；全部新增按钮（L-02/热控求助键等）接入 `XRSimpleInteractable` + `ReachGate`。18/18 移动端着色器（Vulkan + GLES3，36 次阶段编译）全过。 | [mobile.txt](verify/phase2b/mobile.txt) |
| **零历史覆盖与基线回归** | 未覆盖 `StarPatrol_Science_1216`、`ArmFix_08`、`StarPatrol_2A_Photo_R2`；全新槽位构建至 `Builds/StarPatrol_2B_R9`；第三班标准路线 211/211 阶段一检查严格有序匹配，全部 6 条 R2 回归路线 0 失败。 | [baseline-coverage.csv](verify/phase2b/baseline-coverage.csv) · [runs.csv](verify/phase2b/runs.csv) |
| **独立视觉与试玩分离** | 启用独立只读审片子代理执行两轮审片（R8 拦截 3 项视觉阻断并修复 → R9 复审 GO）；明确区分桌面自动化结论与待人工试玩 / PICO 真机项，不以桌面数据代签真机。 | [review-2B.txt](verify/phase2b/review-2B.txt) · [双视角审片_2B.html](../Builds/StarPatrol_2B_R9/Validation/双视角审片_2B.html) |

### 旧断言到新断言变更映射表

| 变更模块 | 旧断言（Phase 1 / 2A） | 新断言（Phase 2B） | 变更原因 |
|---|---|---|---|
| **B4-04 F-04 复盘** | `in view Answer0` / `Answer1`（2 选 1） | `in view Answer0`..`Answer3`（4 选 1 实时仪表诊断，[compare_phase2b.ps1](../Tools/Orbit/compare_phase2b.ps1) 归一化为 `in view Answer<choice>`） | F-04 复盘由 A/B 二选一升级为 A/B/C/D 2×2 四选一实时数据诊断，每题答案分布在 `Answer0..3`。 |
| **B1-03 热控错向** | `wrong thermal direction inhibited`（`-interrupt` 路线直接禁止驱动） | `B1-03 wrong thermal direction diverges 7.0->5.4 C` / `32.0->33.6 C` + `unsafe latch inhibited` | 按 B1-03 要求，选错方向时允许物理温度继续向安全区外偏离并保持合盖联锁拦截，同时支持立即反向纠偏。 |

---

## 二、14 条自动化路线验收总表（`StarPatrol_2B_R9`）

以下 14 条路线均在统一最终构建 `StarPatrol_2B_R9` 上全程静音实跑完成，无任何失败或运行时异常（`0 FAIL / 0 Exception / 0 Error`），全部以 `FINISHED` 结束：

| 标签与路线 | 类别 | PASS | FAIL / 报错 | 用时（秒） | PNG / 工程机位 | 关键实测指标 | 原始事件日志 |
|---|---|---:|---:|---:|---:|---|---|
| **player** · 第三班标准主线 | 2A 回归 + 211 基线 | 326 | 0 / 0 | 185.61 | 139 / 66 | 211/211 有序全覆，手修 100%，`burn=35.12s`，`N2=37.3%`，`alerts=0`，`★★★` | [player-events.txt](verify/phase2b/player-events.txt) |
| **ride** · 第二班极区与中断 | 2A 回归 + B1-03 | 351 | 0 / 0 | 225.70 | 145 / 66 | 低温错向 `7.0→5.4 °C` 后纠偏至 `19 °C`，机械臂巡游/暂停冻结，`★★☆` | [ride-events.txt](verify/phase2b/ride-events.txt) |
| **lite** · 第一班 Lite 幼苗 | 2A 回归 + B2-02 | 311 | 0 / 0 | 184.71 | 139 / 66 | 幼苗路线 B-03 补光亮灯，`T` 键返舱，`profile2A` 绘制增量 -3～+6，`★★★` | [lite-events.txt](verify/phase2b/lite-events.txt) |
| **assist** · 第三班红钮全辅助 | 2A 回归 + B4-06 | 265 | 0 / 0 | 174.37 | 109 / 49 | 手修率 **0%**，0/3 返舱确认隔离与腕表 3/3 返航，`★★★` | [assist-events.txt](verify/phase2b/assist-events.txt) |
| **trim** · 第一班无喷气 Lite | 2A 回归 + B3-08 | 348 | 0 / 0 | 278.69 | 160 / 66 | 全程 `burn=0.00s`、`N2=100.0%`，01–08 杆 + `F` 停靠兼容，`★★★` | [trim-events.txt](verify/phase2b/trim-events.txt) |
| **proof** · 第一班菜单与爬梯 | 2A 回归 + B4-01 | 378 | 0 / 0 | 202.70 | 169 / 66 | 5 页指南、7 项设置、Tab/Esc 暂停冻结音频、F-04 桌与爬梯全检，`★★★` | [proof-events.txt](verify/phase2b/proof-events.txt) |
| **branches** · 01–12 全杆与触限 | B3-04 / B3-08 | 365 | 0 / 0 | 254.35 | 174 / 59 | 12 根扶手全覆，14 m 安全绳触限滞回仅计 `alerts=1`，返舱回满，`★★☆` | [branches-events.txt](verify/phase2b/branches-events.txt) |
| **b1_hot** · 第三班 B1 高温专测 | B1-01/02/03 | 318 | 0 / 0 | 194.03 | 137 / 58 | L-02 左右±1 偏置 CO2 灯/试吹/求助/调平；热控 `32→33.6 °C` 偏离+求助纠偏，`★☆☆` | [b1_hot-events.txt](verify/phase2b/b1_hot-events.txt) |
| **b1_cold** · 第二班 B1 低温专测 | B1-01/02/03 | 314 | 0 / 0 | 188.17 | 137 / 58 | L-02 偏置/试吹/求助/调平；热控 `7.0→5.4 °C` 偏离+求助纠偏至 `19 °C`，`★☆☆` | [b1_cold-events.txt](verify/phase2b/b1_cold-events.txt) |
| **b2_mix1** · 混合 1/3 手修幼苗 | B2-01 / B4-06 | 219 | 0 / 0 | 148.90 | 44 / 0 | 仅 P-01 手修、L-02/B-03 辅助 → 独立手修率 **33%**，幼苗路线，`★★★` | [b2_mix1-events.txt](verify/phase2b/b2_mix1-events.txt) |
| **b2_mix2** · 混合 2/3 手修地球 | B2-01 / B4-06 | 223 | 0 / 0 | 148.91 | 46 / 0 | P-01/L-02 手修、B-03 辅助 → 独立手修率 **67%**，地球路线，`★★★` | [b2_mix2-events.txt](verify/phase2b/b2_mix2-events.txt) |
| **b3_n2** · 氮气耗尽与生理遥测 | B3-01..07 | 321 | 0 / 0 | 345.17 | 154 / 59 | 静止/开背包静止/喷气 O2/N2/HR 对照、暂停冻结、`burn=55.99s` 耗尽 0%、单次低氮告警 `0→1`、0% 下 B 键收绳与 01–08 扶手完成任务、返舱同步回满 `N2=100% O2=99.6%`，`★★☆` | [b3_n2-events.txt](verify/phase2b/b3_n2-events.txt) |
| **b4_dock_star** · 键隔离/直点停靠 | B4-02/03/07 | 294 | 0 / 0 | 262.31 | 83 / 0 | `H/P/V/Space/Esc` 单层隔离；08 杆误瞄不触发、**无 F 左键直点停靠**；跳过选做货运仍评 **`★★★ 零失误`** | [b4_dock_star-events.txt](verify/phase2b/b4_dock_star-events.txt) |
| **b4_early_unshot** · 未拍提前返舱 | B4-02/05/09 | 130 | 0 / 0 | 89.86 | 28 / 0 | `Esc` 单层关返舱提示；提前返舱不盖签收章、显式显示 `待交接 / 未签收` 与 `本班未拍摄观测照片`，重开清空 | [b4_early_unshot-events.txt](verify/phase2b/b4_early_unshot-events.txt) |

---

## 三、阶段二 B 全部 22 项逐项验收证据表（`B1-01` – `B4-09`）

| 编号 | 构建 / 平台 / 班次 | 预期与实现要点 | 实测结果与证据链接 | 桌面结论 / 剩余工作 |
|---|---|---|---|---|
| **B1-01** L-02 隐藏答案 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 完整巡检隐藏 `/ 目标` 数字、白目标线与可数橙点；默认给观测事实，首次试吹失误给物理解释，主动点「求助提示」才给第 3 层明确风门方向；教学模式保留步骤。 | `player`、`b1_hot`、`b1_cold` 全通：`B1-01 L-02 hides target ratio and white line`、`L-02 explicit help activates layer-3 directional hint`。[LifeSupport-tune](../Builds/StarPatrol_2B_R9/Validation/1216_221244/LifeSupport-tune.png) · [l2-help](../Builds/StarPatrol_2B_R9/Validation/1216_221244/l2-help.png) | **桌面已验证**（另建议 3–5 名首次玩家试玩复核） |
| **B1-02** 两舱感知反馈 | `StarPatrol_2B_R9` / Win64 / 2、3 班 | 改用左右 CO2 状态灯、风压差平衡指针、物理流量指针与程序化气流声（`vent_shift` / `airflow_ok` / `airflow_skew`）；左右故意偏 1 格试吹准确定位缺风舱，调平双灯转绿，静音可读。 | `b1_hot` / `b1_cold` 验证左 -1 / 右 -1 偏置琥珀灯与试吹定位，调平后双灯转绿且指针居中，R9 清零 `CO2` 字形方块。[l2-skew-left](../Builds/StarPatrol_2B_R9/Validation/1216_221244/l2-skew-left.png) · [l2-skew-right](../Builds/StarPatrol_2B_R9/Validation/1216_221244/l2-skew-right.png) · [l2-balanced](../Builds/StarPatrol_2B_R9/Validation/1216_221244/l2-balanced.png) | **桌面已验证** |
| **B1-03** 热控推理 | `StarPatrol_2B_R9` / Win64 / 2、3 班 | 完整模式首次隐藏展开/收拢剧透及预判虚线，仅给温度、趋势、安全区与百叶态；选错后物理温度继续偏离安全区并拦截合盖；新增紧凑「提示」键，支持随时反向纠偏。 | `b1_hot` 错向 `32.0→33.6 °C`、`b1_cold`/`ride` 错向 `7.0→5.4 °C` 均触发合盖拦截，点提示出第 3 层指引，反向纠偏回 `22 °C` / `19 °C` 落座签收。[thermal](../Builds/StarPatrol_2B_R9/Validation/1216_221244/thermal.png) · [thermalDenied](../Builds/StarPatrol_2B_R9/Validation/1216_221244/thermalDenied.png) · [thermalHelp](../Builds/StarPatrol_2B_R9/Validation/1216_221244/thermalHelp.png) | **桌面已验证**（另建议首次玩家试玩复核） |
| **B2-01** 负载改变后续任务 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 暂卸补光→地球摄影、暂卸相机→幼苗观察，统一由 `OrbitShift` 驱动功耗、最低发电量（含单次 32 W 回充预留）与取景对象。 | `player`（地球，80+32=112 W）、`lite` / `b2_mix1`（幼苗）、`b2_mix2` 全通，无重复扣 32 W 或死锁。[player-events.txt](verify/phase2b/player-events.txt) · [lite-events.txt](verify/phase2b/lite-events.txt) | **桌面已验证** |
| **B2-02** 工位可见反馈 | `StarPatrol_2B_R9` / Win64 / 1、3 班 | P-01 显式显示暂卸设备及节电瓦数；B-03 屏幕无论高/低含水均标注补光状态，培养箱实体补光灯（`OrbitObservatory`）随 `Has(Grow)` 真实灭/亮。 | R9 视觉复审确认 `BioLab-online.png` 地球路线左侧培养箱熄灯、幼苗路线暖白补光清晰亮起。[地球 BioLab-online](../Builds/StarPatrol_2B_R9/Validation/1216_220245/BioLab-online.png) · [幼苗 BioLab-online](../Builds/StarPatrol_2B_R9/Validation/1216_220938/BioLab-online.png) | **桌面已验证** |
| **B3-01** 氧量消耗与冻结 | `StarPatrol_2B_R9` / Win64 / 1 班 | 氧耗按实际动作分层（静止与开背包静止同为 `0.032%/s` < 攀爬 `0.070%/s` < 实际喷气 `0.095%/s`），使用受 `OrbitMenu.Blocked` 门控的 `Time.deltaTime` 暂停严格冻结，返舱复压同步回满 `99.6%`。 | `b3_n2` / `branches` 实测 1.8 s 静止降 `0.054%`、开背包静止降 `0.053%`、实际喷气降 `0.176%`（>1.6×），暂停 0.75 s 变化 `0.000%`，返舱复压同步恢复 `99.6%`。[b3_n2-events.txt](verify/phase2b/b3_n2-events.txt) | **桌面已验证** |
| **B3-02** 服内压连续变化 | `StarPatrol_2B_R9` / Win64 / 1 班 | 气闸压与服内压（`40.4↔39.8 kPa` + 呼吸微波动）在头盔 HUD 清晰分开标识；室内→泄压→真空→复压连续平滑过渡，消除 95 kPa 跳变。 | `b3_n2` 泄压全程采样 `40.25→39.67 kPa`，单帧最大跳变 `maxJump=0.001 kPa`；`branches` `40.34→39.91 kPa`、`maxJump=0.001`。[b3_n2-events.txt](verify/phase2b/b3_n2-events.txt) | **桌面已验证** |
| **B3-03** 心率与呼吸联动 | `StarPatrol_2B_R9` / Win64 / 1 班 | 心率随攀爬/喷气/绳警/低氮平滑升降，驱动 `EVAAudioAtmosphere.SetExertion` 调节头盔呼吸音调与音量；`FlightControlVoice.Busy` 时自动衰减呼吸音 ~32% 防盖语音。 | `b3_n2` / `branches` 实测喷气阶段心率 `80→96 BPM`、呼吸音调同步上扬，结束后自然回落至 `80–85 BPM`。[b3_n2-events.txt](verify/phase2b/b3_n2-events.txt) | **桌面已验证**（实机听感待人工复听） |
| **B3-04** 友好告警与计分 | `StarPatrol_2B_R9` / Win64 / 1 班 | 安全绳触限（14 m）、低氮（≤25%）、低氧（<35%）均接入施密特触发滞回边沿计数，同一持续告警仅计 1 次；绝不强制失败或锁死返航；交班卡明列原因。 | `b3_n2` 实测持续耗尽低氮告警严格计数 `0→1`；`branches` 14 m 触限严格计数 `alerts=1`；正常路线 `alerts=0`。[b3_n2-events.txt](verify/phase2b/b3_n2-events.txt) · [branches-events.txt](verify/phase2b/branches-events.txt) | **桌面已验证** |
| **B3-05** 腰环与金属挂钩 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 在 `OrbitCrew` 躯干腰部装配 `Orbit_WaistRing` D 型环与自转向双卡锁金属挂钩 `Orbit_TetherHook`（拉丝金属 + 金色锁门），气闸锚点增设 `Orbit_TetherAnchorClip`；系绳端点紧贴挂钩无漂移。 | 全路线通过 `HookEndpointError < 0.005 m`；第一人称低头与工程近景双视角审片确认连接可靠、无穿面罩。[tether-waist](../Builds/StarPatrol_2B_R9/Validation/1216_221559/tether-waist.png) · [ext-tether-hook](../Builds/StarPatrol_2B_R9/Validation/1216_221559/ext-tether-hook.png) | **桌面已验证**（暗影处挂钩金属明度留待二 C 细化） |
| **B3-06** 拉紧、回卷与卷轴声 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | `EVASafetyTether` 新增 `≥ 0.30 m` 眼部面窗避让净空，真空下经服内骨传导/通话通道播放程序化金属卷轴回卷声与触限紧绷咔哒声，暂停与停止同步关停。 | `player` 实测收绳最小面窗净空 `visorGap=0.611 m`（>0.30 m）、`B3-06 metallic reel audio synchronized` 全路线通过。[player-events.txt](verify/phase2b/player-events.txt) | **桌面已验证** |
| **B3-07** J 键有限氮气 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 右侧光学 HUD 独立展示「氮气」百分比与进度条；实测第三班标准消耗 `35.12 s` 后将容量标定为 `56.0 s`（标准路线留 `37.3%` 余量）；关闭/静止/攀爬/暂停 0 消耗；耗尽自动停机并提示最近扶手（`01号扶手`），禁止重开；回气闸同步回满 100%；教学模式留 5% 保护底线。 | `b3_n2` 实测 `burn=55.99s` 耗尽至 `0.0%`、禁止再开、0% 下 B 键收绳与扶手攀爬全程通关并返舱回满 `100.0%`；`player` 留 `37.3%`。[n2-depleted](../Builds/StarPatrol_2B_R9/Validation/1216_221559/n2-depleted.png) · [wrist](../Builds/StarPatrol_2B_R9/Validation/1216_221559/wrist.png) | **桌面已验证** |
| **B3-08** 扶手与返航兜底 | `StarPatrol_2B_R9` / Win64 / 1 班 | 01–12 全部金色扶手抓放换手、全程无喷气、半途氮气耗尽、B 键收绳与 T/腕表返航全覆盖，扶手攀爬 0 氮耗。 | `branches` 跑通 01–12 全 12 杆；`trim` / `b4_dock_star` 全程 `burn=0.00s` 通关；`b3_n2` 0% N2 走完 01–08 杆与三项核查并安全返舱。[branches-events.txt](verify/phase2b/branches-events.txt) · [trim-events.txt](verify/phase2b/trim-events.txt) | **桌面已验证** |
| **B4-01** 核心键精简 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 盘点 31 键并收口为 **10 个核心操作** 完成全通关，同步更新 `FlightManual` 与 `OrbitMenuViews` 5 页操作指南，单列辅助快捷键与 VR 映射。 | 详见 [Phase2B_操控映射表.md](Phase2B_操控映射表.md)；`proof` 验证 5 页指南与 7 项设置零回归。[proof-events.txt](verify/phase2b/proof-events.txt) | **桌面已验证**（VR 手柄映射待 PICO 真机实测） |
| **B4-02** V/Space/Esc 隔离 | `StarPatrol_2B_R9` / Win64 / 1 班 | `OrbitMenu.Back()` 唯一接管 `Esc`（返舱确认→取景→腕表→手册→F-04→暂停）；`V` 单一互斥分发并在拖动/取景时屏蔽；`Space` 移出舱内自由上浮，取景/拖动时屏蔽。 | `b4_dock_star`、`b4_early_unshot`、`proof` 逐项验证 `H/P/V/T` 浮层按 `Esc` 均单层退出不触发暂停、取景中屏蔽 `V/Space`、暂停后恢复光标捕获。[b4_dock_star-events.txt](verify/phase2b/b4_dock_star-events.txt) | **桌面已验证** |
| **B4-03** 08 杆停靠 | `StarPatrol_2B_R9` / Win64 / 1 班 | 靠近 08 杆显示「左键停靠」/ VR 扳机提示，桌面左键直点机械臂停靠面板即可平滑停靠（保留 `F` 兼容）；离开范围、攀爬中、已到面板或误瞄天空严格拦截。 | `b4_dock_star` 实测 `mis-aim near 08 rail never docks` + `B4-03 primary click begins hand-over without F`；`trim` 实测 `F` 键兼容。[transferPrompt](../Builds/StarPatrol_2B_R9/Validation/1216_221559/transferPrompt.png) · [approachDock](../Builds/StarPatrol_2B_R9/Validation/1216_221559/approachDock.png) | **桌面已验证**（VR 主扳机停靠待真机实测） |
| **B4-04** 值班实验升级 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | `OrbitLesson` / `OrbitReview` 由 A/B 升级为 **A/B/C/D 2×2 四选一实时仪表诊断**，顶部实时读取本班功率/气路/含水/追光/冷热温控实测值，答后给出依据，每题唯一正解。 | 全部 13 条完整路线均通过 5/5 题四选一验证与错选不计分复试；R9 视觉复审确认 `question0.png`、`question4.png` 两行清晰无裁切。[question0](../Builds/StarPatrol_2B_R9/Validation/1216_220245/question0.png) · [question4](../Builds/StarPatrol_2B_R9/Validation/1216_220245/question4.png) | **桌面已验证** |
| **B4-05** 实拍照片与状态 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 左侧画框保留地球/幼苗实拍纹理，未拍摄时显式呈现「本班未拍摄观测照片」与任务状态，换班/重开清空旧图，印章移至远右侧与照片零重叠。 | `player`（地球）、`lite`（幼苗）、`b4_early_unshot`（未拍）三路全过；R9 复审确认照片与签收章零重叠。[report](../Builds/StarPatrol_2B_R9/Validation/1216_220245/report.png) · [report-early](../Builds/StarPatrol_2B_R9/Validation/1216_222145/report-early.png) | **桌面已验证** |
| **B4-06** 独立手修率四档 | `StarPatrol_2B_R9` / Win64 / 1、3 班 | 交班卡明确显示手修数、总数与百分比（`0%`、`33%`、`67%`、`100%`），教学模式自动装配单列，不混淆计分。 | `assist`（0%）、`b2_mix1`（33%）、`b2_mix2`（67%）、`player`（100%）四档全部实测通过。[runs.csv](verify/phase2b/runs.csv) | **桌面已验证** |
| **B4-07** 零失误星级 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 公示 3 星规则：`3/3 完检且 0 事故 = ★★★ 零失误`、`1–2 次纠偏/求助/告警 = ★★☆`、`≥3 次或未完检 = ★☆☆`；选做货运跳过明确标注「不扣必做分」。 | `b4_dock_star` 跳过货运 0 事故评 **`★★★`**；`ride`/`b3_n2`/`branches` 1 次事故评 `★★☆`；`b1_hot`/`b1_cold` 多次试错+求助评 `★☆☆`。[b4_dock_star-events.txt](verify/phase2b/b4_dock_star-events.txt) | **桌面已验证** |
| **B4-08** 分项用时与总用时 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 交班卡展示总用时与舱内/整备/舱外分项耗时，严格校验分项之和与总时长误差 `< 0.02 s`，暂停、提前返舱与重开均准确。 | 全部完整路线在 `OrbitPilot` 实测 `Mathf.Abs((Indoor+Prep+Eva)-Total) < 0.02f` 全部通过。[player-events.txt](verify/phase2b/player-events.txt) | **桌面已验证** |
| **B4-09** 科学签收印章 | `StarPatrol_2B_R9` / Win64 / 1–3 班 | 3/3 核查完成时在远右侧独立区域盖「科学签收」印章并与左侧实拍照片同屏共存；提前返舱仅显示琥珀色「待交接 / 未签收」徽标，绝不误盖签收章；重开清空。 | `player` 验证照片与签收章同屏零重叠；`b4_early_unshot` 验证提前返舱 `!StampVisible && PendingBadgeVisible` 且重开清空。[report](../Builds/StarPatrol_2B_R9/Validation/1216_220245/report.png) · [report-early](../Builds/StarPatrol_2B_R9/Validation/1216_222145/report-early.png) | **桌面已验证** |

---

## 四、移动端着色器与 Lite 渲染结构核查

- **构建结果**（[build.txt](verify/phase2b/build.txt)）：`Succeeded | 708,292,408 bytes | 0 errors | 1 warnings | 00:00:12.03`（`MainStation.unity`，StrictMode）。
- **移动端着色器**（[mobile.txt](verify/phase2b/mobile.txt)）：PXR Multiview + ARM64 + Linear，7 个核心着色器在 Vulkan 与 GLES3 下 **18/18 变体对全过（36 次阶段编译）**。
- **Lite 场景绘制结构对比（相对阶段二 A R2 基准）**：

| 机位 | R2 绘制调用 | 2B R9 绘制调用 | 差值 | R2 三角形 | 2B R9 三角形 |
|---|---:|---:|---:|---:|---:|
| 菜单 | 13 | 13 | +0 | 2,844 | 2,844 |
| P-01 机柜 | 703 | 706 | +3 | 363,606 | 366,316 |
| 穹顶 | 296 | 300 | +4 | 196,032 | 196,460 |
| 货运 | 301 | 298 | -3 | 564,722 | 564,362 |
| 太阳翼 | 346 | 352 | +6 | 537,738 | 537,764 |
| 热控 | 348 | 350 | +2 | 766,570 | 766,644 |

全部六处绘制调用增量控制在 **-3 至 +6 次**（远低于移动端目标预算 ≤+19 次）。桌面批处理同步读回耗时受同机多轮后台任务影响，不能替代头显真实 72 Hz 帧时间采样。

---

## 五、明确待测项（不以桌面数据代签）

1. **首次玩家人工试玩（3–5 名，覆盖 B1/B2/B3/B4 体验闭环）**：
   - 记录首次玩家在 L-02 隐藏目标与热控无剧透状态下的真实判断依据、首次误操作率、求助使用率与独立通关时长，确认玩家能口述仪表因果而非盲试过关。
   - 人工复听 B1-02 气流声、B3-03 呼吸起伏与飞控 ducking、B3-06 真空金属卷轴声的实际混音平衡。
2. **PICO Neo 3 真机硬件验证（归入阶段三 P-01..P-10 统筹）**：
   - Android ARM64 APK 实装启动、双眼 Multiview 成像（重点核对 1.22 m 面窗氮气条、L-02/热控求助键、F-04 四选一文字清晰度）。
   - VR 手柄主扳机 08 杆停靠、抓握扶手换手、触觉反馈与桌面 IK 零干扰实测。
   - 72 Hz 持续帧率、CPU/GPU P95、稳态 GC 与机身温升实测。
3. **非阻断视觉微调项（留待阶段二 C 美术精修）**：
   - 阴影角度下腰部金属挂环与安全钩反光偏暗（`ext-tether-hook.png`），建议在二 C 材质统一时微调金属度/环境反射。
   - 辅助验证抓拍 `BioLab-chamber.png` 相机偏右（不影响游戏实机，游戏实物亮灭已由 `BioLab-online.png` 验证并入审片页）。

---

## 六、复验入口（全程自动单进程静音）

在 `SpaceStationVR` 根目录执行：

```powershell
# 完整构建 + 18/18 移动着色器 + 第三班 211 项顺序基线
& .\Tools\Orbit\verify_phase2b.ps1 -Slot StarPatrol_2B_Recheck01 -MobileCheck

# 典型 Phase 2B 专项路线（复用已构建槽位）
& .\Tools\Orbit\verify_phase2b.ps1 -Slot StarPatrol_2B_Recheck01 -SkipBuild -Label b1_hot -Pilot '-handsOn -rails -shift2 -dual -b1Probe'
& .\Tools\Orbit\verify_phase2b.ps1 -Slot StarPatrol_2B_Recheck01 -SkipBuild -Label b3_n2 -Pilot '-handsOn -rails -dual -b3Probe -depleteN2'
& .\Tools\Orbit\verify_phase2b.ps1 -Slot StarPatrol_2B_Recheck01 -SkipBuild -Label b4_dock_star -Pilot '-handsOn -rails -noPack -b4Probe -skipCargo'
& .\Tools\Orbit\verify_phase2b.ps1 -Slot StarPatrol_2B_Recheck01 -SkipBuild -Label b4_early -Pilot '-handsOn -b4Probe -skipPhoto -earlyReturn'
```

[Phase 2B 验证脚本](../Tools/Orbit/verify_phase2b.ps1) · [211 项对照脚本](../Tools/Orbit/compare_phase2b.ps1) · [42 组审片页生成器](../Tools/Orbit/phase2b_review.py) · [移动着色器检查脚本](../Assets/_Project/Dawn/Editor/OrbitMobileCheck.cs)
