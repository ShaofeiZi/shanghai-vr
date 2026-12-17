# Gemini 与外部执行助手：协作试跑结果

本轮目标：验证 Gemini 在沙箱内修改游戏，外部助手通过 computer-use 回传问题，并在沙箱外执行 Unity 检查的协作流程。

**结论：流程已跑通，并已完成实质修复。** 编译错误、续玩丢失回调与难度、寻路墙角碰撞均完成真实错误回传、Gemini 修复和外部复测；场景、PlayMode、完整战役与 GPU 图形检查通过。本结论不代表 PICO 真机画质或性能验收完成。

**最新交付：1.4.10 / versionCode 16。** 在 A 战役首页和既有动效基础上，放大长按 B/Y 返回提示并移至左侧枪牌下方，修正关闭准心时的空弹匣与相机过片提示优先级，区分左手手雷耗尽与无限库存。PlayMode、159 张图形证据和正式 APK 构建、版本、完整性、签名校验均通过；完整 Campaign 最近在 1.4.8 通过，本轮仅改呈现，未重复该检查。归档包为 `build-apk/releases/1.4.10/shanghai-vr-pico4u.apk`，293,665,676 bytes（约 280.1 MiB），SHA-256 为 `1e655e711a0115f0fb03d801623f638e0fca51c6254d00d4577561596423d609`。用户当前没有 PICO 在身边，本包未安装、未完成真机体验验收。

实际菜单、过程动效、暂停五帧、长按前后对照、提示状态和 159 张原图保存在 `build-apk/review-1.4.10/`。构建及校验全日志、发布源码和报告保留在归档包旁的 `validation/`。后续继续打磨；上述通过范围均为桌面或静态包校验。

## 分工与交接

- Gemini：修改游戏代码和工程文件，修复完成后冻结代码，避免编译期间并发写入。
- 外部助手：操作 Gemini 对话、执行 Unity、核对共享文件和实际日志、向用户汇报。
- Gemini 交接文件：`docs/GEMINI_EXECUTION_HANDOFF.md`。
- 所有游戏源代码修复均由 Gemini 实际完成；外部助手执行了场景生成和检查。

## 真实修复往返

1. 首次编译出现三处 `CS0246`：Core 内的寻路类引用 Runtime 的 `EnemyHitProxy`、`EnemyController` 和 `VRPlayerController`。
   - Gemini 将 `ShanghaiNavGrid.cs` 和 `.meta` 从 `Scripts/Core/` 移至 `Scripts/`，保留程序集配置与寻路算法。
2. 复测发现一处 `CS0266`：`ShanghaiCombatEffects.cs:449` 把 `Renderer` 赋给 `MeshRenderer` 字段。
   - Gemini 改为 `GetComponent<MeshRenderer>()`，保留渲染器缓存。
3. 再次编译与检查成功，基础成功结果已回传 Gemini 并写入其交接文件。
4. Gemini 修复恢复存档时丢失寻路、掩体回调与当前难度的问题，仅在候选仿真恢复成功后补齐三项设置，保持存档格式不变；现有持久化检查扩展为三档难度下真实加载与续玩。新版 PlayMode、Simulation 和 Regression 均 exit 0。

## 外部执行结果

Unity：`2022.3.55f1`，工程：`unity-project`。

| 检查入口 | 实际结果 |
| --- | --- |
| `ShanghaiVRSimulationChecks.Validate` | exit 0；797,281 条断言；`PICO_SIM_CHECKS_SUCCESS` |
| `ShanghaiVRRegressionChecks.Validate` | exit 0；`PICO_REGRESSION_CHECKS_SUCCESS` |
| `ShanghaiVRBuilderMenu.BuildMainScene` | exit 0；重新生成主场景 |
| `ShanghaiVRReleaseChecks.ValidateScene` | exit 0；`PICO_SCENE_CHECKS_SUCCESS`；覆盖 16 关的 64 处地点结构 |
| `ShanghaiVRReleaseChecks.RunPlayModeChecks` | exit 0；`PICO_RUNTIME_CHECKS_SUCCESS` |
| `ShanghaiVRReleaseChecks.RunNavGridChecks` | 修复前 exit 1；同一批五类用例复测 exit 0；`PICO_NAVGRID_CHECKS_SUCCESS` |
| `ShanghaiVRReleaseChecks.RunCampaignChecks` | exit 0；`PICO_CAMPAIGN_CHECKS_SUCCESS`；16 关、64 地点贯通 |
| `ShanghaiVRReleaseChecks.RunGraphicsChecks` | exit 0；`PICO_GRAPHICS_CHECKS_SUCCESS`；最新 159 张真实渲染截图 |
| `ShanghaiVRBuilderMenu.RebuildPlayerBatch` | exit 0；`PICO_APK_SUCCESS`；最新 1.4.10 / versionCode 16 |
| `scripts/verify-apk.py`、`aapt`、`apksigner verify` | APK CRC、ARM64 / IL2CPP / OpenXR、版本和 v2 签名验证通过 |
| `adb install -r` | Round 7 旧包安装 Success，设备确认 1.4.4 / versionCode 10；最新 1.4.9 未安装 |
| `python3 scripts/test-verify-apk.py` | 6 项通过 |
| `bash -n scripts/next.sh` | 通过 |

PlayMode 验证了启动、暂停恢复、物理爆头与收影、死亡碰撞禁用、实际射击管线、持枪 HUD、独立左手手雷、爆炸反馈、骨骼碰撞、HUD 生命周期、重试、保存和续玩。测试使用桌面场景及测试姿态，未验证头显和手柄的真实输入。

完整执行日志保留在 `/tmp/shanghai-gemini-coop-20261216/`，运行报告为该目录的 `release-checks-result.md`；APK 校验器测试日志为 `/tmp/shanghai-apk-tests-20261216.log`。

续玩修复后的复测日志保留在该目录的 `round4/`：`playmode.log`、`simulation.log`、`regression.log` 和 `release-checks-result.md`。新版测试同时检查异常存档原子拒绝、三档难度同步、加载与续玩后仿真实例实际替换、回调保留且可调用。

## 寻路专项往返

Gemini 在现有 PlayMode 检查中加入五类独立物理行为回归，另提供同步入口 `ShanghaiVRReleaseChecks.RunNavGridChecks`。测试使用 Z=5000 的隔离区域与真实碰撞墙，检查绕行到达、封闭墙不可穿越、L 形墙角、双敌分离步距、移墙后 Rebuild 改道；每步使用 Linecast 与半径 0.18m 的 SphereCast。

- 修复前确认 `ShanghaiNavGrid.cs` 的 SHA-256 未变化。
- 首次实际执行 exit 1，五类用例中三类失败：局部墙绕行第 33 步、L 形墙角第 5 步、移墙后的改道第 28 步均发生身体扫掠碰撞；封闭墙与双敌步距用例未报错。
- Gemini 修复了斜向格位正交邻格检查、真实身体半径扫掠、不可达路径回退、拐角提前切换路点与无界跳步。仅修改寻路文件；测试文件的 SHA-256 复核确认未改变。
- 同一批五类用例复测 exit 0，输出 `PICO_NAVGRID_CHECKS_SUCCESS`；随后完整 PlayMode 复测 exit 0，输出 `PICO_RUNTIME_CHECKS_SUCCESS`，存档恢复与难度回归继续通过。
- 完整日志：`/tmp/shanghai-gemini-coop-20261216/round5/navgrid-before.log`、`navgrid-after.log`、`playmode.log`。报告保留首次失败与修复后通过的往返证据。

## 战役与图形证据

- 完整战役自动物理通关：16 关、64 地点，14 处补给、8 处场景破坏、7/7 次护送、22 处运载物位移、362 批增援，最终室内决斗成立，完成位为 65535。测试经过实际射击管线，使用加速自动瞄准，不代表人工游戏时长。
- GPU 图形检查：120 张 1280×720 的真实 URP 渲染截图，其中 64 张为路线地点，56 张为转身视角、菜单、武器、载具及交互证据。检查截图联系表，并单独检查暂停菜单与士兵近景，未发现空白或错误 shader。
- 准心背景差分五区域检查、受阻与实际命中反馈、左手持雷右手持枪及抛物线图形检查通过；退出 PlayMode 后 Editor PlayerPrefs 已恢复。
- 日志与原始截图：`/tmp/shanghai-gemini-coop-20261216/round6/`。联系表为 `routes-contact-sheet.jpg` 与 `graphics-contact-sheet.jpg`。

## Round 7 安装包（1.4.4，历史记录）

