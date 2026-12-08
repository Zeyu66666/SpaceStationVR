# 成员 C · UI_GameFlow 使用说明

> 分支 `feat/ui-flow` ｜ 场景 `TestScene_C.unity` ｜ 目录 `Assets/_Project/UI_GameFlow/`

## 一、5 分钟跑起来
1. Unity Hub 用 **2022.3.62f3c1**（本机安装的中国版，版本文件已按 c1 提交）打开工程。
2. 菜单 **星穹巡检官 → ① 一键搭建(字体+场景+Prefab)**。
   - 自动导入 TMP Essentials、生成 `Font/simhei SDF.asset`（中文字体）
   - 生成 `TestScene_C.unity`（相机 / 灯光 / 地面 / 舷窗 / 终端 / EventSystem）
   - 生成 `Prefabs/Station_HoloTerminal.prefab`（**内含唯一的 StationMissionManager**）
3. 点 ▶ Play，用**鼠标**直接点「开始巡检」（已挂 GraphicRaycaster，桌面就能点）。

菜单一览：
| 菜单 | 作用 |
| --- | --- |
| ① 一键搭建(字体+场景+Prefab) | 新场景全自动生成（含占位相机/灯光/地面/舷窗），日常用这个 |
| ② 接入当前主场景(不生成占位物) | 组长合图 `MainStation.unity` 时用：只补终端，**不新增任何占位物件** |
| ③ 仅重建中文字体资产 | 字体变方块时点它 |
| ④ 提交前自检(C-3) | 静态 + 编辑期断言，弹窗给 PASS/FAIL |
| ⑤ 打印 C-3 人工核对清单 | 逐条对勾的测试流程 |
| ⑥ 维修测试面板 | **Play 时按按钮**驱动三站维修，不用翻组件菜单 |
| ⑦ 两轮联调冒烟测试 | 自动进 Play 跑两轮并断言；**菜单模式跑完不退出**，批处理模式跑完自动退出 |

## 二、唯一状态机（重要）
**全场景只有一个 `StationMissionManager`，就是 `Station_HoloTerminal` 上的那一个。**
- UI（HoloUIManager）、三站、成员 D 的视听事件，全部接这一份；
- 仓库里**不再有** `StationMissionManager.prefab`，避免拖进场景后出现两套任务状态；
- 任何脚本要取状态机：`StationMissionManager.Instance`；
- 场景里若误放第二个，Awake 会打印警告，④ 自检会直接判 FAIL。

## 二·五、字体（第一次打开工程必看）
- 字体资产 `Font/simhei SDF.asset` 是**静态图集**，已把界面用到的全部汉字 + 数字 + 标点提前烘进去（含结算页那种运行时才拼接的文字）；
- 因为是静态图集，**跑 Play 不会改写这个 6MB 文件**，提交时不会出现莫名其妙的字体改动；
- 以后**新增中文文案**，需要重新执行 ① 或 ③ 再烘一次，否则新字会显示成 □（④ 自检会提前报出来）。

## 三、舷窗实现（对应评审 P1）
真实 FBX 的层级是这样的（板件与四个标记**全部平级**挂在 `SpaceStation_Root` 下）：

```
SpaceStation_Root
├── Window_Shutter_Top          ← 板件本体（整个节点）
├── Window_Shutter_Top_Closed   ← 闭合标记
├── Window_Shutter_Top_Open     ← 开启标记
├── Window_Shutter_Bottom       ← 板件本体
├── Window_Shutter_Bottom_Closed
└── Window_Shutter_Bottom_Open
```

绑定规则与之一致：
- **板件 = `Window_Shutter_Top` / `_Bottom` 节点本身**，不再要求它下面有子板件；
- 四个标记按**完整名称**找：名字同时含 `closed`/`open` 与 `top`/`bottom`，**先同级、再全场景**；
- 板件、两个标记都是 `[SerializeField]` 字段，随场景/Prefab 实例保存，重开场景不会丢；
- 位移读**标记的世界坐标**（`Closed → Open`），每块板实测移动 **0.85 米**，不再写死 `Vector3.up` 与估算距离；
- 收拢轴 = 标记连线转到板件本地空间后绝对值最大的分量（导入后的竖直轴），沿该轴缩到**初始高度的 18%**；
- `Awake` 若发现引用为空会自动按上述规则重绑；仍绑不上时 ⑥ 面板会显示 ✘，可手动拖。
- 关键参数：`shutterClosedHeightRatio = 0.18`、`shutterDuration = 2.2`、`shutterDelay = 0.6`

## 四、评级规则
**总耗时严格小于 120 秒评 S，恰好 120.0 秒评 A。**（`Grade` 用 `<`，④ 自检里有一条专门断言这个边界）

## 五、和成员 B / D 的解耦约定
`RestartMission()` 会反射调用场景里**任何**实现了以下方法（无参、无返回值）的组件，没实现就跳过、不报错：
| 方法名 | 谁实现 | 说明 |
| --- | --- | --- |
| `ReleaseSelection()` | 成员 B | 先释放手柄/插槽选择再复位 |
| `ResetStation()` | 成员 B 的 RepairStation | 清空三站插入状态、按钮状态 |
| `ResetToSpawn()` | 成员 B 的 ZeroGProp | 配件回出生点、清速度 |
| `ResetForNewRound()` | 任何组件（成员 D 特效/音效） | 也可直接拖进 `customResetTargets` |

方法名不同时，改 `StationMissionManager.cs` 底部 `CVars` 的 4 个常量即可。
你的完成事件：`OnPowerFixedEvent / OnLifeFixedEvent / OnBioFixedEvent / OnAllFixedEvent / OnMissionResetEvent`。

## 六、提交
1. GitHub Desktop 确认分支 `feat/ui-flow`；先 Branch → Update from main。
2. Changes 里**只勾** `Assets/_Project/UI_GameFlow/` 下的文件；
   Unity 打开工程会自动改 `Packages/*`、`ProjectSettings/*`、`Assets/Resources/BillingMode.json` 等，
   这些**一律不要勾**（本机环境差异，提交会污染别人的包源）。
3. 先跑 ④ 自检 + ⑦ 冒烟，全绿再 Commit。
4. Commit 文案沿用：`feat:` / `fix:` / `docs:` 前缀。

## 七、踩坑速查
| 现象 | 处理 |
| --- | --- |
| 中文显示成 □ | 菜单 ③ 重建字体 → 重新 ① 搭建 |
| 鼠标点不到按钮 | ④ 自检看两行：`GraphicRaycaster` 是否启用、`画布正面朝向相机` 的 dot 是否 > 0.3；画布摆反了可把 `ignoreReversedGraphics` 关掉兜底 |
| 手柄点不到按钮 | ④ 自检看 TrackedDeviceGraphicRaycaster |
| 舷窗不动 | ⑥ 面板看「遮光板引用」是否为 ✔；真实 FBX 要求板件是 `Window_Shutter_xxx` 本身、四个标记同级且名字含 Closed/Open + Top/Bottom |
| 能源修好灯还是红的 | 已修（`SetLightsNormal()` 无条件执行）；⑦ 冒烟第一轮就是这个用例 |
| 出现两套任务状态 | 删掉场景里多余的 StationMissionManager，只保留终端上的 |
| 遮光板高度不是 18% | 看 ⑥ 面板显示的 `collapseAxis`，确认板件本地轴与标记方向一致 |