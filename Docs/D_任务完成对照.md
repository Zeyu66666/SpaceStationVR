# 成员 D 交付对照表（对照《队友 B/C/D 零基础实操手册》第五章）

> 分支：`feat/vfx-pico`　｜　目录：`Assets/_Project/VFX_Audio/`、`Docs/`
> 结论：**D-1 ~ D-3 的工程部分已完成并在编辑器内验证通过；真机相关数据（帧率、5 名体验者）待设备与 PICO SDK 到位后补填**（表格已备好，未编造数据）。

---

## 1. 第 0 步：测试场景

| 手册要求 | 完成情况 | 位置 |
| --- | --- | --- |
| 切到 `feat/vfx-pico` 分支 | ✅ 当前分支即是 | — |
| 新建 `TestScene_D.unity` | ✅ 已生成，含相机/灯光/占位模型/三特效实例/音效实例/测试驱动 | `Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity` |
| 拖入 `SpaceStationCore.fbx` 对照摆放 | ⚠ 组长 A 的 FBX 尚未合入（`Assets/_Project/Art_Blender/Models/` 目前只有 `.gitkeep`），已用**同名占位体**替代：`Power_Cabinet (Placeholder)`、`LifeSupport_O2_Tube (Placeholder)`、`Bio_PlantRack (Placeholder)`、`Exterior_Earth (Placeholder)` | 同上 |

> FBX 合入后：把三个特效 Prefab 直接拖到真模型节点上，`EarthRotator` 换挂到真地球即可，脚本无需改动。

---

## 2. Prompt D-1：粒子特效 + 地球自转

| 要求 | 完成情况 | 文件 |
| --- | --- | --- |
| 1. `VFX_PowerSparks` 橙黄电火花，修复后关闭 | ✅ Stretch 拖尾 + 环状喷发 + 随机爆闪簇；默认开启（故障态），`Deactivate()` 关闭 | `Prefabs/VFX_PowerSparks.prefab` |
| 2. `VFX_OxygenBubbles` 青蓝上浮气泡，贴合 `LifeSupport_O2_Tube` 玻璃管，默认关闭，修复后启动 | ✅ 环形贴图 + Alpha 混合 + 低质量噪声扰动；发射盒尺寸 0.12×0.005×0.12（贴合半径约 0.08 m 的管口，真模型到位后可微调 `shape.scale`） | `Prefabs/VFX_OxygenBubbles.prefab` |
| 3. `VFX_BioGrowLight` 绿色光斑 + 补光点光源，默认关闭，修复后启动 | ✅ 绿色柔和粒子 + Point Light（intensity 1.6 / range 3 / 不投影 / 默认 enabled=false） | `Prefabs/VFX_BioGrowLight.prefab` |
| 4. `EarthRotator.cs` 挂 `Exterior_Earth`，1.5 °/s | ✅ `degreesPerSecond = 1.5`，支持暂停/复位/变速 | `Scripts/EarthRotator.cs` |
| 5. 全部移动端低消耗 + URP 兼容 Shader | ✅ 统一 `Universal Render Pipeline/Particles/Unlit`，maxParticles 30~90，无软粒子/无 GPU Instancing，噪声 Low | `Materials/VFX_Mat_*.mat` |

补充：为了让成员 C 用 UnityEvent 直接连线，每个特效根节点都挂了 `VfxStateController`，
对外暴露 `Activate()` / `Deactivate()` / `OnSystemFixed()` / `OnMissionReset()`（无需写代码）。

> ⚠ **接线注意（易错）**：`OnSystemFixed()` 的语义是“打开特效”，**不能直接绑到能源修复事件**。
> 能源区是“修好 = 火花熄灭”，必须绑 `Deactivate()`；生保区与实验区是“修好 = 特效亮起”，绑 `Activate()`（或等价的 `OnSystemFixed()`）。
> 具体对照见文末第 7 节。

---

## 3. Prompt D-2：3D 空间音效管理器

| 要求 | 完成情况 | 文件 |
| --- | --- | --- |
| 6 个 AudioClip 槽位 + 对应 public 播放方法 | ✅ `alertLoop` / `socketSnap` / `buttonClick` / `systemOnline` / `shutterOpen` / `spaceBGM`，方法 `PlayAlertLoop` / `StopAlertLoop` / `PlaySocketSnap(At/AtTransform)` / `PlayButtonClick` / `PlaySystemOnline` / `PlayShutterOpen` / `PlaySpaceBGM` / `StopSpaceBGM` | `Scripts/StationAudioManager.cs` |
| 没有音频文件也不报错 | ✅ `CheckClip()` 只打一次 Warn 后跳过；音源缺失会自动创建 | 同上 |
| 做成 Prefab 放 `Prefabs/` | ✅ BGM / Alert / UI 三条 AudioSource 已配好空间化参数 | `Prefabs/StationAudioManager.prefab` |
| 3D 定位 | ✅ `PlayAt()` 在指定世界坐标创建临时音源（spatialBlend 1、min 1.5 / max 25、Logarithmic、doppler 0），播完自动销毁 | 同上 |
| 供成员 C 事件绑定 | ✅ `HandleAlertOn` / `HandlePowerFixed` / `HandleLifeFixed` / `HandleBioFixed` / `HandleAllFixed` / `HandleMissionReset` | 同上 |
| 免费音效命名清单 | ✅ 6 个槽位的推荐文件名与来源 | `Docs/Pico_Neo3_打包手册.md` 第 3 节 |

---

## 4. Prompt D-3：Pico 真机性能优化与踩坑排查

