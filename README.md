# 《星穹巡检官》——VR 空间站失重维修与功能科普体验系统

> 课程：《元宇宙技术基础》期末大作业 | 目标硬件：Pico Neo 3 | 引擎：Unity 2022.3.62f3 LTS (URP) + Blender (Blender MCP)

## 1. 项目简介
本项目是一款基于 Unity XR Interaction Toolkit 开发的虚拟现实航天科普应用。用户将化身空间站驻舱工程师，在模拟微重力环境中完成**能源供电、环控生保、微重力科学实验**三大核心系统的极简维修任务，并在修复后直观见证空间站各项功能的动态运作与全景舷窗外的蔚蓝地球。

## 2. 团队成员与 GitHub 分工
| 成员 | GitHub ID | 核心职责 | 专属工作目录 | 开发分支 |
| :--- | :--- | :--- | :--- | :--- |
| 组长（成员 A） | `@Zeyu66666` | 仓库架构、Blender MCP 建模、AI 道具减面、主场景总装 | `Assets/_Project/Art_Blender/` & `Scenes/` | `feat/art-modeling` |
| 成员 B | `@填写ID` | XR 底座、微重力漂浮物理、抓放与插槽吸附、手柄震动 | `Assets/_Project/Interaction/` | `feat/interaction` |
| 成员 C | `@填写ID` | 3D 空间 UI、航天科普面板、任务状态机、舷窗开启逻辑 | `Assets/_Project/UI_GameFlow/` | `feat/ui-flow` |
| 成员 D | `@填写ID` | 故障/制氧粒子特效、空间音效、Pico 真机优化与测试文档 | `Assets/_Project/VFX_Audio/` & `Docs/` | `feat/vfx-pico` |

## 3. 协作与提交规范（Commit Convention）
- **防冲突原则**：非组长禁止直接修改 `MainStation.unity`，请在各自的 `TestScene_X.unity` 中测试完毕并打包成 **Prefab** 后提交 Pull Request。
- **Commit 前缀规范**：
  - `art:` 3D 模型、材质、贴图更新
  - `feat:` 新增功能脚本、交互机制或 UI
  - `vfx:` 粒子特效、灯光与音频资源
  - `fix:` Bug 修复与 Pico 真机适配调整
  - `docs:` 文档、测试用例与 README 更新

## 4. 环境基线与项目文档
- **统一 Unity 版本**：全组成员请务必安装完全一致的 **`Unity 2022.3.62f3`**，避免 Meta 与序列化格式冲突。
- **已配置序列化与 XR 基线**：`Asset Serialization Mode = Force Text`，`Version Control Mode = Visible Meta Files`，`Active Input Handling = Both`；仓库已内置 `XR Interaction Toolkit 2.6.4` 的 `Starter Assets` 示例及 `XR Plug-in Management` 配置（Android 启用 `PICO`，Windows 启用 `PICO Live Preview`）。
- **PICO SDK 离线包（不走 GitHub）**：为加快全员克隆与拉取速度，约 165 MB 的 PICO SDK 已通过 `.gitignore` 排除。打开工程前请将群内分发的 `SpaceStationVR_PICO_SDK_2.5.3_解压到Packages目录.zip` 解压至 `SpaceStationVR/Packages/` 目录（包含已修复冲突的 `com.unity.xr.picoxr` 与 `com.unity.pico.livepreview`）。
- **建模方式**：空间站核心舱与三工位资产通过 **Blender MCP** 由 AI 协同建模并导出 `.fbx` 至 `Assets/_Project/Art_Blender/Models/`。
- **文档**：
  - [队友 B/C/D 零基础图文实操手册 (Word)](Docs/星穹巡检官_队友BCD零基础实操手册.docx)

## 5. 真机运行配置（Pico Neo 3）
- 记录课程工程的真机基线，再逐项验证 Vulkan、ASTC、Multiview 和 FFR 设置。
- **Target Frame Rate**: 72 FPS（在 Pico Neo 3 的 72 Hz 档位验收）
