# Unity Android VR 编译环境安装回执

检查日期：2026-12-13。目标工程：`/Users/bytedance/abai/shanghai-vr/unity-project`。

已按“全部使用最新版本”的要求安装官方当前最新正式 LTS **Unity 6000.7.0f1**，并设置为默认 Editor。Editor 原生运行于 macOS ARM64，完整 Android 工具链的文件检查与运行检查均通过。

**Unity 许可证现已激活。** CLI 复核返回 `active: true`、`signedIn: true`；目标工程副本用 Unity 6 完成 Android 批处理启动、包导入和脚本编译，退出码为 **0**。本次没有执行完整 APK 构建。

| 组件 | 实际安装版本或状态 |
| --- | --- |
| Unity Hub | 4.0.2，ARM64 |
| 官方 Unity CLI | 1.3.0，ARM64 |
| Unity Editor | 6000.7.0f1，ARM64，revision `ea2b73bb28cf` |
| Android Build Support | 已安装，Android Editor 扩展与 Variations 文件齐全 |
| OpenJDK | Temurin 17.0.21.1+2，ARM64 |
| Android NDK | r27c，Clang 支持 ARM64 |
| SDK Build Tools | 36.0.0 |
| SDK Platform Tools | 37.0.1 |
| SDK Command-line Tools | 21.0 |
| SDK Platforms | Android 34、36、37.0，所需 `android.jar` 均存在 |
| CMake | 3.22.1 |
| Gradle | 9.3.1，使用随附 JDK 17 运行成功 |
| Android SDK 许可 | 已接受，`All SDK package licenses accepted` |
| Xcode / Rosetta | 本机已具备，检查通过 |
| Unity 许可证 | 已登录、已激活；激活后批处理复测退出码 0 |

SDK Manager 的已安装包清单枚举了 Android 34 和 36；官方 Android 37.0 模块另以 `platforms/android-37.0` 目录提供，已核对该目录与 `android.jar`。

实际 Editor 可执行文件：

```text
/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity
```

实际 Android 模块位于 Editor 版本目录下：

```text
/Applications/Unity/Hub/Editor/6000.7.0f1/PlaybackEngines/AndroidPlayer
```

对应工具路径：

```text
SDK:     /Applications/Unity/Hub/Editor/6000.7.0f1/PlaybackEngines/AndroidPlayer/SDK
NDK:     /Applications/Unity/Hub/Editor/6000.7.0f1/PlaybackEngines/AndroidPlayer/NDK
OpenJDK: /Applications/Unity/Hub/Editor/6000.7.0f1/PlaybackEngines/AndroidPlayer/OpenJDK
```

Hub 4 已将旧 `--headless` 安装命令替换为官方独立 Unity CLI。本次使用的安装命令为：

```bash
"$HOME/.unity/bin/unity" install 6000.7.0f1 \
  --architecture arm64 --changeset ea2b73bb28cf \
  --module android android-sdk-ndk-tools android-open-jdk-17.0.21.1+2 \
  --child-modules --accept-eula --yes --set-default --non-interactive
```

安装退出码为 0。官方安装完整性检查返回 `ok: true`；额外工具检查返回 `structurally_complete: true` 和 `tools_passed: true`，全部 13 项运行检查退出码均为 0。已完成 Java、javac、ADB、aapt2、Clang、CMake、Gradle、SDK 包清单及 SDK 许可检查，并用 NDK 编译了 Android ARM64 共享库：

```text
ELF 64-bit LSB shared object, ARM aarch64
```

Unity Editor 激活后批处理日志的关键结果：

```text
Unity Editor version: 6000.7.0f1 (ea2b73bb28cf)
Batch mode: YES
Architecture: arm64
Running under Rosetta: NO
[Licensing::Client] Successfully resolved entitlement details
Exiting batchmode successfully now!
Application will exit with return code 0
```

激活前的首次检查曾因许可证缺失退出 198；本次复测已通过。当前无需再次激活。以后需要领取免费 Personal 许可证时，可在 Hub 登录 Unity ID，再进入 **Licenses → Add license → Get a free personal license**，也可按官方 CLI 流程执行：

```bash
source ~/.unity/env
unity auth login
unity license activate --personal --accept-eula
unity license status
```

CLI 已安装成功，并确认 **1.3.0 是当前最新版**。如果终端找不到 `unity`，先执行 `source ~/.unity/env`；也可直接使用 `~/.unity/bin/unity`。此前停止的是旧版本 Editor 下载。

CLI 自带官方 **unity-cli** skill，可用以下命令查看；授权步骤已核对其 `SKILL.md` 与 `references/auth-license-cloud.md`：

```bash
unity skill show
unity skill show --path references/auth-license-cloud.md
```

安装到 Codex 的命令为 `unity skill install codex --skill unity-cli`。本次仅查看官方技能，没有安装到 Agent 客户端。

原工程仍声明 `2022.3.55f1`，当前主场景 `Assets/ShanghaiVR/Scenes/ShanghaiMain.unity` 尚未生成。本次已在工程副本上验证 Unity 6 导入与脚本编译；**OpenXR 配置与完整 APK 构建尚未验证，也未生成 APK**。原工程文件没有改动。

完整安装日志、工具验证 JSON、批处理日志及测试副本保留在：

```text
/tmp/unity-vr-setup-20261213/
```

激活后批处理结果见 `batchmode-after-activation.log` 与 `unity-batchmode.log`；许可证复核结果见 `license-current.json`。

官方版本依据：[Unity Release API](https://services.api.unity.com/unity/editor/release/v1/releases?limit=10&architecture=ARM64&platform=MAC_OS)，该版本发布于 2026-12-09；工具版本依据：[Unity Android dependency versions](https://docs.unity3d.com/6000.7/Documentation/Manual/android-supported-dependency-versions.html)；授权操作依据：[Unity license activation](https://support.unity.com/hc/en-us/articles/211438683-How-do-I-activate-my-license)。
