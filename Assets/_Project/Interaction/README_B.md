# 成员 B · 交互物理（feat/interaction）

> 本目录只属于成员 B：`Assets/_Project/Interaction/`。
> 不修改 `MainStation.unity`、不修改任何 `.fbx`，所有验证都在 `TestScene_B.unity` 里做。

## 一、这一版做了什么

| 手册任务 | 交付物 | 对应脚本 |
| --- | --- | --- |
| Prompt B-1：XR 底座 + 防晕动弧线瞬移 | `Prefabs/VR_Player_Rig.prefab`、`TestScene_B.unity` | `Editor/RigSetupWizard.cs`（菜单 ① / ②） |
| Prompt B-2：微重力漂浮 + 防飞失抓放 | `Scripts/ZeroGProp.cs`、`Prefabs/Prop_BatteryCell / Prop_O2Filter / Prop_SpacePlantBox` | `ZeroGProp.cs`（菜单 ③） |
| Prompt B-3：通用插槽吸附 + 按钮重启 + 手柄震动 | `Scripts/RepairStation.cs`、`Prefabs/Station_Power / Station_LifeSupport / Station_BioLab` | `RepairStation.cs`（菜单 ④） |

## 二、怎么用（3 步）

1. 用 **Unity 2022.3.62f3** 打开工程（不要升级版本），等它自动导入完包。
2. 打开已提交的 `TestScene_B.unity`。需要重建测试资产时再使用 **Tools → 星穹巡检官 → 成员B → ★ 一键生成 B-1~B-3 全部资产**。
3. 按 **Play** 自测：
   - 左手摇杆弧线瞬移、45° 阶梯转向；用手柄握键抓取配件，瞄准重启按钮后用扳机激活；
   - 抓电池插进 `Station_Power` 的插槽会"咔"一下并震动；
   - 按下 `Restart_Button_Power` 若插槽里有件 → 控制台打印修复成功并触发 `OnStationRepaired`；
   - 把配件扔出 3 米外，它会自己飘回出生点。

> 交互层还没建时会提示：Project Settings → XR Interaction Toolkit → Interaction Layers
> 新建 `PowerPart`、`LifePart`、`BioPart` 三个层，然后重新执行一键生成。

## 三、给成员 C 的接口

总装时，把三个工位的 `OnStationRepaired` 分别接到同一个 `StationMissionManager` 的 `CompletePowerRepair`、`CompleteLifeRepair`、`CompleteBioRepair`。
任务开始后才能触发维修。独立的 B 测试场景可以直接操作工位。

`StationMissionManager.RestartMission()` 会按约定依次调用道具的 `ReleaseSelection()`、工位的 `ResetStation()`、道具的 `ResetToSpawn()`。
复位会同时处理手持、入槽和自由漂浮的道具。独立测试场景需要主动复位时，可以调用 `InteractionSceneResetter.ResetAllInteractions()`。

主场景总装时，`Cabin_Floor` 的 `TeleportationArea` 要与手柄的 `Teleport Interactor` 使用相同交互层。当前底座使用第 31 层（掩码 `1 << 31`）。

## 四、参数一览（与手册一致）

| 参数 | 值 | 位置 |
| --- | --- | --- |
| Rigidbody 重力 | 关闭 | 道具 Prefab |
| 线性阻尼 / 角阻尼 | 1.2 / 0.8 | 道具 Prefab、`ZeroGProp` |
| 抓取移动方式 | Velocity Tracking，松手可抛 | `XRGrabInteractable` |
| 召回触发距离 | 3.0 m | `ZeroGProp.recallTriggerDistance` |
| 召回速度 / 到达阈值 | 2.5 m/s / 0.05 m | `ZeroGProp` |
| 插槽触发球半径 | 0.25 m 起 | 各工位 `Socket_*` |
| 震动振幅 / 时长 | 0.5 / 0.2 s | `RepairStation` |

## 五、自检清单

- [ ] `Interaction/Prefabs/` 下 7 个 prefab 都在，且没有丢脚本（Inspector 不显示 Missing）。
- [ ] 正确件能吸附、错误件吸不进去（交互层过滤）。
- [ ] 插好后拔掉再按按钮 → 不触发修复。
- [ ] 松手漂远超过 3 米 → 自动飘回出生点，速度归零。
- [ ] 按 `Tools → 星穹巡检官 → 成员B → ⑤ 提交前自检` 全部通过。
