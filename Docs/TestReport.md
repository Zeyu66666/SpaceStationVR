# 《星穹巡检官》成员 D 真机测试报告（Pico Neo 3）

> 负责人：成员 D（分支 `feat/vfx-pico`）
> 测试对象：`Assets/_Project/VFX_Audio/Scenes/TestScene_D.unity` 与三套视听特效
> 状态说明：**本报告分两部分** —— ①「编辑器内已验证」（本次已完成，数据真实）②「Pico Neo 3 真机待实测」（表格已备好，等设备/ SDK 到位后填写）。

---

## 1. 测试环境与版本基线

| 项目 | 值 | 备注 |
| --- | --- | --- |
| Unity 版本 | 2022.3.62f3（团队基线） | 仓库 `ProjectVersion.txt` 锁定为基线版本；本机若装的是中国版 `2022.3.62f3c1`，需在本机临时改 ProjectVersion 才能被 Hub 打开（同一 LTS 补丁，**该改动不提交**） |
| 渲染管线 | Universal RP 14.0.12 | URP-PipelineAsset：MSAA 4x、**HDR 开**（Bloom + Tonemapping 依赖）、Shadow Distance 25、Render Scale 1 |
| XR Interaction Toolkit | 2.6.4 | Starter Assets 已导入 |
| XR Plugin Management | 4.4.0 | Android 侧 Loader 指向 PICO |
| Color Space | Linear | 由 Gamma 修正为 Linear（VR / URP 必需） |
| 目标硬件 | Pico Neo 3（Android 10 / API 29 / ARM64） | 72 Hz 档位 |
| 目标帧率 | 72 FPS | `StationPerformanceSettings.targetFrameRate = 72`，vSync 关闭 |
| 图形 API | Vulkan（首选）/ OpenGLES3（兜底） | 见 `Docs/Pico_构建配置报告.md` |

> ⚠ **PICO Unity Integration SDK 2.5.3+ 目前未导入仓库**。`Assets/XR/Loaders/PXR_Loader.asset` 引用的 PICO 脚本已丢失（详见 `Docs/Pico_构建配置报告.md` 第 3 节）。
> 因此 **第 4、5 节的真实设备数据尚无法采集**，表格留空待填，不会用估算值冒充。

---

## 2. 特效清单与性能预算

| 特效 | Prefab | 粒子数上限 | 附加光源 | 材质 / Shader | 默认状态 |
| --- | --- | --- | --- | --- | --- |
| 能源故障火花 | `VFX_PowerSparks.prefab` | 90（实测屏幕内约 8~14） | 无 | `VFX_Mat_PowerSparks` / URP Particles Unlit（Additive + Stretch 拖尾） | 开局播放（故障态） |
| 生保制氧气泡 | `VFX_OxygenBubbles.prefab` | 40 | 无 | `VFX_Mat_OxygenBubbles` / URP Particles Unlit（Alpha 混合，环形贴图） | 关闭，生保修复后开启 |
| 植物培育补光 | `VFX_BioGrowLight.prefab` | 30 | 1 个 Point Light（无阴影，range 3） | `VFX_Mat_BioGrowLight` / URP Particles Unlit（Additive） | 关闭，实验区修复后开启 |

移动端控制手段：全部 `Particles/Unlit`（不受光、无光照计算）、`maxParticles` 30~90、无 GPU Instancing、无软粒子、噪声模块用 `Low` 质量、光源不投影；补齐的柔边贴图 64×64 无 mipmap、无压缩。

---

## 3. 编辑器内已验证（✅ 本次实测）

| 检查项 | 结果 | 证据 |
| --- | --- | --- |
| 全部 D 脚本编译 | ✅ 0 error / 0 warning | Unity batchmode 执行 `Tools → Member D → ①` 的编译与生成日志 |
| 三个粒子 Prefab 生成 | ✅ | `Assets/_Project/VFX_Audio/Prefabs/` |
| 粒子 Shader 走 URP 路径 | ✅ `Universal Render Pipeline/Particles/Unlit` | 三份材质均解析到该 Shader，**无紫红（missing shader）现象** |
| 特效目视检查 | ✅ 三张预览图均正常出图，颜色/透明度/叠加关系正确 | `Docs/Screenshots/Preview_VFX_*.png` |
| 音效管理器空槽位不报错 | ✅ 未导入音频时只打印一次 Warn，不抛异常 | `StationAudioManager.CheckClip()` |
| 音效管理器 Prefab | ✅ 含 BGM / Alert / UI 三条 AudioSource | `Prefabs/StationAudioManager.prefab` |
| TestScene_D 场景 | ✅ 相机、灯光、占位模型、三个特效实例、音效实例、测试驱动齐备 | `Docs/Screenshots/TestScene_D_Overview.png` |
| 地球自转脚本 | ✅ 挂在 `Exterior_Earth (Placeholder)` 上，1.5 °/s | `EarthRotator.cs` |