| 要求 | 完成情况 | 证据 |
| --- | --- | --- |
| 1. 记录 Unity / XRI / PICO SDK 版本与刷新率基线 | ✅ Unity 2022.3.62f3（团队基线）、XRI 2.6.4、PICO SDK 2.5.3、targetFrameRate 72 | `Docs/TestReport.md` 第 1 节 |
| 2. 逐项尝试 Vulkan / ASTC / Multiview / FFR，每次只改一类 | ⚠ 配置已落到工程（Vulkan 优先+GLES3 兜底、ASTC、Multiview 已开、FFR 待真机验证），**真机逐项对比数据待测** | `Docs/Pico_构建配置报告.md` |
| 3. 72 Hz 下以 72 FPS 为目标，记录生保特效段与舷窗开启段帧率 | ⚠ 采集表格已备好（平均/最低/低帧占比/双眼异常），待真机填 | `Docs/TestReport.md` 第 4 节 |
| 4. 检查 PICO SDK 2.5.3、`MessageQueue.cs` 的 `Challenge` 冲突、`GameDevHQ` 目录 | ✅ 自动核对脚本已实现（`Tools → Member D → ③`），当前工程结论：**SDK 2.5.3 已导入**、无 GameDevHQ 目录、`MessageQueue.cs` 存在但离线包已修好 Challenge 冲突 | 同上第 3 节 |

一键配置与只读核对脚本：`Assets/_Project/VFX_Audio/Editor/PicoBuildConfigurator.cs`
（菜单 `Tools → Member D → ②/③`），改动前/后值会写入 `Docs/Pico_构建配置报告.md`，可随时用 GitHub Desktop 回退。

同时新增运行时性能基线 `StationPerformanceSettings.cs`：`targetFrameRate=72`、关 vSync、
Shadow Distance 18、像素光 1、眼睛纹理缩放 1.0、开遮挡网格、常亮不息屏，并打印 XR 设备信息到 Console 备抄报告。

---

## 5. 任务 D-4：真机测试报告与截图

| 要求 | 完成情况 | 文件 |
| --- | --- | --- |
| 1. `Docs/TestReport.md` 记录版本、刷新率、两段帧率、5 名体验者数据 | ✅ 已完成：环境表 + 编辑器实测表 + 真机帧率表（待测）+ 5 人体验表（待测）+ 风险表 | `Docs/TestReport.md` |
| 2. `Docs/Screenshots/` 放真机实拍截图 | ⚠ 现放的是**编辑器渲染预览图**（3 张特效 + 1 张场景全景），真机实拍待设备到位后补 | `Docs/Screenshots/` |
| 3. apk 不进仓库，走 Releases | ✅ 已遵守（未生成/未提交 APK） | — |

截图命名规范见 `Docs/Screenshots/README.md`。

---

## 6. 提交记录（4 次 Commit，按手册规范前缀）

| # | Commit 前缀与说明 | 覆盖内容 |
| --- | --- | --- |
| 1 | `vfx: 制作能源火花、制氧氧气气泡、植物补光粒子特效与地球自转脚本` | 贴图、材质、三个 VFX Prefab、`EarthRotator` / `VfxStateController` / `StationPerformanceSettings` / 测试驱动、资源生成器与预览渲染器 |
| 2 | `vfx: 完成3D空间音效管理器StationAudioManager与音频事件接口` | `StationAudioManager.cs` + 音效 Prefab + `TestScene_D.unity` |
| 3 | `fix: 优化Pico Neo 3真机渲染配置(Vulkan/ASTC/Multiview)并解决打包报错` | PICO 配置脚本、`ProjectSettings.asset`、URP 资产、配置报告 |
| 4 | `docs: 补充Pico Neo 3真机性能测试报告与用户试玩评估记录` | `TestReport.md`、截图、本对照表、打包手册 |

---

## 7. 交给组长的「还需要你确认」清单

1. **PICO SDK**：请确认离线包来源（群文件路径），D 导入后才能打真机包。
2. **组长 A 的 FBX**：`Art_Blender/Models/SpaceStationCore.fbx` 合入 `main` 后，D 把特效挂到真模型上并重拍截图。
3. **成员 C 的事件连线**：`StationMissionManager` 的 `OnPowerFixedEvent/OnLifeFixedEvent/OnBioFixedEvent/OnAllFixedEvent/OnMissionResetEvent` 按下表绑定（参数为 0，直接在 Inspector 里选方法即可）：

   | 成员 C 的事件 | 绑定的方法 | 效果 |
   | --- | --- | --- |
   | `OnPowerFixedEvent` | `VFX_PowerSparks → VfxStateController.Deactivate()` | 能源修好 → 火花熄灭 |
   | `OnLifeFixedEvent` | `VFX_OxygenBubbles → VfxStateController.Activate()` | 生保修好 → 气泡亮起 |
   | `OnBioFixedEvent` | `VFX_BioGrowLight → VfxStateController.Activate()` | 实验区修好 → 补光点亮 |
   | `OnAllFixedEvent` | `StationAudioManager.HandleAllFixed()` | 舷窗开启声 + BGM |
   | `OnMissionResetEvent` | 三个特效各绑 `VfxStateController.OnMissionReset()`，再绑 `StationAudioManager.HandleMissionReset()` | 整局复位 |

   > 能源区**不要**绑 `OnSystemFixed()`——它是“打开特效”，会导致能源修好后火花继续喷。
4. **URP 与 PlayerSettings 改动**：属于全工程共享配置（`Assets/Settings/URP-PipelineAsset.asset`、`ProjectSettings/ProjectSettings.asset`），
   已按 D 的性能基线调整，若画质评审要求更高可回退 MSAA 与阴影距离。