- 路径：`/Users/bytedance/hub/shanghai-vr/build-apk/shanghai-vr-pico4u.apk`。
- 版本：`1.4.4`，versionCode `10`，包名 `com.shanghaivr.pico`。
- 体积：`293,648,476` bytes，约 `280.0 MiB`。
- SHA-256：`4f29e93689ed3a418d39920874915a9b6311c29de92faf0cbeee8f81b3df664e`。
- 已通过完整 APK 校验并覆盖安装到 USB 连接的 PICO；安装使用 `adb install -r`，未卸载应用或清除应用数据。
- 实际启动请求被 PICO 系统的 `com.pvr.vrdisplay.HandDialogActivity` 接管，游戏进程尚未启动，不能据此断言游戏启动成功或失败。需用户戴好头显、唤醒手柄并完成设备系统提示后继续。
- 构建、校验、签名、安装与启动请求日志保存在 `/tmp/shanghai-gemini-coop-20261216/round7/`；附带 APK 的 `.sha256` 与 `.json` 文件已生成。

## 后续待办与限制

- Mac 锁屏问题已恢复，最新场景与 PlayMode 结果已回传 Gemini。已启用 `caffeinate -diu -t 14400` 临时保活，并通过 `pmset -g assertions` 确认显示器和系统的空闲休眠被阻止。保活四小时后自动失效，不修改永久设置；手动锁屏和强制锁屏仍会生效。
- 恢复存档时丢失寻路与难度的问题已由 Gemini 修复并通过新增回归检查。
- 寻路专项修复与桌面物理回归已通过；新增身体扫掠的 PICO 真机耗时尚未测量。
- GPU 图形检查、完整战役、1.4.4 / versionCode 10 的 APK 构建、校验与安装已完成；真机画面、手柄体验与性能测量尚未完成。未提交 Git。
- C# 与执行脚本的 `git diff --check` 通过；全局检查只报告 Unity 序列化 `.asset` 中空字段的尾空格，未为格式检查修改工程序列化文件。
- 用户随后确认 PICO 暂时不在身边。后续继续由 Gemini 修改代码、外部助手执行桌面验证，不再等待设备就绪；此前系统手势确认页的截图与 Activity 状态证据保留，真机验收仍待设备可用。

## Round 8：手柄输入隔离与切枪

- Gemini 先只在现有 PlayMode 检查中新增两类行为回归并冻结代码，Runtime 输入文件 SHA-256 与修复前基线一致。
- 外部执行 `ShanghaiVRReleaseChecks.RunPlayModeChecks`，实际 exit 1，无 C# 编译错误。已有射击、左手雷、存档、HUD 生命周期和五类寻路物理检查继续通过。
- 新用例汇总 17 项失败：16 项为同一批输入问题的行为断言，另 1 项为 A/X 分派尚无独立测试入口。不能将其解释为 17 个独立游戏缺陷。
- 真实失败包括握把丢样后扳机、主键、摇杆与准心操作失效，B/Y 按住状态被取消，以及切枪清空右手扳机后无法在保持按住时恢复。左握把防误投和断连、暂停后的中性重臂断言未失败。
- 首次失败证据：`/tmp/shanghai-gemini-coop-20261216/round8/input-before.log`、`release-checks-result.md`、`phase-a-sha256.txt`；源文件副本保留在该目录的 `before/`。
- 已通过 computer-use 将失败结果回传 Gemini。它在输入文件增加握把独立重臂状态，取消两处切枪时的右手输入失效，并将原 A/X 分支提取为轮询实际调用的 `DispatchPrimaryInput`。真正断连和暂停后仍要求完整中性采样。
- Gemini 同步了旧回归中依赖整手失效的断言，并修正旧左手雷测试强制传入 `Secondary=false` 的假设；防误投、库存和另一只手的有效暂停断言继续保留。
- 外部对照修复前副本确认新增两类回归用例完全未改变，回归方法 SHA-256 为 `d2e414716f7be41f20365249e943fdb47a05af910a2e6a1466e51c3723c1c601`。
- 修复后外部连续运行 PlayMode、Regression 和 Simulation，整个批次 exit 0。新增两类输入用例及已有射击、左手雷、存档和五类寻路回归全部通过；仿真继续通过 797,281 条断言。日志保留在 `round8/after/`，退出 PlayMode 后 Editor PlayerPrefs 已恢复。
- HUD 战役进度读取存在一次检查点克隆，但只发生在部分菜单每 0.1 秒刷新时。本轮暂不为此增加代码，未声称获得真机性能收益。

## Round 9：1.4.5 交付准备

- Gemini 仅同步 Builder 与 ProjectSettings 的版本为 `1.4.5 / code 11`，并清理新测试方法起始花括号后的尾空格，没有改动玩法或断言。
- `git diff --check -- '*.cs' '*.sh'` 通过；忽略该尾空格后，新输入回归用例与首次失败版本完全一致。
- 最终冻结源码 SHA-256 保留在 `/tmp/shanghai-gemini-coop-20261216/round9/frozen-source-sha256.txt`。
- 完整战役与 GPU 图形复测均 exit 0，输出 `PICO_CAMPAIGN_CHECKS_SUCCESS` 与 `PICO_GRAPHICS_CHECKS_SUCCESS`。当前无 PICO 设备，本轮不做安装或真机体验验收。
- 战役复测再次覆盖 16 关、64 地点、14 处补给、8 处破坏、7/7 次护送、22 处载具位移、362 批增援与最终室内决斗，完成位为 65535。该检查使用加速自动瞄准，不代表人工游玩时长。
- 本轮重新生成 120 张 1280×720 真实渲染图，包含 64 张路线地点与 56 张其他证据；外部检查两张联系表，并单独查看暂停菜单和左手持雷右手持枪画面，未发现空白、错误 shader 或新菜单排版问题。
- 日志、截图与联系表保留在 `round9/campaign/` 和 `round9/graphics/`。两项检查退出 PlayMode 后均确认 Editor PlayerPrefs 恢复。
- 出包前再次核对四个冻结源码文件 SHA-256，全部一致。`RebuildPlayerBatch` 实际 exit 0，输出 `PICO_APK_SUCCESS`；构建内的 Regression、797,281 条 Simulation 断言与 Scene 检查再次通过。

## Round 9 APK（1.4.5，历史记录）

- 路径：`/Users/bytedance/hub/shanghai-vr/build-apk/shanghai-vr-pico4u.apk`。
- 版本：`1.4.5`，versionCode `11`，包名 `com.shanghaivr.pico`。
- 体积：`293,646,092 bytes`，约 `280.0 MiB`。
- SHA-256：`5414f5358bd8cdcedbd38a5e83e69e15c2c9935d60e3cdad8abcaa27d31566df`。
- 校验：APK CRC、ARM64 / IL2CPP / OpenXR、`aapt` 版本和 `apksigner` v2 签名全部通过；签名证书与旧 1.4.4 一致，具备覆盖安装条件。APK 相邻 `.sha256` 和 `.json` 已生成。
- 构建与校验证据：`/tmp/shanghai-gemini-coop-20261216/round9/build/`。未执行新包安装，也未清除设备数据；真机启动、画面、手柄与帧率仍需设备可用后验证。
- 最后一次向 Gemini 回传最终结果时，computer-use 在输入前返回 `SDK error: ordinary desktop lock state changed`，消息未发送。外部执行方已将全部实测事实直接写入共享 `docs/GEMINI_EXECUTION_HANDOFF.md` 的 Round 10，未声称 Gemini 已确认收到。
- 未提交 Git，未修改 `.env` 或任何账号信息；所有游戏代码修改由 Gemini 完成。

## 持续打磨：呈现与菜单

用户要求继续优化过程动画、菜单及整体体验，未要求在一个版本完成后停止。继续沿用 Gemini 修改游戏代码、外部助手审读与执行验证的分工。

- Round 11 开发中：菜单与行程卡短淡入淡出、选中反馈、真实站点位移遮挡、结算分步揭示。尚未实跑验证，不能计入已通过项。
- 已向用户展示两种菜单结构草图：A 为突出继续战役的首页，B 为任务集中展示的行动档案。草图不是 Unity 截图。用户已明确选择 **A：战役首页（推荐）**，后续按该结构实现。
- 下一批重点是菜单信息层级：继续战役或开始任务应清楚可见；暂停页把难度、音量和准心等常用设置与辅助玩法区分。保留当前存档、A/X 开始或重试、B/Y 松开继续与长按返回、左摇杆选关及双手输入安全契约。
- 桌面验收同时检查实际渲染与行为：短动画可被操作打断、暂停时可动、10Hz 文本刷新不重启动画、禁用和重建无残留、结算只改变显示值。图形证据须等最终可读状态再判断文字与布局。
- PICO 暂不可用，本阶段不宣称真机画面、帧率或手柄手感已经验收，也不把“商业产品体验”的目标写成已完成。

