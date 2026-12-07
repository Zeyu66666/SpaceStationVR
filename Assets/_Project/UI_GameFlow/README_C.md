# 成员 C · UI_GameFlow 使用说明

> 分支 `feat/ui-flow` ｜ 场景 `TestScene_C.unity` ｜ 目录 `Assets/_Project/UI_GameFlow/`

## 一、5 分钟跑起来
1. Unity Hub 用 **2022.3.62f3** 打开克隆下来的工程（不要 New project，不要升级版本）。
2. 等首次导入（2~4 分钟）。
3. 顶部菜单 **星穹巡检官 → ① 一键搭建(字体+场景+Prefab)**。
   - 自动读取 `C:\Windows\Fonts\simhei.ttf` → 生成 `Font/simhei SDF.asset`（中文字体）
   - 自动生成 `Assets/_Project/UI_GameFlow/TestScene_C.unity`
   - 自动把 `Station_HoloTerminal.prefab`、`StationMissionManager.prefab` 存进 `Prefabs/`
4. 点 ▶ Play，用鼠标点「开始巡检」（没头盔也能测）。
5. 选中 `Station_HoloTerminal` → Inspector 里 `StationMissionManager` 右上角 **⋮** → 依次点：
   `CompletePowerRepair()` → `CompleteLifeRepair()` → `CompleteBioRepair()` → 看开窗与结算 → `RestartMission()` 复位。

菜单一览：
| 菜单 | 作用 |
| --- | --- |
| ① 一键搭建(字体+场景+Prefab) | 新场景全自动生成，日常用这个 |
| ② 在当前场景补全全息终端 | 组长合图 `MainStation.unity` 时把终端拖进去用 |
| ③ 仅重建中文字体资产 | 字体变方块时点它 |
| ④ 提交前自检(C-3) | 静态检查：Canvas/射线/按钮/字体/舷窗/Prefab，弹窗给 PASS/FAIL |
| ⑤ 打印 C-3 人工核对清单 | 逐条对勾的测试流程 |

## 二、关键参数（都可在 Inspector 改）
- `shutterClosedHeightRatio = 0.18`：遮光板开窗后**保留初始高度 18%**（不是缩到 18% 之外再缩）
- `sRankSeconds = 120`：总耗时 < 120 秒评 **S**，否则 **A**
- 灯光：`alarmColor`（暗红）/ `normalColor`（冷白）/ `alarmFlickerAmount`（闪烁幅度，0 关闭）

## 三、和成员 B / D 的解耦约定（靠方法名通信，不互相引用类型）
`RestartMission()` 会反射调用场景里**任何**实现了以下方法（无参、无返回值）的组件：
| 方法名 | 谁实现 | 说明 |
| --- | --- | --- |
| `ReleaseSelection()` | 成员 B 的 XR 相关组件 | 先释放手柄/插槽选择再复位 |
| `ResetStation()` | 成员 B 的 RepairStation | 清空三站插入状态、按钮状态 |
| `ResetToSpawn()` | 成员 B 的 ZeroGProp | 配件回出生点、清速度 |
| `ResetForNewRound()` | 任何组件（成员 D 特效/音效） | 也可直接拖进 `customResetTargets` 列表 |

**它们没实现之前也不报错**，只是跳过。等 B/D 的方法名定了，如果不一样，改 `StationMissionManager.cs` 里 `CVars` 的 4 个常量即可。
你的完成事件（给成员 D 绑定）：`OnPowerFixedEvent / OnLifeFixedEvent / OnBioFixedEvent / OnAllFixedEvent / OnMissionResetEvent`。

## 四、给成员 D 的视听接口（声音/特效清单）
| 事件 | 建议声音 | 建议特效 |
| --- | --- | --- |
| `OnPowerFixedEvent` | 电源恢复蜂鸣 | 火花停止 |
| `OnLifeFixedEvent` | 气泡循环 | 氧气气泡启动 |
| `OnBioFixedEvent` | 补光灯咔哒 | 绿色光斑 |
| `OnAllFixedEvent` | 舷窗机械开启 | 窗外光晕 |
| `OnMissionResetEvent` | 警报循环重新开始 | 全部特效复位 |

## 五、提交（GitHub Desktop）
1. 确认顶部 Current branch 是 `feat/ui-flow`。
2. Branch → Update from main（先同步组长的模型/脚本）。
3. Changes 里确认只有 `Assets/_Project/UI_GameFlow/` 下的文件被勾选，**没有** `MainStation.unity`。
4. Summary 按手册填：
   - `feat: 实现空间站任务状态机、灯光切换与舷窗遮光板开启逻辑`
   - `feat: 搭建World Space空间全息终端UI与三大系统航天科普弹窗`
   - `fix: 绑定空间UI按钮点击事件并校验中文字体与射线拦截组件`
5. Commit → Push origin → 跑完「④ 提交前自检」→ 点 Create Pull Request。

## 六、踩坑速查
| 现象 | 处理 |
| --- | --- |
| 中文显示成 □ | 菜单 ③ 重建字体 → 重新 ① 搭建 |
| 手柄点不到按钮 | 菜单 ④ 自检看射线组件；确认 EventSystem 有 XRUIInputModule |
| 点「开始巡检」后新页面按钮点不动 | 已修：每次切页会重建射线缓存；若仍不动，取消勾选再勾选 TrackedDeviceGraphicRaycaster |
| 遮光板不动 | 场景里没有 `Window_Shutter_Top/Bottom` 时 ① 会生成占位板；组长合图时用菜单 ② 补全并用 Inspector 把真实节点拖给 SetShutters 调用 |
| 灯一直是红的 | 能源修好后才切冷白，`CompletePowerRepair()` 之前不会变 |
