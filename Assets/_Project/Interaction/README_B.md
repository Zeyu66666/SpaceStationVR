# 成员 B · 交互物理（feat/interaction）

> 本目录只属于成员 B：`Assets/_Project/Interaction/`。
> 不修改 `MainStation.unity`、不修改任何 `.fbx`，所有验证都在 `TestScene_B.unity` 里做。

## 一、这一版做了什么

| 手册任务 | 交付物 | 对应脚本 |
| --- | --- | --- |
| Prompt B-1：XR 底座 + 防晕动弧线瞬移 | `Prefabs/VR_Player_Rig.prefab`、`TestScene_B.unity` | `Editor/InteractionSetupWizard.cs`（菜单 ① / ②） |
| Prompt B-2：微重力漂浮 + 防飞失抓放 | `Scripts/ZeroGProp.cs`、`Prefabs/Prop_BatteryCell / Prop_O2Filter / Prop_SpacePlantBox` | `ZeroGProp.cs`（菜单 ③） |
| Prompt B-3：通用插槽吸附 + 按钮重启 + 手柄震动 | `Scripts/RepairStation.cs`、`Prefabs/Station_Power / Station_LifeSupport / Station_BioLab` | `RepairStation.cs`（菜单 ④） |

## 二、怎么用（3 步）

1. 用 **Unity 2022.3.62f3** 打开工程（不要升级版本），等它自动导入完包。
   首次记得在 Package Manager → XR Interaction Toolkit → Samples → **Starter Assets → Import**（B 必做）。
2. 打开菜单 **Tools → 星穹巡检官 → 成员B → ★ 一键生成 B-1~B-3 全部资产**。
   依次生成 3 个道具、3 个工位、`TestScene_B.unity`、`VR_Player_Rig.prefab`。
3. 打开 `TestScene_B.unity` 按 **Play** 自测：
   - 左手摇杆弧线瞬移、45° 阶梯转向；右手射线点按钮、近处抓取配件；
   - 抓电池插进 `Station_Power` 的插槽会"咔"一下并震动；
   - 按下 `Restart_Button_Power` 若插槽里有件 → 控制台打印修复成功并触发 `OnStationRepaired`；
   - 把配件扔出 3 米外，它会自己飘回出生点。

> 交互层还没建时会提示：Project Settings → XR Interaction Toolkit → Interaction Layers
> 新建 `PowerPart`、`LifePart`、`BioPart` 三个层，然后重新执行一键生成。

## 三、给成员 C 的接口

整局重置时，`StationMissionManager.RestartMission()` 里直接调用：

```csharp
// 一次复位三大工位 + 三个配件（会先释放手柄/插槽选择，再回出生点并清空速度）
InteractionSceneResetter.ResetAllInteractions();

// 单个工位也可以单独复位
repairStation.ResetStation();
```

修复成功的事件在 `RepairStation.OnStationRepaired`（UnityEvent），成员 C / D 可在 Inspector 里绑定。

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