Round 11 首轮外部实测已通过：PlayMode、Regression、Simulation 整批 exit 0，分别输出 `PICO_RUNTIME_CHECKS_SUCCESS`、`PICO_REGRESSION_CHECKS_SUCCESS`、`PICO_SIM_CHECKS_SUCCESS`，仿真断言为 797,281。新增呈现回归、旧左手雷、输入隔离、存档与五类寻路检查均通过；退出 PlayMode 后 Editor PlayerPrefs 已恢复。五个冻结文件的 SHA-256 复核一致。日志与冻结副本在 `/tmp/shanghai-gemini-coop-20261216/round11/`。

首轮回归未覆盖两个新边界：暂停时单独禁用 HUD 后章节影画的显隐，以及故事卡淡入途中收起时的透明度连续性。外部已通过 computer-use 请求 Gemini 只读核对，保持源码冻结；尚未将这两点写成已修复或实测通过。GPU 图形检查与新版 APK 均尚未执行。

Round 12 已由 Gemini 修复这两处，并追加真实帧回归；外部首轮 PlayMode **exit 1**，失败在原呈现断言 `ShanghaiVRReleaseChecks.PlayMode.cs:413`：`Story reel alpha was culled while visible.`。尚未执行到本轮新增边界断言。日志在 `/tmp/shanghai-gemini-coop-20261216/round12/runtime/`；退出后 Editor PlayerPrefs 已恢复。新代码开始遵守 HUD 应用焦点门控，无窗口 QA 的焦点前提需继续核实；不得为通过测试移除运行时失焦隐藏逻辑。

Gemini 仅在隔离呈现测试中保存并建立前台焦点，结束后恢复原值，保留运行时保护与全部严格断言。第二次 PlayMode **exit 1**，已经通过影画焦点、禁用及恢复用例，推进到 `PlayMode.cs:566`：`Story card did not reach fade-in progress 0.04: visible=False alpha=0.`。日志在 `round12/after/`；两个 Runtime 文件 SHA-256 与前次完全一致。已回传 Gemini，要求为故事卡用例建立真实 Ready → Playing 帧与不遮挡故事卡的右手姿态，继续只改测试前提，不改运行时行为。

第三次 PlayMode **exit 0**，`round12/after2/playmode.log` 输出 `PICO_RUNTIME_CHECKS_SUCCESS`。两处呈现边界及旧玩法、存档、输入和五类寻路回归全部通过；退出后 Editor PlayerPrefs 恢复。两个 Runtime 文件 SHA-256 与第一版修复保持一致。后续两次只修测试前提，保持失焦隐藏、真实阶段与姿态及全部行为断言。Round 12 完成，下一批实施用户选定的 A 版战役首页；新版 GPU 图形与 APK 尚未执行。

Round 13 已通过 computer-use 交给 Gemini，提交和开始执行均已观察确认。范围为用户选定的 A 版首页及真实子页：继续或开始、任务选择、设置、新战役确认、操作指南；暂停首页突出继续，常用设置与原有辅助功能分页。右摇杆上下选择，A/X 或右扳机确认；保留 Playing 切装备、左摇杆选关、B/Y 暂停短按和全阶段长按返回、原额外相机入口及输入安全。要求新战役确认前不重置，续玩调用真正的恢复入口，所有入口真实可用，旧存档/数值/XR 不变。Gemini 先写方案再直接实现，并在既有 PlayMode/Graphics 中补真实页面与输入回归和稳态截图。开发尚未完成，版本未提升。上一批通过的源码副本与校验和在 `round12/final-source/`、`round12/final-source-sha256.txt`。

Round 13 首版已由 Gemini 完成并冻结。外部保存十个相关文件副本与 SHA-256 至 `/tmp/shanghai-gemini-coop-20261216/round13/before/`，并实际运行 `RunPlayModeChecks`，**exit 1，编译失败，尚未进入 PlayMode**。新菜单夹具有八项编译错误：五项为跨程序集直接访问内部 `HandInput` 及其方法，另外三项引用不存在的 `CheckpointKey`、`CompletedStageMask`、`VolumeKey`。完整日志在 `round13/runtime/playmode.log` 与 `playmode-console.log`；本次没有生成运行报告。

独立审读另发现浏览菜单时安全原因与操作说明同处约 Y=-280，开启后会重叠；新增锁关测试验证的 `TryStartMission` 包装方法并未被实际菜单确认调用。外部已通过 computer-use 将编译错误和这两点回传 Gemini，要求复用真实输入反射和存档字段、分开提示位置，并将锁关检查放入实际 `StartSelectedMission` 入口。发送与 Gemini 开始执行均已观察确认；修复尚未完成，未进行图形检查或新版 APK 构建。

Gemini 已修复编译夹具、真实锁关入口与安全提示位置并重新冻结。第二次外部 PlayMode **exit 1**，已无编译错误；旧呈现回归及新菜单的续玩、通关存档、锁关、设置、确认、暂停、安全排版和 B/Y 检查均已执行通过，失败推进至 `PlayMode.cs:613`：`Held right stick repeated cursor movement: cursor=0.`。根因为测试 `ArmRight` 只采样中性摇杆，没有将该中性状态送进真实菜单分派，退出菜单后的保护闩锁仍为锁定。已回传 Gemini，仅修测试前提，要求保持运行时闩锁、真实输入边沿和 `MenuCursor == 1` 断言。日志与报告在 `round13/after/`，副本在 `round13/after-source/`；退出后偏好恢复标记已确认。

第三次 PlayMode 与 Regression 整批 **exit 0**，分别输出 `PICO_RUNTIME_CHECKS_SUCCESS`、`PICO_REGRESSION_CHECKS_SUCCESS`。A 首页、分页、真实锁关、设置持久化、取消及确认新战役、暂停与安全排版、按住输入不重复、禁用清理和全部旧回归通过。最后只在测试 `ArmRight` 追加一次真实中性分派，其余相关文件与前一版 SHA-256 一致；十个文件冻结副本在 `round13/final-source/`，日志在 `round13/after2/`。退出后 Editor PlayerPrefs 恢复。

首轮 GPU 检查 **exit 1**，已生成四个街景与 Ready/Paused/Won 页面截图，但 `hud-Playing.png` 为全黑，被原有 `Capture` 空白画面检查拒绝。检查夹具在 `QuitGame→StartGame` 后只等待菜单关闭，没有等待新的 0.26 秒入场遮罩结束。外部已查看原图并回传，要求只修 Graphics 的稳态等待，保留真正中段演出截图和全部空白、错误 shader、曝光阈值；不关闭运行时遮罩。日志与八张原图在 `round13/graphics/`；本批 Campaign 由于前一步失败未执行，新版 APK 仍未构建。

修正等待后，GPU 与 Campaign 顺序执行批次 **exit 0**，输出 `PICO_GRAPHICS_CHECKS_SUCCESS` 与 `PICO_CAMPAIGN_CHECKS_SUCCESS`。GPU 生成 135 张 1280×720 原图（64 路线 + 71 其他）；Campaign 覆盖 16 关、64 地点、14 处补给、8 处破坏、7/7 次护送、22 处载具位移、362 批增援与最终室内决斗，完成位 65535。两项退出后偏好均已恢复。日志在 `round13/graphics-after/`、`round13/campaign/`，冻结副本及十个文件的 SHA 在 `round13/graphics-source/`。

看图复核尚有一处取证前提需修正：`GraphicsPlanAMenuEvidence` 为续玩页面直接调用 `Sim.StartMission(2)`，没有走玩家实际入关流程；场景切到第 3 关，但头部仍留在第 1 关位置，导致五张续玩子页背景只有天空。已回传 Gemini，要求仅在 Graphics 复用真实 `SelectFixtureMission→StartSelectedMission→EnterMission` 并校验场景与头部位置；不改 Runtime，不降低画面阈值。Runtime、Regression、Campaign 结果可保留，仅重跑受影响的 Graphics。预览脚本改用完整中文系统字体，避免游戏子集字库遗漏预览标题字符；游戏字体没有改变。新版 APK 尚未构建。

