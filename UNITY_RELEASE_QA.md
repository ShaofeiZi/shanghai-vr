# Unity PICO 4 Ultra 1.1.1 发布检查

当前新版为 **1.4.2**，APK、画面与双手交互改动和最终检查见 [HANDOFF_RESULT.md](HANDOFF_RESULT.md)；1.3 基线见 [UNITY_1_3_RELEASE.md](UNITY_1_3_RELEASE.md)。下文保留 1.1.1 黑屏修复和历史验收，不能替代新版真机验收。

**1.1.1 已获用户 PICO 4 Ultra 真机确认：“刚试了一下 可以正常玩了”。黑屏问题关闭。** 设备为 PICO OS `5.15.8` / Android `14`（API `34`）。原 APK 的 ActionSet 名称冲突和 URP 渲染异常见下方修复记录。早先 ADB 自动启动被系统 HandDialog 接管，不能作为游戏故障证据；最终可玩结论来自用户亲自佩戴试玩。尚无持续帧时间或全战役真机通关记录。

本地工具核查：[PICO Emulator](https://developer-cn.picoxr.com/document/spatial-toolkit/learn-about-pico-emulator/) 支持安装 APK、模拟 PICO OS 6；[SDK 功能与真机存在差异](https://developer-cn.picoxr.com/document/spatial-toolkit/understand-difference-between-emulator-device/)。本机核查时可用磁盘约 9.6 GiB，未达到[官方安装要求](https://developer-cn.picoxr.com/document/spatial-toolkit/install-pico-emulator/)的 32 GB，模拟器未安装。它也不等同于本次 OS 5.15.8 真机环境；本轮已改用授权 ADB 采集真实启动日志。

独立启动依赖核查没有证实根因：实际 APK 已包含默认 Khronos OpenXR loader、pre-init、PICO VR 标记和标准 runtime 查询声明；PICO 官方说明系统 5.9.0 起支持标准 loader。因此不能把缺少厂商 SDK 直接判定为本次黑屏原因。核查报告和原始证据位于 `/tmp/shanghai-vr-black-screen/`。

2026-12-13。1.1.0 的玩法完善与桌面验证记录保留在本文；1.1.1 针对真机启动故障修复，重新执行完整构建、模拟/场景检查、APK 检查和下载验证。**完整真机玩法与持续帧率仍未验收**。

## 安装包与无线下载

| 项目 | 实际结果 |
| --- | --- |
| APK | `/Users/bytedance/abai/shanghai-vr/build-apk/shanghai-vr-pico4u.apk` |
| 版本 | `1.1.1`，Android `versionCode 3` |
| 应用 ID | `com.shanghaivr.pico` |
| 体积 | **41,276,949 字节 / 39.36 MiB** |
| 下载 | <http://192.168.31.105:8090/shanghai-vr-pico4u.apk> |
| SHA-256 | `47b79746f34da572fd687c898be5316aaaca944c3a7b3c80161172531fe243b7` |
| 引擎与运行时 | Unity `2022.3.55f1`、URP、OpenXR、ARM64 IL2CPP、Vulkan |
| Android | 最低 API 29，目标 API 35 |

Mac 与头显连接同一 Wi-Fi，在 PICO 浏览器打开下载地址。下载完成后，在文件管理器的下载目录点击 APK 安装；首次按系统提示允许该来源安装应用。安装后从应用库进入，游玩不依赖电脑。下载服务已保持运行；Mac 关机、休眠或切换网络后，地址可能不可用。

上述路径和下载地址是 1.1.1 当次记录；`build-apk/shanghai-vr-pico4u.apk` 与 `build-apk/BUILD_RECEIPT.json` 现用于最新版本，不能据此核验旧包。1.1.1 的原始证据保留在 `/tmp/shanghai-vr-black-screen/`。重启下载服务和重建 APK 的命令见 [`unity-project/BUILD_PICO_APK.md`](unity-project/BUILD_PICO_APK.md)。

## 1.1.1 黑屏启动修复

原包真机 `capture-1/startup-logcat.txt` 显示 OpenXR runtime 已加载、`xrCreateInstance` 成功、session 进入 `READY`，随后出现：

- `xrCreateActionSet: XR_ERROR_LOCALIZED_NAME_DUPLICATED`，`pico4` ActionSet 创建失败并引发 `XR_ERROR_ACTIONSET_NOT_ATTACHED`。两个 PICO profile 使用了同一个 localized name，现改为 `Shanghai PICO Touch Ultra` / `Shanghai PICO Touch 4`；设备匹配表达式同步改为 `Shanghai PICO Touch.*`，保留两种控制器兼容。
- `UniversalRenderPipeline.SetupPerFrameShaderConstants` 抛出 `NullReferenceException`。`PicoURP.asset` 的 `blueNoise64LTex` 和 `bayerMatrixTex` 原始引用均为 `fileID: 0`，而 URP 仅在 Editor 的 getter 中自动补资源。新建资产改用官方 `UniversalRenderPipelineAsset.Create(renderer)`；现有资产在构建配置时补齐纹理、校验非空并按原流程保存。两项引用已实际保存，Android 无需 Editor 的自动补资源逻辑。

在生产修复前，先加入现有场景检查：所有启用 profile 的 ActionSet localized name 必须唯一；URP 的原始序列化纹理引用必须非空，检查自身不调用补资源 getter。`startup-config-red-2.log` 先捕获名称冲突；修复名称后，`startup-config-red-3.log` 捕获纹理缺失。最终 `fixed-build-1.log` 两项均通过，完整 `BuildAllBatch` 成功退出，包含 7,164 条模拟断言。

新包 `adb install -r` 返回 `Success`；重新从头显拉取已安装 APK，其完整 SHA-256 与本地包相同。局域网完整下载返回 HTTP 200，大小和 SHA-256 同样一致。原生日志、失败检查、安装记录及构建完整日志保留在 `/tmp/shanghai-vr-black-screen/`。初次新包采集被系统 `HandDialogActivity` 接管且应用 PID 为空，不能将这类空日志视为“异常已消失”。

本次修复另经独立 Agent 源码复核，未发现 P0/P1 或确定的游戏回归。报告指出一项非阻断 P2：名称检查比较原始字符串，不能覆盖未来不同名称在 native 规范化后重名的情况；当前三个名称规范化后仍互异，本次两条原始缺陷的回归检查已先失败后通过。报告见 [`qa-unity/android-startup-independent-review.md`](qa-unity/android-startup-independent-review.md)。

## 1.1.0 玩法完善记录

- **规则闭环**：Ready 开场、三街区推进、胜负与重开；暂停保留 Playing/Transition 原阶段；弹药、换弹、冷却、连击和无效输入边界保持一致。返回开场清空上一局状态，重开恢复 rig 初始朝向。
- **原生 VR 输入**：头显与双手位置、旋转追踪；右手瞄准与持物轴一致；枪口前遮挡和自身 collider 排除；左摇杆 30° 分段转身。失焦、进入后台、追踪或手柄中断触发安全暂停，恢复后需要松开按键再手动继续。
- **敌人**：骨骼命中代理、爆头、开火/受击动作、死亡与收影；未生成和死亡目标关闭碰撞；暂停冻结动画和收影缩放，恢复后继续。修正首次动画播放及退出时访问失效 AnimationState 的问题。
- **街景与美术**：接入全部 15 个 GLB，按子节点摆放建筑和招牌；补齐四向街景、地面、掩体和车辆代理；接入共享 PBR 贴图、HDR 天空与反射、ASTC 和移动 URP 配置。保留原模型细节。
- **HUD 与反馈**：中文开场、暂停、转场和结局菜单，腕部生命/装备/弹药状态，离线音效与战斗反馈。内置字体实际覆盖 447 个码点、108,716 字节，所需字符无缺字；许可证随资源保留。
- **构建链**：统一配置 Android/OpenXR、同步导入模型、重建场景、执行模拟与场景检查，再导出 APK。无头构建对话框有 batchmode 保护；检查失败会停止出包。

## 并行协作与独立复核

5 个 Agent 分别负责模拟规则、VR 输入与安全追踪、敌人动作与碰撞、场景与构建、Unity 验收工具；另 2 个 Agent 独立复核源码，共 7 个。主 Agent 完成 HUD、集成、实际引擎验证及最终出包。

两个独立 reviewer 分别复核模拟/HUD，以及输入/敌人/场景/Manifest。其报告中未关闭的 P0/P1/P2 为 **0/0/0**。原长按返回开场、开场安全信息缺失和字体缺字均已关闭；运行时发现的动画首播与失效状态访问也已修复并回归验证。

审查报告保留在 `/tmp/shanghai-vr-polish/independent-sim-hud-review.md` 和 `/tmp/shanghai-vr-polish/independent-vr-scene-enemy-review.md`。这些报告包含中间快照与早期失败轮次；本文件及下面列出的最终日志代表交付状态。

## 实际验证结果

模拟、场景、APK、签名、安装与局域网下载已在 1.1.1 重新验证；PlayMode、按键分派及桌面图形为 1.1.0 的既有验证证据。

| 检查 | 最终证据 |
| --- | --- |
| 模拟规则 | 在本轮 Unity 构建中执行 **7,164 条断言**，`PICO_SIM_CHECKS_SUCCESS` |
| 场景与资源 | Android OpenXR 自动 Loader、PICO/Touch profiles、三路 Position+Rotation pose、15 GLB、完整引用/mesh/material/shader、离线字体、三街区地面/掩体与四向环境；`PICO_SCENE_CHECKS_SUCCESS` |
| PlayMode | 真实帧推进、Ready/Start、暂停冻结/恢复、Animation.time 推进、Physics 爆头、死敌碰撞关闭、收影与缩放暂停、全部模拟状态重开、rig 朝向恢复、Quit；最终 Runtime 第 4 轮退出码 0，`PICO_RUNTIME_CHECKS_SUCCESS` |
| 按键分派 | 实际 Player/Sim 上检查 Paused/Won/Lost 长按 B/Y 返回 Ready、短按松开恢复、输入归零清除计时；通过 |
| 图形 | URP 实际渲染 8 张 1280×720 截图，检查非单色、大面积错误 shader 和可见文本几何，并逐张人工查看；退出码 0，`PICO_GRAPHICS_CHECKS_SUCCESS` |
| APK 构建 | `BuildAllBatch` 完整执行，`Build Finished, Result: Success`、`PICO_APK_SUCCESS`，进程退出码 0 |
| 安装包 | ZIP 完整、ARM64-only、IL2CPP 与两项 OpenXR 原生库、metadata、版本、PICO VR category、必需 headtracking；全部通过 |
| 主场景 | APK 中 `level0.split0..5` 连续完整；合并内容与本轮编译主场景 SHA-256 相同 |
| 签名与升级 | APK v2 签名通过，单一签名者，证书 SHA-256 与上一包相同 |
| 真机安装 | 1.1.1 USB 覆盖安装成功；拉取设备 APK 与本地新包完整哈希一致 |
| 真机启动 | 用户于 2026-12-13 明确确认“可以正常玩了”；启动黑屏关闭，持续帧率未实测 |
| 无线下载 | 1.1.1 从 `192.168.31.105:8090` 完整下载 HTTP 200；大小、SHA-256 与新 APK 完全一致 |
| 源码检查 | `git diff --check` 通过；没有提交 Git |

PlayMode 验证使用真实 Physics 命中结果驱动战斗 API，没有伪造已追踪设备；它不等同于真实手柄扳机/枪口采样。按键分派检查也不等同于 PICO 实际按键采样。图形中的 Paused/Won 是菜单状态夹具，不能作为头显通关证据。

中间失败已处理：首播动画失败修正后通过真实时间推进检查；返回 Ready 的完整文本比较曾把安全恢复提示与普通开场提示混为同一快照，现按实际安全状态验证开场内容，同时保留状态重置与长按退出断言。

最终日志保留在 `/tmp/shanghai-vr-polish/`：

- `runtime-4.log`
- `graphics-1.log`
- `polished-build-1.log`
- `apk-verification.log`、`apk-manifest.txt`、`apk-certificates.txt`
- `http-local.headers`、`http-lan.headers`

## 图形证据

以下均为 Unity 桌面渲染，测试眼高和手柄位姿没有保存进交付场景。

![开场菜单](qa-unity/hud-Ready.png)

![战斗腕部状态](qa-unity/hud-Playing.png)

其余截图：[暂停](qa-unity/hud-Paused.png)、[结局](qa-unity/hud-Won.png)、[前方街道](qa-unity/street-0.png)、[左侧](qa-unity/street-1.png)、[后方](qa-unity/street-2.png)、[右侧](qa-unity/street-3.png)。

## 头显验收操作

1. 拿起左右手柄，等待追踪就绪，松开按键后按 A/X 开始。环顾上下及身后，确认双目、地面高度与双手追踪正确。
2. 右扳机开枪，左扳机换弹，A/X 切换收影相机；确认握持朝向、命中与遮挡。实际蹲到木箱后检查避弹。
3. 短按并松开 B/Y 暂停/继续；暂停时检查敌人、动作和收影冻结。长按 B/Y 约 1.2 秒返回开场。
4. 检查三街区推进、胜利和失败后的 A/X 重开；核对弹药、统计、敌人和视角不会残留上一局状态。
5. 检查左腕中文、声音、摘戴头显与手柄断连恢复；持续试玩观察帧率、发热、眩晕和稳定性。本轮没有实测头显帧时间，不宣称达到稳定 72/90 FPS。
