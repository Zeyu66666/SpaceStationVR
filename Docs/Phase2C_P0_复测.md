# 阶段二 C · P0 复测记录

2026-12-17　Windows x64 · Unity 2022.3.62f3 · 第三班 · 1600 × 900

[启动标准版](../Builds/StarPatrol_2C_P0_R3/SpaceStationVR.exe) ｜ [修前录像](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/motion.mp4) ｜ [修后录像](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/motion.mp4) ｜ [原 211 项对应表](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/baseline-coverage.csv)

## 复现与修改

- **伸手和换杆**　以关节修正版为基础用同一条手修路线复现。握稳时接触正常，接近 02 号杆时腕环却与袖口错开 56.321 mm，转到 03 号杆时上臂末端与肘点错开 13.450 mm。第一版消除了腕环误差，仍有最高 25.800 mm 的短暂肘部误差。最终版按最后一次手掌姿态反算两段袖长，未握稳时收回超出可达范围的手和前臂，握稳后保持抓点。桌面修正排除跟踪手柄。
- **肘部灰边**　标准和 Lite 两套模型都把肘部凸褶并入主袖管，去掉屈肘时露出的独立灰圈端盖。调整手套织物底色和光滑度，保留金属腕环、橙色锁止带和压边。
- **斜撑**　原版停靠静帧中，手套网格顶点到支杆的最近距离为 40.7 mm，斜视重合属于投影。离开机械臂时情况不同，128.2747–128.6044 s 左臂进入斜撑包络，128.3963 s 两条中心线最近约 0.02 mm，侧视也能看见杆穿过袖管。移至舱体固定底座后，第二版在 08 号杆和回收时又出现右肘干涉。最终版增加立柱与转接头，从抓杆路线的上方接入面板后座，面板朝向由人所在位置和竖直方向决定，原地转头不带动面板。
- **复电顶柜**　只对上部柜面非发光、非金属层的高光做平滑压缩。下表取同一住舱机位，坐标从左上角算起，近白像素要求 R、G、B 三通道都 ≥ 250。

| 取样 | 修前 | 修后 |
|---|---:|---:|
| 左上 440 × 180 近白占比 | 57.023% | 0.576% |
| 右上 400 × 180 近白占比 | 58.499% | 0.129% |
| 左下 340 × 370 平均通道亮度，满值 255 | 165.62 | 165.63 |

| 同机位 | 修前 | 修后 |
|---|---|---|
| 复电后住舱 | ![修前顶柜](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/ext-hab-lit.png) | ![修后顶柜](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-hab-lit.png) |
| 01 号杆袖管 | ![修前袖管](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/ext-hold1.png) | ![修后袖管](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-hold1.png) |
| 停靠斜视 | ![修前停靠](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/ext-arm.png) | ![修后停靠](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-arm.png) |
| 离开机械臂约 1.37 秒 | ![修前杆穿过左袖](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/motion/side-00556.jpg) | ![修后左袖与支撑分离](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/motion/side-00554.jpg) |

[停靠全景](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-dock-support.png) · [法兰底座](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-dock-foot.png) · [转接头](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-dock-swivel.png) · [面板后座](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-dock-joint.png) · [腕环背光](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/ext-dock-wrist0.png) · [02 拉动侧看](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/pullSide2.png) · [同姿势工程视角](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/ext-pullSide2.png) · [握稳侧看](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/turn2_48_90.png)

## 测量方法

录像左侧为玩家，右侧为同步工程机位。原始双机位按约 80 ms 间隔采集，按实际时间戳合成无声视频，略去复电和出舱之间的非测试时段。数值记录独立于录屏，在每个有效模拟帧的 IK 完成后采样双臂。原始 CSV 里 side 为 0 表示左手，1 表示右手。pair 为 0 的帧仅测量，没有相机读回。

肘点、前臂、腕环、手套按半径 87、87、69、75 mm 的球或胶囊体估算。支撑按有限长杆体测量，新增转接头另留 125 mm 球形包络。表中间隙取同一阶段双手最小值，负值标记需要复核的时刻。停靠时另对手套蒙皮网格采样。连接误差取上臂末端到肘点以及前臂末端到腕环插口的距离。复电时没有舱外支撑参与，间隙列记为 inf。

复查脚本把包络间隙小于零、接缝大于 0.1 mm 或腕角超过 18° 的手部采样列入 alerts.csv。[最初的异常明细](../Builds/StarPatrol_2C_P0_Before/Validation/1217_000338/alerts.csv)记录了 798 条，[中间版支路异常](../Builds/StarPatrol_2C_P0_R2_LiteCheck/Validation/1217_001401/alerts.csv)记录了 781 条。下面只统计完整跑完的 R3 路线，开场中断的两次启动不计入。

## R3 结果

| 路线 | 通过项 | 双臂同步模拟帧 | 异常采样 | 证据 |
|---|---:|---:|---:|---|
| 标准版手修、夹取和热控 | 326 | 84,174 | 0 | [事件](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/events.txt) · [统计](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/summary.csv) · [逐帧](../Builds/StarPatrol_2C_P0_R3/Validation/1217_002014/motion.csv) |
| Lite 桌面支路、12 根杆共 16 次抓握 | 347 | 199,173 | 0 | [事件](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/events.txt) · [统计](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/summary.csv) · [逐帧](../Builds/StarPatrol_2C_P0_R3_LiteCheck/Validation/1217_002024/motion.csv) |

| 双手到各支杆的最小估算间隙，单位 mm | 肘点 | 前臂 | 腕环 | 手套 |
|---|---:|---:|---:|---:|
| 标准版停靠 | 706.78 | 619.77 | 593.06 | 548.59 |
| 标准版货运 | 708.95 | 512.97 | 400.26 | 236.41 |
| 标准版离开机械臂 | 568.24 | 534.58 | 428.16 | 269.46 |
| Lite 08 号杆 | 645.14 | 645.14 | 736.30 | 790.61 |
| Lite 松杆、滑行与回收 | 714.33 | 714.33 | 746.53 | 739.66 |

两条路线的最大肘部与腕环接缝误差均不超过 0.001 mm，最大腕角 17.8°。Lite 版 01、02 号杆握稳后转头，准星到袖管近似轮廓的最小净距分别为 35、27 mm。标准版停靠时手套网格顶点到斜撑的最小距离为 610.7 mm。夹取锁止偏差为 0.00 mm，热控盖到支杆的最小距离为 178 mm。

标准版修后录像有 971 对同步画面，时长 84.28 秒，已完成解码检查。Lite 支路记录逐帧数值和关键截图。复跑时在 [验证脚本](../Tools/Orbit/verify_phase2b.ps1) 的 Pilot 参数中分别使用以下两组开关，输出目录需另取新名。用 [复查脚本](../Tools/Orbit/review_phase2c.py) 读取运行目录，传入 `--ffmpeg` 和可执行文件路径即可合成双机位录像。

```text
-handsOn -rails -motionProbe -shift2 -dual -p0
-orbitLite -rails -branches -jointProbe -motionProbe -shift2 -dual -p0 -p0TraceOnly
```

[Android 着色器检查](../Logs/P0_R3_Android.log) 通过 18/18 组，项目已切回 Android。Windows 构建有 1 条 PICO App ID 未配置警告。这里的通过结论限于已测桌面路线，未进行 PICO 真机、真人全流程或所有自由动作测试。支架走线护套和不同光照下的织物一致性仍按 C8-01、C9-01 单列。
