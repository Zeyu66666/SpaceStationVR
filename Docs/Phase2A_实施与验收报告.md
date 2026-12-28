# 星穹巡检官 · 阶段二 A 实施与验收报告

2026-12-16　｜　Windows x64　｜　Unity 2022.3.62f3　｜　StarPatrol_2A_Photo_R2

**Windows 交付通过，PICO Neo 3 真机验收待测。** 标准第三班 313 项通过，逐条覆盖阶段一全部 211 项。第二班和第一班 Lite 分别通过 338、299 项。唯一独立审片代理已复核并通过 R2 的正负偏角提示和冷热工况。以下统计只引用 R2 及注明的对照版本。

[启动程序](../Builds/StarPatrol_2A_Photo_R2/SpaceStationVR.exe) · [完整运行包](../Builds/StarPatrol_2A_Photo_R2.zip) · [操作说明](verify/orbit/开始巡检.txt) · [双视角审片](../Builds/StarPatrol_2A_Photo_R2/Validation/双视角审片.html) · [211 项有序对照](verify/phase2a/baseline-coverage.csv) · [审片结论](verify/phase2a/review-R2.txt)

## 离线审片和文件核查

需要单独分发审片材料时，下载 [审片与验收 ZIP](../Builds/StarPatrol_2A_Photo_R2_Review.zip)（90,318,421 字节），完整解压后打开「双视角审片.html」。该包内含可离线阅读的报告、34 组双机位画面、对照表、审片记录与事件日志。控制盒与工程近景有时复用同一张玩家帧，左右图按操作阶段配对。游戏单独打包。

[交付核查记录](verify/phase2a/package-check.txt) 已核对两个 ZIP 的 CRC 与 SHA-256、运行包内全部 180 个文件、七轮 R2 事件及运行日志、993 张 1600 × 900 原始 PNG（其中工程机位 445 张）。离线包内的 PNG 与源文件逐一相同。[审片包校验值](../Builds/StarPatrol_2A_Photo_R2_Review.zip.sha256) · [解压后页面验证](verify/phase2a/R2-offline-gallery-test.txt)

## 交付与启动

完整解压 ZIP，保留同级的 UnityPlayer.dll、SpaceStationVR_Data 和 MonoBleedingEdge，再双击 SpaceStationVR.exe。选择「完整巡检」体验手动维修。第一次出舱推荐沿 01 至 08 号金杆停靠，完成选做货运，转向太阳翼，最后处理热控。第二班可看极光、负偏角追光和低温收拢。

- [StrictMode 构建记录](verify/phase2a/build.txt) 为 708,244,768 字节，0 errors，5 warnings。仅启用 MainStation。ZIP 为 200,003,114 字节，解压后逐一核对 [180 个文件的 SHA-256](verify/phase2a/R2-files.sha256)。压缩包排除了调试符号目录与验证截图，保留说明、素材署名、字体许可与月球数据来源。
- [ZIP 校验值](verify/phase2a/StarPatrol_2A_Photo_R2.zip.sha256) 为 `af9c1a11626ed4fcfd8d97b91c0b80596092f763ae3e71dfeb5e977fe6222770`。
- [构建日志摘录](verify/phase2a/build-findings.txt) 可见 PICO Platform appID 未配置、URP 地形循环和 PICO 手部描边着色器警告。编辑器退出时还记录了 XR 管理器未初始化的清理提示。未代填平台 ID，未改第三方包。完整构建日志在 [Logs](../Logs/build_StarPatrol_2A_Photo_R2.log)。
- 工作分支 `eva-spacewalk`，HEAD 为 `b65c688`。保留阶段一已有工作区、Science_1216、ArmFix_08 和全部中间构建。未提交、未推送。阶段二 B、C 与阶段三未纳入本次交付。

## 可见变化与验证

### 1　机柜合闸与分段复电

P-01 初始显示 18.6 V。StationMissionManager 将主灯降至基础强度的 20%，辅助光初始系数 24%。四个实体翘板及其见证灯与实际负载联动。第三班主开关半程测得 0.17°，此时电路仍断开。松手回到 −19.00°，只有完成行程才提交。红钮可辅助完成，三柜全手动为 100%，全辅助为 0%。