**编辑器内局限**：无法测真实帧率、双眼立体一致性、手柄音效空间定位，这三项必须上真机。

---

## 4. Pico Neo 3 真机帧率记录（⏳ 待实测）

测试方法：设备锁定 72 Hz；`adb logcat` + PXR 性能面板 / Unity Profiler (Attach to Player) 采集 60 秒；两段场景各跑 3 次取平均。

| 测试片段 | 时长 | 平均 FPS | 最低 FPS | 低于 72 的帧占比 | 双眼渲染异常（单眼黑屏/错位/发紫） | 备注 |
| --- | --- | --- | --- | --- | --- | --- |
| ① 生保区：氧气气泡特效常开 + 舷窗观察地球 | 60 s | 待测 | 待测 | 待测 | 待测 | 重点观察气泡半透明叠加开销 |
| ② 舷窗开启片段：遮光板动画 + 舷窗音 + BGM + 三特效同时开 | 30 s | 待测 | 待测 | 待测 | 待测 | 峰值负载，重点看是否有掉帧卡顿 |

补充记录位：

- 设备型号 / 系统版本：待填
- Unity / XRI / PICO SDK 版本（真机打包时）：待填
- 实际刷新率（PXR 面板读数）：待填
- 渲染配置：Vulkan ✅ / ASTC ✅ / Multiview ✅ / FFR（建议开启 1/2，待测）
- 发热与降频：连续运行 10 分钟后帧率是否衰减：待填

> 若 ① 掉帧：优先检查气泡 `maxParticles` 与是否误开软粒子；若 ② 掉帧：优先降低 MSAA（4→2）或缩短 Shadow Distance，而不是砍特效数量。

---

## 5. 用户体验测试记录（⏳ 待实测，5 名体验者）

每人完整走一遍「开始巡检 → 修好三区 → 开窗结算」，记录机器计时与主观感受。晕动自评分 1~5（1 = 完全不晕，5 = 明显眩晕，需停止）。

| 编号 | 身份 | 通关耗时 (s) | 评级 | 晕动自评 (1~5) | 科普问答（前 / 后，满分 5） | 备注（哪一步卡住） |
| --- | --- | --- | --- | --- | --- | --- |
| T1 | 待填 | 待测 | 待测 | 待测 | 待测 | |
| T2 | 待填 | 待测 | 待测 | 待测 | 待测 | |
| T3 | 待填 | 待测 | 待测 | 待测 | 待测 | |
| T4 | 待填 | 待测 | 待测 | 待测 | 待测 | |
| T5 | 待填 | 待测 | 待测 | 待测 | 待测 | |

统计口径：耗时为 `StationMissionManager` 记录的「点击开始 → 三项修复完成」秒数；评级 < 120 s 为 S，其余 A（规则见成员 C 的 `StationMissionManager.cs`）。

---

## 6. 已知风险与后续动作

| 风险 | 影响 | 处理 |
| --- | --- | --- |
| 真机打包失败卡在 `Gradle build failed` | 新机器首次打包时 Android SDK 许可证未接受（与代码无关） | 按 `Docs/Pico_Neo3_打包手册.md` 第 4.0 节执行 `sdkmanager --licenses` |
| 真机黑屏、Logcat 无 XR 初始化 | PICO SDK 未解压到 `Packages/`（`.gitignore` 屏蔽了该目录） | 把离线包解压到 `Packages/` 后重开工程 |
| 音频素材未导入 | 目前全场静音（不报错） | 按 `Docs/Pico_Neo3_打包手册.md` 的免费音效清单补 6 个 Clip |
| 正式场景 `MainStation.unity` 尚无特效挂点 | 特效只在 TestScene_D 生效 | 组长 A 已合入 `SpaceStation_Interior.fbx` 与 `MainStation.unity`，下一步把三个 Prefab 挂到真实舱体节点上。接线时**能源区绑 `Deactivate()`**（修好=火花灭），生保/实验区绑 `Activate()`（修好=特效亮），不要统一用 `OnSystemFixed()` |
| 首帧 `Instantiate` 音频临时对象 | 极高频吸附可能产生 GC | 目前每次吸附一次性创建/销毁，频率低可接受；若后续压力大改为音源池 |
| 编辑器 Preview 图非真机截图 | 不能作为「真机验收」证据 | 真机截图另存 `Docs/Screenshots/` 并按命名规范补充 |