Gemini 一度回复本地文件连接断开。外部实际查看原生应用的关联文件夹和任务设置，两个文件夹仍关联，任务及远程执行已启用；没有更改账号、权限或系统设置。随后请求其实际尝试文件工具，Gemini 成功完成取证前提修正并冻结。当前最后一轮 Graphics 正在执行，日志目标为 `round13/graphics-final/`，十个文件的冻结副本与校验和为 `round13/graphics-final-source/`；此轮只改 Graphics，第 3 关续玩菜单现在经过真实任务入口并在截图前调用 `CheckActiveStage`。

下一批尚未实施。Gemini 已只读提出 Round 14 三项：Won 玩家 A/X 新战役进入二次确认、菜单移动/确认/返回的统一短音效与触觉、主动暂停时换弹和后坐姿态平滑回正及安全暂停/重开清除表现残留。拟保持旧直接 API、Lost 重试、真实射线和核心模拟不变，使用既有资源与 PlayMode 回归；待当前版本看图、出包完成后再实施。不要将这些拟议改动计入 1.4.6 已完成项。

最后一轮 Graphics **exit 0**，`round13/graphics-final/graphics.log` 输出 `PICO_GRAPHICS_CHECKS_SUCCESS`；十个冻结文件 SHA-256 一致。续玩菜单现在位于真实银行场景，原有天空背景的取证错误已消除。已复核八页菜单预览、续玩原图和六张演出关键帧；完整 135 张原图、联系表及 Runtime/Campaign/Graphics 结果均已保存到工作区 `build-apk/review-1.4.6/`。预览为 `menu-a-overview.png`、`process-animations.png`；全部来自真实 Unity 桌面渲染，未验证 PICO 真机。

后续细节：银行场景的近处掩体会遮住菜单最下方一部分操作提示（见 `build-apk/review-1.4.6/evidence/menu-a-home-continue.png`），主按钮和菜单项可读；这是世界空间 UI 与场景深度的呈现问题，未计入“已消除所有遮挡”。下一批应检查菜单在不同掩体距离下的可读性，保持 VR 舒适距离与双目呈现。当前安装包仍为旧 `1.4.5 / code 11`，下一步由 Gemini 仅同步 Builder/ProjectSettings 至 `1.4.6 / code 12`，外部构建并校验；尚未执行升版或新版构建。

## Round 13 最新 APK：1.4.6 / code 12

- Gemini 仅同步 Builder 与 ProjectSettings 的四个版本字段；外部对照上轮冻结副本确认 Builder 的本轮差异为两行版本变更，十个相关 C# 文件在构建前后 SHA-256 一致。
- `RebuildPlayerBatch` 实际 exit 0；构建日志输出 `PICO_REGRESSION_CHECKS_SUCCESS`、`Simulation assertions passed: 797281`、`PICO_SIM_CHECKS_SUCCESS`、`PICO_SCENE_CHECKS_SUCCESS` 与 `PICO_APK_SUCCESS`。
- APK 实际包名 `com.shanghaivr.pico`，版本 `1.4.6`，versionCode `12`；体积 `293,662,280 bytes`，约 `280.1 MiB`。
- SHA-256：`0971b004e8ad1f31371ece91e100a323064b10bdd674e8de3c89aa5b0965e2a0`。
- `scripts/verify-apk.py` 验证 CRC、ARM64 / IL2CPP / OpenXR；`aapt` 核对实际版本；`apksigner` 验证 v2 签名，证书 SHA-256 为 `fcdef862bdbe4f7b578212e127748c2bf3e2f7be351a387bc51a5792ebe48510`，与之前包一致。
- 独立归档：`/Users/bytedance/hub/shanghai-vr/build-apk/releases/1.4.6/shanghai-vr-pico4u.apk`；相邻 `.json`、`.sha256` 与 `source-sha256.txt` 已保存，归档副本 SHA-256 与校验后的原包一致。
- 完整构建与校验证据：`/tmp/shanghai-gemini-coop-20261216/round13/build/`，其中 `build.log`、`aapt-badging.log`、`apksigner.log`、`release-verified.json` 为实际运行结果。
- 本次未安装到 PICO；真机启动、立体画面、手柄和帧率尚未验收。银行菜单底部副提示的近掩体遮挡仍待后续打磨。
- 构建期间 Gemini 只读核对了 Round 14 方案，未修改源码；下一轮将处理 Won 手柄入口二次确认、菜单移动/确认/返回反馈、主动暂停武器回稳与延迟触觉取消。上述拟议内容不计入本包。

## Round 14：实现后审读，尚未实跑

Gemini 已完成六个 Runtime 与两个既有 Editor 测试的改动并冻结；首版副本、十三个文件 SHA-256 与对照 1.4.6 的差异保留在 `/tmp/shanghai-gemini-coop-20261216/round14/implemented/`。外部 `git diff --check -- '*.cs' '*.sh'` 通过，尚未执行本轮 Unity 校验。

审读确认：Won 手柄入口先保存通关、转入默认取消的新战役确认页；公开 RestartGame 与 Lost 重试保持原有逻辑。菜单反馈复用现有声音与音量门控；主动暂停使用非缩放时间收稳，安全暂停与清场立即重置，延迟触觉位于本帧输入和安全检查之后且到期再次校验。射线仍使用不带视觉偏移的姿态，核心仿真与版本未修改。

外部发现首版测试清理不完整：`CheckRound14Polish` 循环调整音量只能恢复离散值，不能恢复原音量键缺失状态；Graphics 新夹具清理时固定写入 timeScale=1。已回传 Gemini，只修两个 Editor 文件并补齐原有计划的 Won 长按返回及到期触觉遇真实不安全状态的取消回归，六个 Runtime 要求保持首版 SHA-256 不变。当前等待重新冻结；不能将本轮改动计入 1.4.6 已验证内容，也不将无硬件的状态回归写成真机声音或振动验收。

Gemini 已补齐清理并重新冻结。外部保存修正版至 `round14/pre-test/`，逐字节比较确认六个 Runtime 与首版一致；差异仅在两个 Editor 测试中。音量键是否存在、原始值、MasterVolume、AudioListener.volume 及实际 timeScale 均有明确恢复逻辑，Won 长按返回与到期时真实安全检查失败的状态回归已补入。下一步运行 PlayMode、Regression、Simulation 及图形检查；目前仍未执行本轮 Unity 校验。

### Round 14：外部复测

修正版十三个源码文件在验证前后 SHA-256 一致。外部实际执行结果：

- PlayMode：exit 0，`PICO_RUNTIME_CHECKS_SUCCESS`。新确认保护、菜单桌面反馈门控、主动暂停非缩放平滑回稳及安全清零检查通过；既有射击、左手雷、HUD 生命周期、存档续玩、寻路与输入隔离检查通过。退出 PlayMode 后 Editor PlayerPrefs 恢复。
- Regression：exit 0，工程、输入与缓冲区回归通过。
- Simulation：exit 0，797,281 条断言通过。
- GPU Graphics：首跑 exit 1，既有 135 张截图及新增暂停前/首帧截图通过；在新增中段采样处失败，尚未取得完整五帧证据。
- Campaign：exit 0，`PICO_CAMPAIGN_CHECKS_SUCCESS`，16 关、64 地点、7 次护送、14 处补给、8 处场景破坏、22 处运载物位移贯通；退出 PlayMode 后 Editor PlayerPrefs 恢复。加速自动瞄准，不代表人工游戏时长。

本轮日志保存至 `/tmp/shanghai-gemini-coop-20261216/round14/{runtime,static,graphics}/`。以上为 Unity 桌面验证，未验证 PICO 实际手柄采样、声学质量、真实振动或真机帧率。本轮暂未出包。

Graphics 首错为 `Weapon pause mid frame did not capture smooth intermediate settle: first=13.50625 mid=13.50625`（`ShanghaiVRReleaseChecks.Graphics.cs:276`）。夹具以固定 `tilt > 16` 等待中段，但实际首帧已低于 16°，因此未等待下一帧，立即拿同一状态比较。外部审读确认需要修改采样时序；不能据此宣称武器停止回稳，也不能放宽首帧、严格下降与归零断言。已保留失败报告与真实截图，等待 Gemini 最小修正。

### Round 15：菜单遮挡对照实验

Gemini 只读核对确认银行近掩体与前景武器会挡住菜单底部。已授权其仅在既有 Graphics Editor 文件中修正上述采样时序，并添加主菜单独立 `UI/Default` 材质克隆实验。保持同一真实银行机位、1.75 米菜单距离，记录 `unity_GUIZTestMode` 实际属性与图像结果；拍默认、克隆及恢复三张对照图，并确定性恢复材质、时间缩放与机位。暂不改运行时代码、全局字体材质、枪上 HUD、准心或 XR 配置，也不预设 Canvas 一定接受该材质设置。实验前快照在 `round15/baseline/`；尚未取得结果。