CabinPowerCascade 从同一合闸事件启动继电器、14 个发光件、10 段顶灯和风机。主舱 0.12–0.64 秒，穹顶 0.66–1.15 秒，后舱 1.16–1.98 秒，风机约 2.9 秒达到额定。飞控 `power_03` 每班合闸仅触发一次。复电完成释放灯带材质覆盖，恢复 1216 的灯光颜色和强度。保留线性色彩、金箔与原星空，不额外开启 ACES、重 Bloom 或暗角。

[同机位读数](verify/phase2a/corridor.csv) 取第三班原始 PNG，按 sRGB 逆变换后用 0.2126 R + 0.7152 G + 0.0722 B 求整幅平均相对亮度。走廊依次为 **0.0506 → 0.0927 → 0.1290 → 0.1316 → 0.1318**。后舱独立机位为 0.0878 → 0.2539 → 0.3731。画面包含设备与人物，数值只用于对比画面变化，不能换算为照度计的 lux。复电后部分顶柜仍有白色高光。

[欠压原图](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-power-dark.png) · [主舱](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-power-core.png) · [穹顶](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-power-dome.png) · [后舱](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-hab-aft.png) · [额定照明](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-power-lit.png)

### 2　近地轨道观测

- 月球采用 NASA SVS CGI Moon Kit 的 LROC 反照率和 LOLA 16 位高程，两份原始文件的 SHA-256 均已核对。[数据许可与署名](Lunar_Data_Credits.md) 记录了来源与用途。月相、太阳位置与伴飞星轨迹为教学模拟。
- OrbitSky 用同一个方向驱动太阳圆盘、舱外主光和光伏法线。月球与太阳视直径约 0.52° 与 0.53°。在穹顶退出摄影取景并注视月球约 0.34 秒，可查看 20 倍月面，移开视线即关闭。放大图用 256 × 256 离屏纹理缓存。
- 月、日与伴飞微星共用一个网格和材质。微星随时间漂移并闪烁。气辉、高纬极光、云下夜侧灯光复用 OrbitalHorizon 原有 Pass。第二班切换高纬航段。没有加入幻想星云。

[月面](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/lunar.png) · [太阳](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/sun-sighting.png) · [极光](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190846/ext-polar.png) · [城市微光](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-night.png) · [伴飞星长焦](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/ext-escort.png)

### 3　舱外实体操作

| 本次实测路线 | 肩 / 肘目标 | 太阳翼起始角和调整方向 | 热控操作 | 货运 / 追光 / 热控面板占画面 |
|---|---|---|---|---|
| 第一班 Lite | 10° / 10° | +60°，按 −15° | 展开，37 → 22 °C | 11.4% / 11.3% / 10.7% |
| 第二班 | 20° / 15° | −60°，按 +15° | 收拢，7 → 19 °C | 10.7% / 11.3% / 10.7% |
| 第三班 | 15° / 20° | +75°，按 −15° | 展开，32 → 22 °C | 11.4% / 11.3% / 10.7% |

三班均以 R2 实际日志首行的 1600 × 900 为准。面积取控制盒正面四角在视口的投影，检查四角都在画面内，不含支杆和头盔讲解栏。

**机械臂**　OrbitPayload 与 OrbitTruss 驱动夹取、肩肘、进给、锁止和回程。每次调节 5°，同轴后光束由琥珀色变绿，沿实际轴向进给 1.95 m。位置与角度须满足 25 mm、5° 容差，保持 0.30 秒。第三班三爪各有 286 个接触顶点，销头径向偏差约 −0.036 至 −0.038 mm。锁止时记录 0.00 mm、0.00°。货箱留座后须等机械臂归位才能登乘。第二班验证了载货暂停、取消回架、重新夹取和提前结束巡游。

**太阳翼**　48 块玻璃合为两个网格。功率按翼面法线与入射方向的点积计算，上限 120 W。预算白线和剩余量都包含 32 W 回充预留。第三班 31 → 120 W，目标 112 W，由缺 81 W 转为余 8 W。第二班 60 → 120 W，目标 102 W。第三班转轴漂移 0.00 mm，功率最大偏差 0.00008 W。达到目标后点 A 主路，在控制盒旁保持 1.4 秒。B 路及功率不足不能通过检查。

