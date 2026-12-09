# Screenshots 目录说明

用于归档成员 D 的验收截图，**真机实拍优先**，编辑器预览图仅作补充。

## 命名规范

| 类型 | 命名 | 示例 |
| --- | --- | --- |
| 真机实拍（Pico 内录 / 手机拍摄头显画面） | `Pico_<主题>_<序号>.png` | `Pico_生保气泡_01.png` |
| 编辑器特效预览 | `Preview_VFX_<特效名>.png` | `Preview_VFX_PowerSparks.png` |
| 场景全景 | `TestScene_D_Overview.png` | — |
| 性能面板 / Profiler 截图 | `Perf_<片段>_<序号>.png` | `Perf_舷窗开启_01.png` |

## 当前已有文件（编辑器渲染，非真机）

| 文件 | 内容 |
| --- | --- |
| `Preview_VFX_PowerSparks.png` | 能源故障火花（Stretch 拖尾，加色混合） |
| `Preview_VFX_OxygenBubbles.png` | 生保制氧气泡（环形贴图，Alpha 混合） |
| `Preview_VFX_BioGrowLight.png` | 植物补光（柔和绿光斑，加色混合） |
| `TestScene_D_Overview.png` | TestScene_D 全景（三系统特效同时激活的「修好之后」状态） |

以上 4 张由 `Tools → Member D → ④/⑤` 自动渲染，
**用于提前排查紫红材质 / 黑块 / Shader 不兼容 URP 的问题**，不能替代真机验收截图。

## 真机截图待补清单

1. 头显内实拍：能源区火花（故障态）
2. 头显内实拍：生保区气泡（修复后）
3. 头显内实拍：实验区补光（修复后）
4. 舷窗开启动画中截图
5. PXR 性能面板 / Profiler 帧率读数（对应 `Docs/TestReport.md` 第 4 节）

> 注意：APK 体积大且已被 `.gitignore` 屏蔽，不要提交 apk；截图 PNG 可以正常提交。