Gemini 已完成并冻结。外部对照 `round14/pre-test/source/`，十三个文件中仅 `ShanghaiVRReleaseChecks.Graphics.cs` 有差异；其余十二个文件逐字节一致。暂停中段采样改为至少等待一帧并以 `firstTilt * 0.72` 为等待目标，原首帧非零、严格下降、最终归零与恢复倾角断言全部保留。遮挡实验仅记录真实差异，不用像素变化代替可读性判定。外部已开始 GPU 复测，日志在 `round15/graphics/`，冻结快照在 `round15/pre-test/`。

GPU 复测实际 exit 0，`PICO_GRAPHICS_CHECKS_SUCCESS`，143 张真实 1280×720 PNG，退出 PlayMode 后 Editor PlayerPrefs 恢复，十三个源码 SHA-256 验证前后相同。暂停前、首帧、中段、归零和恢复五帧全部通过。

银行菜单实验结果：克隆创建时 `HasProperty=false`，赋给 Canvas 后 Image 与 Text 的 `materialForRendering` 实际为 `UI/Default`、queue 3900、`unity_GUIZTestMode=8`。底部区域默认到实验变化 6,041 像素，恢复原材质后该区域差异为 0；全图恢复差异 177 像素来自帧间变化，不当作菜单残留。外部核图确认实验保留了被石台裁掉的菜单底部背景，中文文字正常。原始图与两张预览保存在 `build-apk/review-1.4.7/` 下；此时仅有预览，尚未生成 1.4.7 APK。

已授权 Gemini 将实测材质克隆最小接入 `ShanghaiVRHud`：每个 HUD 单独持有一个菜单材质，仅赋主菜单 Graphic；复用并成对销毁，不改其他 Canvas、全局字体或默认材质。既有 PlayMode 补唯一性与生命周期验证，Graphics 保留真实默认/实验/恢复对照并增添运行时实图。当前等待接入冻结与复测，尚不能将运行时菜单遮挡修正写成已完成。PICO 双目舒适度仍待真机检查。

运行时接入已由 Gemini 完成，外部首版快照为 `round15/runtime-pre-test/`。代码差异仅一个 Runtime 文件（`ShanghaiVRHud.cs`）与两个既有 Editor 文件：主菜单共用唯一克隆，禁用后复用、销毁时释放；Graphics 改为先拍真实运行时菜单、临时恢复默认材质作对照、最后恢复运行时克隆。

外部发现 PlayMode 新销毁检查的 `(fontMat == null || fontMat != null)` 为恒真断言，无法发现字体材质被销毁。已回传要求只修该测试：预先保存原字体材质是否存在，销毁 QA HUD 后检查原材质仍存活；Runtime 和 Graphics 不变。尚未执行本次接入后的 Unity 校验。

Gemini 已按要求只修 PlayMode 并重新冻结，外部 `cmp` 确认 Runtime HUD 和 Graphics 与接入首版逐字节相同。修正版快照为 `round15/runtime-final-source/`。外部 PlayMode 实跑 exit 0，`PICO_RUNTIME_CHECKS_SUCCESS`；菜单材质唯一性、重初始化幂等、禁用复用、销毁释放及原字体存活断言通过，全部既有动画、菜单、存档、射击和输入回归继续通过，退出后 Editor PlayerPrefs 恢复。十三个源码哈希前后一致。

最终运行时 GPU 校验正在执行，日志为 `round15/graphics-final/`。尚未更新版本字段或生成本轮 APK。

最终 GPU 实跑 exit 0，`PICO_GRAPHICS_CHECKS_SUCCESS`，143 张 PNG，Prefs 恢复、十三个源码哈希前后一致。外部核图确认运行时银行菜单中文字正常，底部背景完整；真实运行时与恢复后的 footer 区域差异为 0。最终菜单预览、暂停五帧、过程动效、143 张原图和三项运行报告已保存到 `build-apk/review-1.4.7/`。

已回传 Gemini，仅同步 Builder 与 ProjectSettings 的四个版本字段至 1.4.7 / code 13，保持玩法、测试和材质冻结。随后执行正式 APK 构建与版本、完整性、签名校验。当前尚未出包。

四个版本字段已由 Gemini 同步并冻结。外部对照最终测试源码，十三个文件仅 Builder 两行版本值有差异，其他十二个文件逐字节一致；ProjectSettings 两个版本值实际为 1.4.7 / 13，原文件快照已保存。`RebuildPlayerBatch` 已开始，完整构建日志在 `round15/build/`，发布源码快照在 `round15/release-source/`。构建期间 Gemini 仅只读准备下一轮体验改进，禁止修改文件或运行另一实例 Unity。

### 1.4.7 正式构建、验证与归档

`RebuildPlayerBatch` 实际 exit 0，构建中 Regression、797,281 Simulation、Scene 和 APK 四个成功标记均存在。外部 APK 校验器通过 CRC 与 ARM64 / IL2CPP / OpenXR 库检查；`aapt` 实读为 `com.shanghaivr.pico`、1.4.7、versionCode 13；`apksigner` 验证 v2 签名通过，证书 SHA-256 与先前可安装版本一致。归档复制后 APK 哈希再次一致，发布十三个源码哈希及完整 ProjectSettings 副本在构建前后均一致。

- 归档 APK：`build-apk/releases/1.4.7/shanghai-vr-pico4u.apk`。
- 体积：293,662,796 bytes，约 280.1 MiB。
- SHA-256：`db9a2c82391d12837a4d59c41828707ce6b6f16086c301cc197187d11d038a17`。
- 桌面证据：`build-apk/review-1.4.7/`，143 张原图、菜单与过程动画预览、暂停五帧、银行运行时对照、PlayMode / Graphics / Campaign 报告。
- 未验证：PICO 真机启动、双目舒适度、真实手柄采样、声学质量、振动与帧率。未执行 `adb install`。

本包相对 1.4.6 的实质改动为通关重开确认、菜单移动/确认/返回反馈、主动暂停武器平滑回稳及安全清零、主菜单独立材质防遮挡；未新增 shader、资产或依赖。正在继续只读核对下一轮的切关保护与失败、存档、结算体验。

## Round 16：下一轮体验核对

1.4.7 已完成归档，当前无 Unity 实例运行。Gemini 只读提出三个改进，外部对照实际源码确认：

- 暂停时任务页的开始项直接调用 `StartSelectedMission()`（`VRPlayerController.cs:561-567`、`:673-681`），没有二次确认。当前关打到后续段时误确认会重新从目标任务第一段进入并保存起点。建议新增仅 Paused 可用的 `ConfirmSwitchMission` 页面，默认取消；Ready 选关和公开 API 保持契约。
- Lost 页没有覆盖 `CurrentJournal`，会残留“进行中”；“保留进度”没有说明存档粒度（`ShanghaiVRHud.cs:1278-1284`、`:1323-1330`）。`CreateCheckpoint` 复制战役记录并只存任务索引，`RestoreCheckpoint` 经 `LoadMission` 从任务第一段恢复（`Core/GameSimulation.cs:841-877`）；游戏内 `RestartGame` 则经 `RetryCurrentBeat` 回到当前段起点。需要把失败页和暂停页的说明写清，并补真实 Lost 截图。
- 长按 B/Y 达 1.2 秒时，`HandleSecondaryInput` 直接 `QuitGame()`，没有返回反馈（`VRPlayerController.Input.cs:321-330`）。可复用既有短按返回音效与安全门控轻触觉，仅从非 Ready 状态成功返回时触发，不能在 Ready 或不安全状态误播。

`MenuPage` 定义及 `MenuOptionCount`、`OpenMenuPage` 均在 Runtime `VRPlayerController.cs`，不必修改 Core。新增确认页面还须检查 `BrowseMissions`：确认中左摇杆不应改变目标或跳回选关页；确认按钮要保持现有中性重臂与按住不连发约束。以上尚未实施，后续由 Gemini 最小改动既有文件、外部执行 PlayMode 与图形复测。当前通过的通关页、已有新战役确认和菜单防遮挡无需重做。

### Round 16 首版实施与外部行为验证

Gemini 已实施三个 Runtime 文件、两个既有 Editor 检查及其交接文档。外部源码副本与相对 1.4.7 的差异保存在 `/tmp/shanghai-gemini-coop-20261216/round16/pre-test-read/`，其余八个采集文件未变，版本保持 1.4.7 / 13。