**热控**　Cooling 与 CoolingLite 均带控制盒、铰轴、球形支座及六片百叶，驱动四块辐射翼。翼面 −21° 至 18°，百叶 0° 至 77°，盖板打开 161°。换热 1.5 秒，进入 16–26 °C 后合盖，实际落座并完成 0.55 秒锁止才签收。第二班验证错误方向、过早合盖和中途暂停。第三班扫掠 112 次，盖板至支柱、翼面至天线、手套包围盒至盖板分别保留 0.295、0.274、0.647 m。第二班 109 次分别为 0.173、0.274、0.470 m。均为采样和几何近似。

[实际进给](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/cargoFeed.png) · [负角操作](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190846/solar.png) · [正角操作](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/solar.png) · [热控落座](../Builds/StarPatrol_2A_Photo_R2/Validation/1216_190541/thermalClosed.png)

## 自动化门禁和视觉复核

| R2 路线与原始事件 | PASS | FAIL | 运行时错误或异常 | 用时（秒） | PNG 总数 / 工程机位 |
|---|---:|---:|---:|---:|---:|
| [第三班 · 标准](verify/phase2a/player-events.txt) | 313 | 0 | 0 | 182.96 | 138 / 66 |
| [第二班 · 极区与中断](verify/phase2a/ride-events.txt) | 338 | 0 | 0 | 221.88 | 144 / 66 |
| [第一班 · Lite](verify/phase2a/lite-events.txt) | 299 | 0 | 0 | 182.70 | 138 / 66 |
| [解压版 · 红钮辅助](verify/phase2a/assist-events.txt) | 253 | 0 | 0 | 164.47 | 108 / 49 |
| [解压版 · 无喷气](verify/phase2a/trim-events.txt) | 336 | 0 | 0 | 279.87 | 159 / 66 |
| [解压版 · 菜单与巡检](verify/phase2a/proof-events.txt) | 365 | 0 | 0 | 204.13 | 168 / 66 |
| [第一班 · Lite 单独复测](verify/phase2a/isolated-events.txt) | 299 | 0 | 0 | 180.07 | 138 / 66 |

每行是一条完整路线，重复检查不累加成独立功能数。第一班单独复测用于排除并行 Unity 进程对计时的影响。每条均以 FINISHED 结束。[路线清单](verify/phase2a/runs.csv) 给出参数、目录、事件与运行日志校验值。解压版直接从验证过的同一 ZIP 运行。无喷气路线验证全程未启用背包和腕表返航，第一班 Lite 验证幼苗摄影与 T 键返航。菜单专项覆盖键盘焦点、设置、暂停、爬梯及交班后的输入隔离。以上为自动化桌面输入，无人工全程游玩。

[原始 211 项](verify/phase2a/baseline-08.txt) 在第三班 313 项中逐条有序匹配。序号单调递增，保留重复检查和设备身份。只对原肩肘按键 Joint1/Joint3 与新 RMS_Key1/RMS_Key3、BlanketBoard 与 CoolPanel 作名称映射。浮点读数和位置由当次 OrbitPilot 按阈值判断。新增正负偏角提示检查，未用通过总数代替原项比对。Pilot 通过虚拟鼠标和键盘操作，工程相机限于显式 Windows 验证路径。

**独立审片**　沿用一位审片代理交叉查看玩家视角和外部工程机位。供电、天体、货运和热控分别留有 [A1](verify/phase2a/review-A1c.txt)、[A2](verify/phase2a/review-A2g2.txt)、[A3](verify/phase2a/review-A3final.txt)、[A4](verify/phase2a/review-A4e.txt) 记录。[上一版](verify/phase2a/review-Final.txt) 指出“减小偏角”在负角时可能误导。R2 同步更新控制盒、讲解栏、飞控音频、字幕和操作手册，并缩短热控讲解。[R2 复审](verify/phase2a/review-R2.txt) 已通过。

停靠斜撑已移到脚踏板外侧。第一、二、三班手套至支杆采样间隙依次为 84.7、38.0、86.6 mm。局部肘部仍有轻微灰色硬边，腕部与斜撑在某些角度出现投影重叠。静帧不能证明所有动作全程无穿模或音画同步。工程机位可看到第一人称躯干截口。审片页共 34 组，左右相机分次采样，[Edge 桌面和窄屏检查](verify/phase2a/R2-gallery-test.txt) 覆盖图片解码、键盘与区段切换。

## PICO 兼容与性能边界