---

## 7. 复现方式（给组长复检用）

Unity 菜单 `Tools → Member D`：

1. **① 生成粒子特效·音效 Prefab·TestScene_D** —— 重建全部材质/贴图/Prefab/测试场景（幂等，可反复执行）。
2. **② 应用 PICO 真机 Android 配置** —— 应用 IL2CPP / ARM64 / API 29→33 / Vulkan+GLES3 / ASTC / Linear / URP 性能基线，并在 `Docs/Pico_构建配置报告.md` 记录改前改后。
3. **③ 只读核对 PICO 配置** —— 不改任何设置，只在 Console 打印 XR / PICO / 踩坑项核对结果。
4. **④ 渲染特效预览图（PNG）** —— 输出 `Docs/Screenshots/Preview_*.png`。
5. **⑤ 渲染 TestScene_D 全景图** —— 输出 `Docs/Screenshots/TestScene_D_Overview.png`。

TestScene_D 操作：按 `1` 切换能源火花，`2` 切换氧气气泡，`3` 切换植物补光，`4` 模拟「全部修好」，`R` 整局重置（对应成员 C 的重置事件）。

---

## 8. Android Development Build 构建记录（✅ 已实际产出）

| 项目 | 值 |
| --- | --- |
| 构建时间 | 2026-12-08 17:49 |
| 产物 | `Builds/SpaceStationVR_Dev.apk`（41.3 MB，43,327,238 字节） |
| 包名 | `com.DefaultCompany.SpaceStationVR` |
| 脚本后端 / 架构 | IL2CPP / ARM64 |
| minSdk / targetSdk | 29 / 33 |
| 图形 API | Vulkan（首选）→ OpenGLES3（兜底） |
| 构建结果 | ✅ 成功，**0 error**，11 warning |
| 构建耗时 | 0.4 分钟（增量）/ 5.0 分钟（首次全量） |
| 设备连接 | ❌ 当前 ADB 未检测到设备，尚未安装到真机 |

### 已通过 APK 内 AndroidManifest 验证的项

| meta-data | 值 | 含义 |
| --- | --- | --- |
| `pvr.app.type` | `vr` | ✅ 会被 Pico 识别为 VR 应用（关键项） |
| `rendering_mode` | `0x1` | ✅ Multiview 单通道立体渲染 |
| `pvr.sdk.version` | `XR Platform_2.5.3` | ✅ PICO SDK 版本正确 |
| `color_Space` | 1 | ✅ Linear 色彩空间 |

> 首轮构建曾出现 3 个 `NullReferenceException`（`PXR_BuildProcessor` / `PlatformPreprocessor` / `PXR_Manifest`），根因是工程缺少 `EditorBuildSettings` 中键为 `Unity.XR.PXR.Settings` 的配置对象，导致 PICO 的构建脚本取不到设置，AndroidManifest 里的 VR 标记写不进去。已在 `Tools → Member D → ②` 中补注册，复打包后 **0 error**，manifest 校验通过。
>
> **换机器复现注意**：在未打包过的机器上首次构建时，Gradle 可能因 Android SDK Platform 33 许可证未接受而失败。这不是代码问题，按 `Docs/Pico_Neo3_打包手册.md` 第 4.0 节接受许可证后即可复现本记录中的成功结果。

### 装到 Pico Neo 3 的步骤

1. 头显：`设置 → 通用 → 关于本机`，连点版本号 7 次开启开发者模式
2. USB 连接电脑，头显里点「允许 USB 调试」
3. 执行：`adb install -r Builds\SpaceStationVR_Dev.apk`
4. 设备端把刷新率固定为 72 Hz 后再启动应用