首次启动命令误用了 `ShanghaiVR.Editor`，Unity 完成编译后因检查类找不到退出，未进入行为检查；日志在 `round16/runtime/`。修正为真实 `ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks` 后，实际 exit 0，`PICO_RUNTIME_CHECKS_SUCCESS`、`PICO_PREFS_FINALIZED_AFTER_PLAYMODE` 均存在，十三份源码在前后哈希一致。真实报告在 `round16/runtime-actual/release-checks-result.md`。

首版新增行为回归验证默认取消、中性重臂、确认期间冻结选关、取消不改关/段/分数/存档、确认后同关重开与异关切换、Ready 与公开 API 原契约、Lost 重试当前段及退出续玩从任务第一段开始。全部既有动画、射击、存档、手雷、输入隔离与寻路回归继续通过，退出后 Editor PlayerPrefs 恢复。反馈检查只覆盖桌面状态、静音和共享音高，不能据此宣称实际声音或 PICO 振动已验收。

外部审读继续收紧三个边界，已通过 computer-use 回传 Gemini 并观察到接收与执行：

- 从 Transition 暂停时，Core 实际保存下一关起点；暂停页不能无条件说“保留本关起点”，改为准确的存档任务起点提示，并补该路径回归。
- 切关会放弃整个本关未结算成绩和段内进度；确认正文应说明这一范围，不能只说当前段未完成进度。
- `QuitGame` 会重设 `SafetyPaused`；返回反馈须在退出前保存安全许可，退出后继续检查真实安全状态。另补负数与 `Stages.Length` 的真实数组越界拒绝，首版仅有锁关值 9 的检查。

当前等待 Gemini 最小修正后重新冻结，再执行 PlayMode 与 Graphics；尚未生成本轮新版本或 APK，PICO 真机仍不可用。

### Round 16 最终源码与 PlayMode 复测

Gemini 已完成上述收紧并重新冻结。外部对照首版快照，只有两个 Runtime 文件
（`VRPlayerController.Input.cs`、`ShanghaiVRHud.cs`）与既有 PlayMode 检查发生本次修正；
切关控制器和 Graphics 首版逐字节不变，全部十三份源码快照位于
`/tmp/shanghai-gemini-coop-20261216/round16/final-read/`。

最终 PlayMode 实跑 exit 0，`PICO_RUNTIME_CHECKS_SUCCESS` 与
`PICO_PREFS_FINALIZED_AFTER_PLAYMODE` 均存在。新增 Transition 清关后暂停、长按退出、
续玩落下一关第 1 段，以及锁关、负数和 `Stages.Length` 的双重拒绝全部通过；
原有输入、射击、寻路、存档、菜单材质与过程动画回归继续通过。退出后 Editor
PlayerPrefs 恢复，十三份源码 SHA-256 前后一致。真实日志与报告在
`round16/runtime-final/`，尚不能据此宣称声学输出或 PICO 触觉已验证。

最终 GPU 图形检查正在执行，输出目录 `round16/graphics-final/`。
Gemini 同时仅只读核对下一轮长按返回可视进度，不修改冻结源码，不运行 Unity。
当前版本仍为 1.4.7 / code 13，尚未生成本轮 APK。

最终 Graphics 实跑 exit 0，`PICO_GRAPHICS_CHECKS_SUCCESS`、Prefs 恢复与十三份
源码哈希一致。生成 145 张真实 1280×720 PNG，比 1.4.7 新增 `hud-Lost` 与
`menu-a-confirm-switch`，原 143 张证据无缺失。外部已核对全图索引与两张新菜单放大图：
失败位置、当前段重试和续玩起点说明可读，切关页默认取消，正文如实说明放弃范围，
无重叠或底部裁切。近掩体材质恢复后的 footer 区域差异仍为 0。

原图、菜单预览与两份实跑报告已保存至 `build-apk/review-1.4.8/`；此目录此时为
待发布证据，不能视为 1.4.8 已出包。完整 Campaign 检查正在执行。

下一轮只读核对已完成：拟复用 `_statusHud` 和 `_menu` 的子节点显示长按返回进度，
直接读取既有计时，不增加 Canvas 或材质；Ready、松手、失焦和禁用必须隐藏归零。
当前尚未实施此项，也未变更冻结版本字段。

### Round 16 完整战役复测与 1.4.8 构建

完整 Campaign 实跑 exit 0，`PICO_CAMPAIGN_CHECKS_SUCCESS`、Prefs 恢复与十三份
源码哈希一致。四章 16 关 64 地点自动物理贯通，包含 14 处补给、8 处场景破坏、
7 次护送与 22 处运载物位移。此为加速自动瞄准集成检查，不代表人工游戏时长。
报告已保存到 `build-apk/review-1.4.8/campaign-result.md`。

Gemini 仅同步四个版本字段至 1.4.8 / code 14 并重新冻结。外部对照最终测试快照，
十二个非 Builder 文件逐字节不变；Builder 仅两个版本值变化；ProjectSettings 与
1.4.7 已验证副本相比仅 `bundleVersion` 和 `AndroidBundleVersionCode` 两项变化。
发布源码与完整 ProjectSettings 副本保存至 `round16/release-source/`。

`RebuildPlayerBatch` 已开始，完整日志在 `round16/build/`。构建期间没有第二个 Unity
实例，Gemini 仅只读核对下一轮计时 getter、安全清零与实际帧采样方式。
当前尚未完成新 APK 的版本、CRC、签名与归档校验。

### 1.4.8 正式构建、验证与归档

`RebuildPlayerBatch` 实际 exit 0，构建内 Regression、797,281 条 Simulation、
Scene 与 APK 四个成功标记均存在。APK 校验器通过 CRC、ARM64 / IL2CPP / OpenXR
库检查；`aapt` 实读为 `com.shanghaivr.pico`、1.4.8、versionCode 14；
`apksigner` 验证 v2 签名通过，证书与前版一致。十三份发布源码和完整 ProjectSettings
在构建前后均一致，归档复制后的 APK 哈希一致。

- APK：`build-apk/releases/1.4.8/shanghai-vr-pico4u.apk`。
- 体积：293,664,456 bytes，约 280.1 MiB。
- SHA-256：`6b2bc2e62dfc94f31e00d97505898ccf34f6ac2db61d9cde4220aee260a50e79`。
- 发布说明：`build-apk/releases/1.4.8/RELEASE.md`。
- 完整日志与发布源码：同目录 `validation/` 与 `source/`。
- 145 张原图及菜单、失败切关、过程动画、暂停回稳、菜单材质预览：
  `build-apk/review-1.4.8/`。

本包实质改动为暂停切关二次确认、精确失败与续玩说明、长按返回反馈安全门控。
下一轮长按返回可视进度尚未包含在本包中，正在继续推进。
PICO 不在身边，未安装本包；真机画面、手柄采样、触觉、声学质量与帧率仍待验收。

## Round 17：长按返回可视进度

已授权 Gemini 在两个既有 Runtime 文件中接入长按 B/Y 进度，并在既有 Graphics
检查中追加实际画面。进度读取原有 1.2 秒计时，Playing 使用现有状态 HUD 的
子节点，菜单使用现有主菜单底边；不增加 Canvas、资产或依赖。要求松手、
Ready、失焦、后台、断连和禁用立即隐藏归零，保留原有短按、长按和安全重臂行为。

Runtime 首版已完成冻结与外部静态核对，十三份快照中仅控制器和 HUD 有差异，
见 `round17/runtime-read/` 与 `round17/external-review.md`。
验证沿用既有 PlayMode 的输入与生命周期回归，本轮不新增 PlayMode 测试；
Graphics 拟增加七张 Playing / Paused / Ready 计时与取消画面，尚在实施。
桌面采样使用计时 fixture，不能代表持续 XR 按键或真机验收。
本轮尚未运行 Unity，此功能不包含在已交付的 1.4.8 APK 中。

### Round 17 PlayMode 实跑与图形采样修正

Gemini 已完成并冻结三个文件：两个 Runtime 与既有 Graphics；PlayMode 文件
逐字节未变。最终首版快照为 `round17/pre-test/`，HUD 的两处冗余清零调用
已删除，统一由 `ResetPresentationState` 处理。

现有 PlayMode 实际 exit 0，`PICO_RUNTIME_CHECKS_SUCCESS` 和
`PICO_PREFS_FINALIZED_AFTER_PLAYMODE` 均存在，十三份源码哈希前后一致。
既有射击、手雷、存档、菜单、材质、过程动画与输入回归通过。
真实日志与报告保存在 `round17/runtime/`。