[移动着色器检查](verify/phase2a/mobile.txt) 覆盖七个着色器，Vulkan 与 GLES3 共 18/18 个 Pass 和接口组合通过，包含光照实例化变体及单独的月面离屏 Pass，共 36 次阶段编译调用。PXR 配置为 Multiview、ARM64、Linear。保留 VisorUIOverlay 和 VisorTMPOverlay 的立体路径、1.22 m 头锁深度及中心安全区，桌面避让不驱动 VR 追踪手柄。Android 帧率目标为 72，PXR 刷新率仍为 Default。

使用 [单独复测](verify/phase2a/isolated-events.txt) 的 R2 Lite 样本，测试时没有其他 Unity 玩家或构建进程。显卡为 GeForce RTX 4060 Ti，Direct3D 11，1600 × 900。每个场景渲染 150 帧，计时包含相机渲染与同步读回一个像素。绘制调用和三角形取中位数。此处没有分离 CPU 和 GPU 耗时。

| 位置 | 参考绘制调用 | R2 绘制调用 | 差值 | 参考三角形 | R2 三角形 | R2 中位数 ms | R2 P95 ms |
|---|---:|---:|---:|---:|---:|---:|---:|
| 菜单 | 13 | 13 | +0 | 2,844 | 2,844 | 1.78 | 3.40 |
| P-01 机柜 | 727 | 703 | -24 | 370,468 | 363,606 | 5.08 | 11.44 |
| 穹顶 | 299 | 296 | -3 | 196,458 | 196,032 | 2.56 | 5.01 |
| 货运 | 303 | 301 | -2 | 594,896 | 564,722 | 3.11 | 4.97 |
| 太阳翼 | 443 | 346 | -97 | 557,600 | 537,738 | 3.62 | 6.22 |
| 热控 | 341 | 348 | +7 | 737,378 | 766,570 | 3.92 | 7.71 |

[参考测量](verify/phase2a/matched-events.txt) 来自实施前源码和模型的独立副本 Ref08c，增加了相同采样器与键鼠移动路径。保留旧流程，用 matched RMS、matched PV 和 matched radiator 接近本版视线。两版几何体、交互 UI 和可见物不同，热控机位前后约差 9 cm。表中差值仅供定位高负载场景。参考进程曾与其他测试并行，故不比较时间增幅。对照样本中，热控增加 7 次绘制、约 2.9 万个三角形。P-01 单独复测的同步读回 P95 为 11.44 ms，在六个位置中最高。真机应优先排查这两个位置。

**真机仍需实测。** [ADB 设备列表](verify/phase2a/adb-R2.txt) 为空。未验证 Android 安装、PICO 双眼成像、跟踪手感、持续 72 Hz 或温升。Unity Mono 的线程分配计数未通过校准，报告为 unavailable。72 Hz 每帧预算 13.89 ms。CPU 和 GPU 各 P95 ≤12.5 ms、增量 CPU ≤0.3 ms、GPU ≤0.8 ms、额外绘制 ≤19、稳态 GC 0 B 是工程目标，尚无真机通过结论。优先用相同视野对比 P-01、穹顶、夹爪、太阳翼和百叶的稳态与运动段，并核对左右眼中文字、太阳遮挡和手柄接触。

## 复验入口

在 SpaceStationVR 根目录运行以下命令。构建脚本拒绝覆盖既有目录，重跑时选用新的 Slot。这里的班次参数采用从 0 开始的内部序号。

```powershell
& .\Tools\Orbit\verify_phase2a.ps1 -Slot StarPatrol_2A_Recheck01
& .\Tools\Orbit\verify_phase2a.ps1 -Slot StarPatrol_2A_Recheck01 -SkipBuild -Label ride -Pilot '-handsOn -rails -motionProbe -shift1 -dual -ride -abortArm -interrupt'
& .\Tools\Orbit\verify_phase2a.ps1 -Slot StarPatrol_2A_Recheck01 -SkipBuild -Label lite -Pilot '-handsOn -rails -motionProbe -dual -orbitLite -sprout -returnKey -profile2A'
```

[标准验证脚本](../Tools/Orbit/verify_phase2a.ps1) · [原项对照脚本](../Tools/Orbit/compare_phase2a.ps1) · [审片页生成器](../Tools/Orbit/phase2a_review.py) · [移动着色器检查脚本](../Assets/_Project/Dawn/Editor/OrbitMobileCheck.cs)
