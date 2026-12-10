# Pico Neo 3 打包与配置手册（成员 D 专用）

> 目标：把工程打成 APK 装进 Pico Neo 3，锁定 72 Hz，跑通 `TestScene_D`。
> 所有命令和菜单都是照着点就能用的，不需要记命令行。
> 配置改动会自动记录在 `Docs/Pico_构建配置报告.md`。

---

## 0. 环境自检（一次性）

| 检查项 | 怎么看 | 应显示 |
| --- | --- | --- |
| Unity 2022.3.62f3 | Unity Hub → Installs | `2022.3.62f3` 已安装（团队基线） |
| Android Build Support | 同上，点版本右侧齿轮 → Add modules | Android Build Support + OpenJDK + SDK & NDK Tools 全勾 |
| 工程进度 | Hub → Projects → `SpaceStationVR` | 能正常打开（打不开见下节 0.1） |
| 分支 | GitHub Desktop 顶部 Current branch | `feat/vfx-pico` |

本机已确认：Android 播放器位于
`<Unity 安装目录>\Editor\Data\PlaybackEngines\AndroidPlayer`，SDK/NDK/OpenJDK 齐全。
（本机实测路径为 `D:\unity\2022.3.62f3c1\...`，因为这台机器装的是中国版 `c1`，见 0.1。）

### 0.1 工程打不开（`MISSING_EDITOR_VERSION`）

Unity Hub 要求版本号**一字不差**。团队基线是国际版 `2022.3.62f3`；如果你本机装的是中国版
`2022.3.62f3c1`，Hub 会拒绝打开。处理：把 `ProjectSettings/ProjectVersion.txt` **在本机临时改成**

```
m_EditorVersion: 2022.3.62f3c1
m_EditorVersionWithRevision: 2022.3.62f3c1 (1623fc0bbb97)
```

它和 `2022.3.62f3` 是同一个 LTS 补丁，只是中国版后缀不同。

> ⚠ **这个改动只在本机用，绝对不要提交。** 仓库里 `ProjectVersion.txt` 必须保持团队基线
> `2022.3.62f3`，否则用国际版的成员会同样打不开工程。提交前在 GitHub Desktop 里取消勾选该文件。

---

## 1. 导入 PICO Unity Integration SDK 2.5.3+

仓库里没有这个包（组内约定用离线包分发），当前 `Assets/XR/Loaders/PXR_Loader.asset`
是**空脚本引用**，所以现在打 Android 包会黑屏。步骤：

1. 从群文件 / Pico 开发者官网下载 `PICO Unity Integration SDK`（2.5.3 或更新）。
2. `Window → Package Manager → 左上角 + → Add package from tarball...`（`.tgz`）
   或者 `Assets → Import Package → Custom Package...`（`.unitypackage`）。
3. 导入完成后：`Edit → Project Settings → XR Plug-in Management → Android 选项卡 → 勾选 PICO`。
4. 回到 `Tools → Member D → ③ 只读核对 PICO 配置`，Console 应打印
   `PICO Unity Integration SDK：✅ 已导入`。

> 注意：PICO SDK 的包本身体积很大，`.gitignore` 已按团队约定屏蔽
> （`/Packages/com.unity.xr.picoxr/`），走离线包分发；但导入后 Unity 重新生成的
> `Assets/XR/Loaders/` 里 Loader 资产、`Packages/packages-lock.json` 的变化**需要提交**，
> 否则别人 clone 下来 XR 配置对不上。

---

## 2. 应用真机配置（一条命令搞定）

菜单：`Tools → Member D → ② 应用 PICO 真机 Android 配置`

它会做这些事，并把改前改后写进 `Docs/Pico_构建配置报告.md`：

- Color Space：Gamma → **Linear**
- Android 脚本后端：**IL2CPP**，CPU 架构 **ARM64**（ARM64 只能 IL2CPP）
- minSdk **29**（Android 10）、targetSdk **33**（本机已装 platform-33）
- 图形 API：**Vulkan** 优先，**OpenGLES3** 兜底
- 纹理压缩：**ASTC**
- URP 资产：**MSAA 4x**、**HDR 开**（必须开：主场景 Volume 用了 Bloom + Tonemapping）、Shadow Distance **25**、主光阴影贴图 **1024**、Render Scale 1、深度图/不透明图关

改完在 `Project Settings → Player → Android` 里核对一眼即可。

---

## 3. 音频素材补齐（可选，但会影响验收）

要求 6 个 Clip，命名建议（放到 `Assets/_Project/VFX_Audio/Audio/`）：

| 槽位 | 建议文件名 | 时长 | 免费无版权来源 |
| --- | --- | --- | --- |
| alertLoop | `SFX_AlertLoop.wav` | 2~4 s 循环 | freesound.org（CC0 筛选）/ pixabay audio |
| socketSnap | `SFX_SocketSnap.wav` | 0.1 s | 同上（搜 "latch click"） |
| buttonClick | `SFX_ButtonClick.wav` | 0.1 s | 同上（搜 "ui click"） |
| systemOnline | `SFX_SystemOnline.wav` | 1~2 s | 同上（搜 "power up"） |
| shutterOpen | `SFX_ShutterOpen.wav` | 1~2 s | 同上（搜 "hydraulic door"） |
| spaceBGM | `BGM_Space.wav` | 60 s+ 循环 | 同上（搜 "ambient space"） |

导入设置：`Load Type = Compressed In Memory`（BGM 用 `Streaming`），
`Force To Mono` 对 3D 音效建议勾上（省内存），`Preload Audio Data` 保持默认。

填完进 `Assets/_Project/VFX_Audio/Prefabs/StationAudioManager.prefab` 的 Inspector，把 Clip 拖进对应槽位。
**没填也不会报错**（脚本会打一条 Warn 后跳过）。