外部审读发现新 Playing 三图临时脱离状态 HUD 父节点并移近相机，不能判断
正常持枪时的遮挡。已要求 Gemini 仅删除近景移动，保留七个图名、真实计时、
取消断言与恢复逻辑。Runtime 继续冻结，不需要因仅改变图形采样而重复 PlayMode。
当前尚未运行本轮 Graphics；后续从正常画面裁切放大进行可读性检查。

### Round 17 Graphics 实跑与发布准备

Gemini 仅移除了近景采样的四行与对应注释，其余十二份源码未变；
修正版快照在 `round17/graphics-source/`。
Graphics 实际 exit 0，`PICO_GRAPHICS_CHECKS_SUCCESS`、
`PICO_PREFS_FINALIZED_AFTER_PLAYMODE` 与十三份源码哈希一致均通过。
生成 152 张真实 1280×720 PNG，原有 145 图无缺失，新增七图名称为
`quit-hold-playing-{early,mid,cancel}`、`quit-hold-paused-{early,mid,cancel}`
及 `quit-hold-ready`。

外部核图确认进度从早段到中段增长，Playing 提示位于现有状态框下方，
Paused 进度位于菜单底边，取消后相应子节点隐藏；使用现有桌面持枪姿态，
没有为拍图移动状态 HUD 或相机。局部放大对照图在
`round17/quit-hold-preview.png`，完整日志和报告在 `round17/graphics/`。
近掩体菜单材质恢复后的 footer 区域差异仍为零。

已授权 Gemini 仅同步四个版本字段至 1.4.9 / code 15，其他源码冻结。
`build-apk/review-1.4.9/` 已开始保存最新菜单、过程动画与暂停预览，
此时仅为待发布证据，尚未生成或验证 1.4.9 APK。
完整 Campaign 最近在 1.4.8 通过；本轮仅改 HUD 与只读进度 getter，
没有更改 Core、输入、路线或存档，不重复该检查。

下一轮提示问题已由双方只读核对：关闭准心会覆盖空弹匣、主手投掷物耗尽
及相机过片的操作说明；左手手雷腕部提示未区分零库存和无限手雷。
尚未实施这些调整，也未验证真机手柄、立体舒适度或实际声音。

### 1.4.9 正式构建、验证与归档

Gemini 仅同步 Builder 与 ProjectSettings 的四个版本字段至 1.4.9 / code 15，
十二个非 Builder 文件与通过 Graphics 时逐字节一致；ProjectSettings 对照
1.4.8 完整副本也仅两个版本值变化。发布快照在 `round17/release-source/`。

构建期间执行工具曾重连，外部确认原 Unity 进程仍在并保留原构建，
没有重复启动。线程采样集中在场景网格资源的文件打开与读取，
样本保存在 `round17/build/unity-open-scene.sample.txt`。
原构建最终实际 exit 0，Regression、797,281 条 Simulation、Scene 与
APK 四个成功标记均存在。

APK 校验器通过 CRC、ARM64 / IL2CPP / OpenXR 库检查；
`aapt` 实读为 `com.shanghaivr.pico`、1.4.9、versionCode 15；
`apksigner` 验证 v2 签名通过，证书与前版一致。
十三份发布源码和完整 ProjectSettings 在构建前后均一致，
归档复制后的 APK 哈希再次一致。

- APK：`build-apk/releases/1.4.9/shanghai-vr-pico4u.apk`。
- 体积：293,665,612 bytes，约 280.1 MiB。
- SHA-256：`425411100fad27c7c8c26b7574f05244602be10efa31af28d2cae08cb4e86db2`。
- 发布说明与完整日志：归档目录的 `RELEASE.md`、`validation/` 与 `source/`。
- 152 张原图及长按、菜单、失败切关、过程动画和暂停预览：
  `build-apk/review-1.4.9/`。

PICO 不在身边，未安装本包；真机画面、手柄、触觉、声音与帧率仍待验收。
下一轮拟改善新长按提示可读性、准心提示优先级和手雷库存说明，
执行范围与验证约束保存在 `/tmp/shanghai-gemini-coop-20261216/round18-plan.md`；
这些改动尚未包含在本包中。

### 当前协作阻断与已准备工作

1.4.9 已完成交付后，电脑进入锁屏状态。Computer Use SDK 实际返回
`SDK error: ordinary desktop lock state changed`，无法再向 Gemini
发送下一轮实施指令，已通过异步问题请求用户解锁并保持 Gemini 窗口可用。

外部已完成 Round 18 的只读提示验收表与手雷规则核对：
左手取雷需要正库存或无限模式；弹雷不依赖库存，因此零库存仍可保留弹雷提示。
字号、间距、六组关键截图和验证范围已补充到 `round18-plan.md`。
游戏源码继续保持已验证的 1.4.9 冻结状态，尚未实施 Round 18。

### Round 18 恢复实施

用户已回复“已解锁”。外部重新观察到正确 Gemini 对话与输入框，确认桌面恢复；
十三份 `round18/baseline/` 快照与 1.4.9 发布源码逐字节一致。
Gemini 已接收第 74 轮实施指令：本步仅改 `ShanghaiVRHud.cs`，
放大新长按提示、限制准心提示覆盖、修正左手手雷库存文案与颜色。
标签使用 284×20、中心 y=4、字号16；相机就绪不受普通弹匣条件误排除。
当前等待该单文件冻结，再安排审读与图形验证，尚未运行本轮 Unity。

第 74 轮 HUD 修改已冻结，外部对十三份源码逐字节核对，仅 HUD 三处有差异，
Runtime 审读通过。第 75 轮已授权 Gemini 仅扩展既有 Graphics，
保留全部 152 原图，补六组耗尽/过片/手雷库存实图和一张正常右手持枪长按图；
读真实 Text、颜色与阶段，保存还原姿态和临时字段，不改 Runtime 或 PlayerPrefs。
当前等待 Graphics 完成后审读，再运行本轮桌面检查；尚未宣称验收通过。

本轮 PlayMode 与首轮 Graphics 实际通过，159 张图包含全部 152 旧证据，
Prefs 恢复、十三份冻结源码一致。但人工核对正常右手持枪图发现
新长按提示被枪和手遮挡，尚不能出包。
已回传 Gemini，仅把新进度根节点挂到可读的既有左侧枪牌下方，
不动旧状态 HUD、材质、输入或进度计时；待重新核图后再判断交付。

最终 `graphics-final/` 再次实际通过，159 张原图完整；
正常持枪长按提示已完整显示在枪牌下方，早段、中段与取消正常。
已生成真实截图对照 `round18/quit-hold-preview.png` 和六组
`round18/hint-preview.png`，待构建归档后保存到项目交付目录。
Gemini 已同步 1.4.10 / code 16；外部确认相对最终验证源码与
完整 ProjectSettings 只变四个版本字段，发布快照 `round18/release-source/`。
已启动本轮正式 `RebuildPlayerBatch`，全日志保存于
`round18/build/build.log` 与 `console.log`。原命令正在后台执行，
等待完成通知，不并发运行其他 Unity，不修改冻结工程。
最新已校验、可安装的归档包仍为 1.4.9。
下一轮操作指南与通知动效仅进行只读方案核对，尚未实施。

### Round 18 正式交付（1.4.10）

原构建实际 exit 0，Regression、797,281 条 Simulation、Scene 与
APK 四个成功标记齐全。CRC、ARM64 / IL2CPP / OpenXR、aapt 实际版本、
原证书 v2 签名通过，十四份发布源码与设置 SHA 构建前后完全一致；
归档 APK 与校验包哈希相同。

- APK：`build-apk/releases/1.4.10/shanghai-vr-pico4u.apk`。
- 大小：293,665,676 bytes，约 280.1 MiB。
- SHA-256：`1e655e711a0115f0fb03d801623f638e0fca51c6254d00d4577561596423d609`。
- 159 张最终原图、正常持枪提示前后对照与六组提示：
  `build-apk/review-1.4.10/`。
- 完整构建、PlayMode、最终及首次 Graphics 日志和发布源码：
  `build-apk/releases/1.4.10/validation/`、`source/`。

本轮保留首次机器通过但人工遮挡不通过的证据，再修正位置并实际复测。
这些是桌面单目验收，不代表 PICO 立体舒适度、手柄采样或帧率。
下一轮 Controls 与 Notice 的只读核对已完成，继续按最小范围实施。

