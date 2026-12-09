# Pico Neo 3 真机构建配置报告（成员 D 自动生成）

> 生成时间：2026-12-08 17:48:32　｜　操作：应用 PICO 配置
> 本文件由 `Tools → Member D → ② 应用 PICO 真机 Android 配置` 生成，可重复执行。

## 1. PlayerSettings（Android 打包必需）

| 配置项 | 修改前 | 修改后 | 说明 |
| --- | --- | --- | --- |
| 颜色空间 Color Space | Linear | Linear | VR / URP 必须是 Linear，Gamma 会导致 Pico 上颜色发灰、光照错误 |
| Android 脚本后端 | IL2CPP | IL2CPP | ARM64 只支持 IL2CPP |
| Android CPU 架构 | ARM64 | ARM64 | Pico Neo 3 为 ARM64，禁止勾 ARMv7 |
| minSdkVersion | AndroidApiLevel29 | AndroidApiLevel29 | Pico Neo 3 系统为 Android 10（API 29） |
| targetSdkVersion | AndroidApiLevel33 | AndroidApiLevel33 | 与已安装的 platform-33 对齐 |
| 图形 API | Vulkan, OpenGLES3 | Vulkan, OpenGLES3 | Vulkan 优先、GLES3 兜底；Vulkan 异常时可在 Player Settings 里把 GLES3 拖到最上面回退 |
| 纹理压缩 | Android = ASTC | Android = ASTC | 写入 ProjectSettings.asset，克隆后依然生效；ASTC 是 Pico 一体机唯一推荐格式（ETC2 会糊） |

## 2. URP 管线资产（Assets/Settings/URP-PipelineAsset.asset）

| 配置项 | 修改前 | 修改后 | 说明 |
| --- | --- | --- | --- |
| MSAA | 4x | 4x | VR 双眼必须开 4x，否则舱内边缘全是锯齿 |
| HDR | True | True | **必须开启**：主场景 Volume Profile 用了 Bloom + Tonemapping，关 HDR 会让 Mat_Glow_* 发光材质整片失效 |
| 阴影距离 Shadow Distance | 25 | 25 | 舱内 25 米足够，50 米白烧 GPU |
| 主光阴影贴图 | 1024 | 1024 | 1024 对一体机够用 |
| Render Scale | - | 1 | 保持 1，靠 FFR/纹理缩放调性能 |
| 深度图 / 不透明图 | - | 关闭 | 本项目不用需要深度/不透明图的后处理，关掉省 2 次全屏 RT |

> 说明：以上为 D 的性能基线。若最终画质评审要求更高，可把 MSAA 与阴影距离改回，但真机帧率会掉。

## 3. PICO 编辑器接线（打包前必须存在）

- **`Unity.XR.PXR.Settings` 配置对象**：✅ 本次已注册（此前缺失，导致打包 NRE 且 manifest 写不进 VR 标记）
- **`PXR_PlatformSetting`**：✅ 已存在（`Assets/Resources/PXR_PlatformSetting.asset`）

## 4. XR 与 PICO SDK 核对（自动只读检查）

- **Multiview（单通道立体渲染）**：✅ 已开启（stereoRenderingModeAndroid = 1，Multiview）
- **PICO Unity Integration SDK**：✅ 已导入（Loader 脚本：`Packages/com.unity.xr.picoxr/Runtime/Scripts/PXR_Loader.cs`）
- **manifest.json 中的 PICO 包依赖**：❌ 未声明（PICO 以离线包分发，导入后会写入 Packages/packages-lock.json）
- **构建场景列表**：✅ ✓ Assets/_Project/Scenes/MainStation.unity
- **GameDevHQ 目录位置**：✅ 未发现（不会触发 Android 打包报错）
- **MessageQueue.cs / Challenge 命名冲突**：⚠ 发现 MessageQueue.cs，若报 `Challenge` 二义性请显式写 `Pico.Platform.Models.Challenge`

## 5. 尚未完成、需要人工补充的项

1. **PICO Unity Integration SDK**：本机已解压到 `Packages/com.unity.xr.picoxr`（2.5.3）与 `Packages/com.unity.pico.livepreview`（1.0.5）。注意 `.gitignore` 刻意屏蔽了这两个目录（离线包分发），所以**其他成员 clone 后必须自己把同一个压缩包解压到 `Packages/`**，否则 PICO 脚本仍是空引用、真机会黑屏。
2. **Pico 开发者账号 + 设备开发者模式**：真机安装 APK 需要在 Pico 设备上开启「开发者模式」并用 USB 授权。
3. **72 Hz 档位**：刷新率在 Pico 设备端「设置 → 显示」或 PXR_Manager 中锁定；Unity 侧由 `StationPerformanceSettings` 把 targetFrameRate 设为 72。
4. **打包**：`File → Build Settings → Android → Switch Platform → Build`（勾 Development Build 先跑一遍）。APK 体积大，禁止直接 Commit（`.gitignore` 已屏蔽），走 GitHub Releases 上传。

## 6. 一键回退

本报告涉及的两个文件都在 Git 里：`ProjectSettings/ProjectSettings.asset`、`Assets/Settings/URP-PipelineAsset.asset`。
如需回退，在 GitHub Desktop 里对这两个文件右键 `Discard Changes...` 即可。