---

## 4. 打包

### 4.0 先接受 Android SDK 许可证（Gradle 失败的常见原因）

首次在**新机器**上打包时，Gradle 可能因为 **Android SDK Platform 33 许可证未被接受**而失败。
这个时候 Unity 导出工程和 IL2CPP 阶段都已经通过，报错出现在最后的 Gradle 步骤，
很容易被误判成代码或 PICO SDK 的问题。**这不是构建错误，是环境未授权。**

用 Unity 自带的 sdkmanager 一次性接受全部许可证（本机已实测通过）：

```powershell
$unity = "D:\unity\2022.3.62f3c1"          # 换成你自己的 Unity 安装根目录
$sdk   = "$unity\Editor\Data\PlaybackEngines\AndroidPlayer\SDK"
$jdk   = "$unity\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK"

$env:JAVA_HOME = $jdk
$env:PATH = "$jdk\bin;" + $env:PATH

("y`n" * 12) | & "$sdk\cmdline-tools\6.0\bin\sdkmanager.bat" --sdk_root="$sdk" --licenses
```

执行成功的标志是最后一行输出 `All SDK package licenses accepted`，
并且 `$sdk\licenses\` 下出现 8 个文件：

```
android-googletv-license        android-sdk-license
android-googlexr-license        android-sdk-preview-license
android-sdk-arm-dbt-license     google-gdk-license
microxr-sysimage-license        mips-android-sysimage-license
```

> 注意：`JAVA_HOME` 必须指向 Unity 自带的 OpenJDK，不要用系统装的其他 JDK，
> 否则 sdkmanager 可能因版本不兼容直接退出。

接受完许可证后，用 `Tools → Member D → ⑪ 打包 Android Development Build` 重试即可。
成功标志：Console 出现 `✅ 打包成功`、`错误 0`，且 `Builds/SpaceStationVR_Dev.apk` 生成。

### 4.1 正式步骤

1. `Tools → Member D → ② 应用 PICO 真机 Android 配置`（已做过可跳过）。
2. `File → Build Settings → 左侧选 Android → Switch Platform`。
   - 切平台会**重新导入整个工程**，第一次 3~10 分钟，属正常。
3. `Add Open Scenes` 或把 `TestScene_D.unity` 拖进 Scenes In Build。
   正式版应放 `MainStation.unity`（组长 A 合图后）。
4. 勾 `Development Build` + `Autoconnect Profiler` 先跑一遍方便看帧率。
5. `Player Settings → Other Settings`：
   - `Package Name`：`com.DefaultCompany.SpaceStationVR`
   - `Minimum API Level`：Android 10.0 (API 29)
   - `Target API Level`：API 33
   - `Scripting Backend`：IL2CPP，`Target Architectures`：只勾 ARM64
6. 点 `Build`，产出 APK（建议放 `Builds/`，`.gitignore` 已屏蔽 apk，**不要 Commit**）。
   也可以直接用菜单 `Tools → Member D → ⑪ 打包 Android Development Build` 一键完成 1~6。

---

## 5. 装进设备并锁 72 Hz

1. Pico Neo 3：`设置 → 通用 → 关于本机`，连点版本号 7 次开启**开发者模式**。
2. USB 连电脑 → 头显里点「允许 USB 调试」。
3. 安装方式二选一：
   - `adb install -r xxx.apk`
   - 把 apk 拷进头显，用自带的「文件管理」点开安装
4. 设备端刷新率：`设置 → 显示 → 刷新率 → 72 Hz`；
   应用内由 `StationPerformanceSettings` 把 `targetFrameRate` 锁到 72。
5. 启动后看 `adb logcat -s Unity`，应能看到
   `[StationPerformanceSettings] 性能基线已应用` 与 `XRDisplaySubsystem ... 刷新率=72 Hz`。

---

## 6. 高频报错对照（文档第六章那 5 条 + 本角色专属）

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 真机黑屏、Logcat 无 XR 初始化 | PICO SDK 未导入 / XR 未勾选 | 第 1 节步骤 2~3 |
| 单眼黑屏或画面发紫 | 材质 Shader 不支持 Single Pass Instanced | 本项目特效已全用 URP Particles Unlit；检查是否有人塞了 Standard 材质 |
| `Challenge` 二义性 / `MessageQueue.cs` 冲突 | PICO SDK 与课程包类名撞车 | 代码里显式写 `Pico.Platform.Models.Challenge` |
| Android 打包报 GameDevHQ 相关错误 | 课程包生成的 `Assets/GameDevHQ` 参与编译 | 把该文件夹移到 `Assets/Editor/`（不进包） |
| 打包卡在 `Gradle build failed` | JDK/SDK 路径不对 | `Preferences → External Tools` 全部用 Unity 自带（`.../AndroidPlayer/OpenJDK`） |
| 帧率只有 40~50 | 未锁 72 Hz / MSAA 与阴影过高 | 设备端锁 72 Hz；URP 里 MSAA 4→2，Shadow Distance 25→15 |
| 特效在真机看不到 | 被 `VfxStateController` 默认关闭 | 这是设计如此：修复事件触发后才 `Activate()`；测试时按 `2`/`3` 手动开 |

---

## 7. 提交纪律

- 每完成一件事就 Commit + Push，前缀按手册 `vfx:` / `fix:` / `docs:`。
- 只提交自己目录：`Assets/_Project/VFX_Audio/`、`Docs/`。
- `Builds/`、`*.apk` 不进仓库；大文件走 GitHub Releases。
- 误改了 `MainStation.unity`：GitHub Desktop 里右键 → `Discard Changes...`，不要 Commit。