### Round 19 正式交付（1.4.11）

Controls 操作指南重排为六行战斗/菜单分语境文案（840×316、字号 24、
左对齐、行距 1.22，preferredHeight 断言零换行；SetBodyLayout 显式恢复
MiddleCenter 与行距 1，Missions/Confirm/结算页不再被污染）。战斗通知条
（_feedback）新增 CanvasGroup：接受通知立即同步文字、颜色并点亮，
末段 0.22 秒 SmoothStep 淡出，非 Playing/安全暂停/失焦/后台/disable
清理且恢复不重现；优先级、1.1/2 秒时长、声音与真实 HUD 跟随不变。
ResetPresentationState 补清旧通知。

首次 PlayMode 暴露 Notice 只改 alpha 未激活 GameObject 的时序缺陷，
Gemini 补 SetActive 后复测通过。PlayMode 含 Round19 回归断言
（六行文案/对齐/返回 y-118/零换行/切页不污染、通知优先级/时长/
淡出连续性/RefreshNow 不重启/生命周期不重现），Graphics 162 张证据
含 hud-r19-notice-start/fade/end 三帧与 menu-a-controls 布局断言。
797,281 条 Simulation、Regression、Scene、APK 四标记齐全，
CRC、ARM64/IL2CPP/OpenXR、aapt 1.4.11/17、原证书 v2 签名通过，
十三份发布源码 SHA 构建前后一致。

- APK：`build-apk/releases/1.4.11/shanghai-vr-pico4u.apk`。
- 大小：293,666,452 bytes，约 280.1 MiB。
- SHA-256：`d07ba522a1d201c02a13c10a06bc5a94a9c8f83fd182161319da8772ee4a4d27`。
- 162 张原图与 Controls/通知预览：`build-apk/review-1.4.11/`。
- 完整构建、PlayMode、Graphics 日志和发布源码：
  `build-apk/releases/1.4.11/validation/`、`source/`。

桌面单目验收，不代表 PICO 立体舒适度、手柄采样或帧率。
PICO 不在身边，未安装本包；真机验收待设备可用后进行。

### Round 20：PICO 截图核对与修复（进行中）

用户提供七项真机问题，另要求主助手与 Gemini / Neon 分别仔细
检查当天头显截图。USB 已恢复，复制 59 张原图（57 游戏、2 系统）
到 `build-apk/pico-review-20261216/`，逐份校验大小与 SHA-256，
总计 127,876,830 bytes。编号副本保留 1920×1920 原像素。
双方均看完 57 张游戏原图；主助手另查看 2 张系统图。
合并裁决见 `docs/PICO_SCREENSHOT_REVIEW_20261216.md`，
Neon 独立报告见 `docs/PICO_SCREENSHOT_GEMINI_REVIEW_20261216.md`。
凌晨图的包版本未确认，不将其所有异常直接归于当前 1.4.11。

游戏及测试 C# 仍由 Gemini 修改，主助手负责审读、冻结、外部执行
和回传首错。本轮保留所有失败与后续通过日志。已重建场景，
`simulation-attempt-4` 通过 799,088 条断言，包含辅助武器跨关、
高处位置变化和真实 Drop 从 5m 落至 3.8m 平台后不再向地面下落。
98K 的实际采样开关、投影与实射对齐及生命周期检查已通过。

独立 BakeMesh 首次发现蹲靴最低点 −0.1426m（实际地面为 0），
没有用骨骼节点或放宽阈值替代检查。Neon 一次缓存真实低靴蒙皮
顶点与骨骼权重后最小抬髋；`runtime-attempt-6` 编译及全部
PlayMode 通过，39 份 C# / 场景哈希一致。地面站蹲最低点均 0，
站姿恢复无漂移；高台蹲姿 3.8000m，Drop 落地 _falling=false。
仍需真实图形和真机检查，浪人姿态的角度变化不代替观感验收。

用户已明确无人摩托车应“滑行减速后停住”，当前交由 Neon 窄范围
修正骑手关联与惯性停车。人质、四类车辆消耗、墙体真实攻击，
新增场景图、完整战役与正式出包尚未完成。
当前可交付的最新归档仍为 1.4.11；未宣称已生成 1.4.12。

摩托车专项随后完成：Neon 104–107 修改实际车体关联与单次失能
滑行，并补真实 TryShoot 杀骑手、位移采样、停止、暂停恢复、
重进与实际 Hit 消耗检查。审读纠正了跨增援组只比较相对 SpawnAt、
静止后旧速度残留和 Editor 直读 internal 字段的问题。
`runtime-attempt-7` 首错为固定 30 帧后要求推进 0.1s；改为有限
等待实际 RouteTime 后保留原断言。`runtime-attempt-8` 先遇到旧
Round14 暂停动画时序失败，39 份哈希一致，源码不变复测。
`runtime-attempt-9` 全部 PlayMode 通过，Runtime / Prefs 成功标记
齐全，39 份哈希一致。实际死亡后滑行 1.455m 停车，静止死亡
漂移 0；暂停恢复、重进、消耗后不更新均通过。图形与真机待验收，
并保留旧暂停检查的失败证据，不声称其时序绝无不稳定。

Neon 108–111 随后只编辑既有 PlayMode，补真实人质、四类车辆、
两种合法敌方载具残骸与墙体/平台专项。外部审读先纠正墙前后靶
同时启用可能假通过的检查：隔离单靶，墙后最近命中必须为真实
`RearBuildingWall`。首次 `runtime-attempt-10` 停在重复 Equip(Pistol)
夹具前提；第二次 `runtime-attempt-11` 已通过真实人质与四车辆，
停在无油桶地点的夹具调用。均保留首错日志并交 Neon 最小修正，
没有修改运行时契约、放宽阈值或跳过真实攻击。

`runtime-attempt-12` **exit 0，全部 PlayMode 通过**，Runtime 与
Prefs finalized 标记齐全；39 份 C# / 场景哈希一致。真实人质手枪
单发与玩家爆炸立即 Lost、后续不推进通过；CarBlast/Truck/
Motorbike/Boat 分别经 3/5/3/6 次真实射击消耗，无错误 Spent base，
碰撞禁用、重复无奖励通过；油桶残余与 ArmoredCar/Tank 合法终结
残骸保留。墙体双向最近射线通过，ResolveShot 墙后最近命中
RearBuildingWall（19.21m）、墙前命中测试靶（17.82m）。
Deck 顶与计划站位支撑均为 3.8m；活跃高台兵靴底及 Drop 落地
由独立几何专项覆盖，不把计划站位几何混称自然增援验收。

场景摆件修正、保留旧 162 张的新增图形证据、完整 Campaign 与
新 APK 尚未完成。Neon 111 已冻结，目前没有 Unity 运行。

Neon112 实施第一批招牌、灯笼与安全提示；外部审读发现用整个
灯笼 bounds 中心代替真吊杆顶，z 方向偏差约 0.3275m，另有
Indoor 支撑底固定 0.12m、Safety 图注入状态后等待一帧可能被刷新
污染的问题。交 Neon113 定点修正：读取实际 Lantern_Root 第三
submesh 顶端顶点经真实矩阵测轴心，Indoor 优先屋顶吊挂、无屋顶
量支持面接地；Safety 先等菜单稳定，再同帧注入、断言、Capture。
没有放宽旧检查阈值或修改资源、配置、版本。

`scene-attempt-2`、`runtime-attempt-13`、`graphics-attempt-1`
全部 exit 0，Runtime/Graphics 与 PlayerPrefs 恢复标记齐全，
39 份 C# / 场景哈希一致。图形保留旧 162 张并追加 6 张，共 168；
主助手逐张查看新增六图。Safety 缺样/恢复待松键两图状态正确，
招牌字形完整可见，街面与 Indoor 灯笼可见吊挂。独立灯架的新增
近景却误取 StreetBay 灯笼，不能把自动检查通过算该项观感通过；
后续修实际实例定位。纸罩和建筑石材/框线仍需美术打磨。

用户睡前新增合并血量/剩余弹药状态牌、提升房子建模，并要求
两方并行减少等待。Neon114 在冻结图形验证期间并行只读核对
HUD 合牌、模块化建筑与 scene-second 实施点；不修改文件，
外部再次核验 39 份哈希一致、61 份源码/配置对比零变化。
主助手查到石框来源为 cobblestone_02 的鹅卵石纹理；近景仍有
浅门窗、硬框线与重复模块。新增目标与原截图修复一并推进，
尚未新包、未宣称 PICO 真机体验验收。
