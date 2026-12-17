# 上海 VR 改进大清单（全量 CR Backlog）

- 审计日期：2026-12-16
- 审计方式：纯静态 Code Review（多分片 + 独立证伪复核），未运行脚本/构建/真机
- 基线提交：`527785e`（另有 10 个文件未提交 WIP，+773/-88，见文末「WIP 状态」）
- 规模：约 21,070 行 C# / 16 关 × 4 段 / 单场景约 2.5 万 GameObject
- 证据分级：【证实】= 已逐行核对；【复核成立】= 独立 agent 证伪后仍成立；【需真机】= 静态无法定论

> 用法：按「波次」推进，每条可勾选。P0 是发布/数据/法律阻断项；P1 是直接影响玩法与真机体验的硬伤；P2 是健壮性与打磨；P3 是内容/产品化。修复时坚持最小 diff，每条改完跑对应校验（见末尾验收）。

---

## 波次 0｜止血与决策（先做，避免带着已知问题继续叠改）

- [ ] **0.1 先把当前 WIP 拆提交落盘**【证实】
  10 个文件未提交（GameSimulation / HUD / 多个 VRPlayerController partial / WeaponVisuals / next.sh / Architecture）。审计期间观察到场景与 ProjectSettings 被外部进程改动、计数前后不一致，存在序列化冲突丢失风险。
  建议按 `Core 仿真 → Runtime 输入/战斗 → HUD/视觉 → Editor/脚本` 拆 3~4 个符合 Angular 规范的 commit。

- [ ] **0.2 决策「辅助/作弊菜单」的产品定位**（见 P0-1），在继续扩功能前定方案。

- [ ] **0.3 决策 CC-BY-NC 资产的分发范围**（见 P0-2）：仅自用/内测可暂留；一旦上架 PICO 商店或公开分发必须先替换。

---

## P0｜发布 / 数据 / 法律阻断

### P0-1 作弊/辅助菜单无发布门控，且跳关污染正式存档【证实+复核成立】
- 入口无宏门控，暂停即出现 6 项菜单，最新 APK（2026-12-15 23:52）的 `global-metadata.dat` 已确认含「锁血无敌 / CheatGodMode / 跳到下一小关」等字符串。
  - 入口：[VRPlayerController.Input.cs#L252-L257](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L252-L257)、[#L369-L386](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L369-L386)
  - 执行：[VRPlayerController.cs#L515-L569](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L515-L569)
  - UI：[ShanghaiVRHud.cs#L751-L799](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs#L751-L799)
- 跳关直接抬高 `UnlockedStage`，并经 `EnterMission → SaveCheckpoint` 持久化，污染正常解锁进度：[GameSimulation.cs CheatSkipStage](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L367-L376)、[VRPlayerController.cs#L571-L584](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L571-L584)。
- `CheatGodMode/CheatNoReload` 不随新战役复位（同会话永久残留，与 HUD「仅当前游玩」文案不符）：[GameSimulation.cs#L251-L257](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L251-L257)。
- 最小修法（二选一或组合）：
  1. 调试向：整菜单与 `ExecuteCheat` 用 `#if DEVELOPMENT_BUILD || UNITY_EDITOR` 包裹，正式包不可达；
  2. 若作为正式「无障碍/辅助功能」保留：跳关/全武器不写 `UnlockedStage`、不进通关统计，作弊会话单独标记且不写存档；`Reset/StartNewCampaign` 复位两个开关。

### P0-2 CC-BY-NC（非商业）资产已进包，公开发布有版权风险【README 自承 + 引用链证实】
- 确定为 NC 且被代码/构建引用、已打进 APK：
  - **Katana 武士刀**（CC-BY-NC-4.0）：[README.md#L58](file:///Users/bytedance/hub/shanghai-vr/README.md#L58)；运行时节点 `Enemy_Katana` [ShanghaiEnemyVisuals.cs#L918](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs#L918)。
  - **Opel Blitz 卡车**（CC-BY-NC-4.0）：[README.md#L61](file:///Users/bytedance/hub/shanghai-vr/README.md#L61)；`Vehicle_Truck` [ShanghaiRouteEncounter.cs#L545](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiRouteEncounter.cs#L545)。
  - **Elco PT 炮艇**（CC-BY-NC-4.0）：[README.md#L63](file:///Users/bytedance/hub/shanghai-vr/README.md#L63)；`Vehicle_Gunboat` [ShanghaiRouteEncounter.cs#L625](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiRouteEncounter.cs#L625)。
  - **Ronin 浪人**：审查在源 GLB 内读到 CC-BY-NC 声明（二进制含 license 字段，建议人工再确认），且实际出战 [GameSimulation.cs#L1159](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L1159)、预制体绑定 [ShanghaiVRBuilderMenu.cs#L422](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L422)。
- 处置：上架/商用前用 CC0 或可商用同类型资产替换这 4 项（或取得授权）；自用内测可不处理但需明确不分发。

### P0-3 许可记录失实、署名不完整、包内无 Credits【证实】
- [art/licenses/LICENSES.md#L3-L6](file:///Users/bytedance/hub/shanghai-vr/art/licenses/LICENSES.md#L3-L6) 声称模型/贴图/HDR「全部自研、无第三方导入」，与 `art-source/scripts/import_external_*.py`、README 署名表、GLB 来源直接矛盾。
- README 只署了 13 项武器/载具，**漏署全部 Sketchfab 角色与第一人称手臂**（多为 CC-BY，仍须署名）。
- APK/游戏内无任何 credits/开源许可页（全 Scripts 检索 `credits/鸣谢/Sketchfab` 零命中），仅字体 OFL 文本在包内。CC-BY 要求随分发保留署名与许可。
- 最小修法：重写 LICENSES.md 为真实资产清单（名称/作者/许可/来源 URL）；补齐 README；在主菜单/暂停菜单加「鸣谢与许可」页并把 LICENSES 打进 Resources。

### P0-4 CI 「绿灯」实为缺密钥静默跳过，PR 无 Unity 编译门禁【证实+复核成立】
- push 缺 secret 时 `secrets_check` 仅打印 skip、退出码 0，build/verify/upload 全跳过但 workflow 成功：[pico-apk.yml#L99-L111](file:///Users/bytedance/hub/shanghai-vr/.github/workflows/pico-apk.yml#L99-L111)。
- build job 仅 `workflow_dispatch` 或 push-main 且 secret 就绪才跑（[#L58](file:///Users/bytedance/hub/shanghai-vr/.github/workflows/pico-apk.yml#L58)）；PR 的 fast-checks 只跑 Python 单测 + asmdef JSON + bash 语法，**不编译 2.1 万行 C#**（[#L26-L53](file:///Users/bytedance/hub/shanghai-vr/.github/workflows/pico-apk.yml#L26-L53)）。
- [docs/UNITY_CI.md#L14](file:///Users/bytedance/hub/shanghai-vr/docs/UNITY_CI.md#L14) 「缺项明确失败、不伪装绿灯」仅对手动触发成立，与 push 实际行为相反。
- 最小修法：① push 分支缺 secret 时该步骤 `exit 1`（或拆一个 required 的校验 job）；② 配齐 secret 后手动 dispatch 跑通一次冷构建；③ PR 增加不依赖 license 的编译/EditMode 测试门禁（可用 game-ci test 或本地 Unity 编译）；④ 更正文档表述。

### P0-5 versionCode 永不递增【证实】
- 恒为 `1.4.3 / code 9`：[ShanghaiVRBuilderMenu.cs#L93-L94](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L93-L94)、ProjectSettings 同为 9；CI `versioning: None`（[pico-apk.yml#L127](file:///Users/bytedance/hub/shanghai-vr/.github/workflows/pico-apk.yml#L127)），校验还反向要求 APK 与该硬编码一致。
- 后果：每个包都是 code 9，商店/覆盖安装可能拒重号，测试包易混。
- 最小修法：CI 注入 `ANDROID_VERSION_CODE`（如 `基线 + github.run_number`）并在构建时写入 PlayerSettings，verify 同步改为读期望值。

---

## P1｜玩法公平性与确定性 Bug

### P1-1 敌人「有视线必中」、零散布，头部移动无法规避【证实+复核成立】
- 射线从枪口精确指向头显位置，无命中骰/散布/失误，LOS 通过即扣血：[VRPlayerController.Enemies.cs#L49-L65](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Enemies.cs#L49-L65)；仿真开火也无命中随机：[GameSimulation.cs#L1043-L1066](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L1043-L1066)。
- 这是「敌军傻傻的 / 交火变限时躲射线」的核心：掩体是唯一防线。
- 最小修法：按距离、敌人移动/压制、玩家移动给命中概率或角度散布（如基础 0.55~0.85，远距离/玩家快速移动下降），未命中走现有 `Tracer` 偏出；保留掩体与 Warning 的战术价值。需要与数值一起调（见 P1-7）。

### P1-2 Boss 长谷川单发 100 = 满血即死【证实+复核成立】
- [GameSimulation.cs#L872-L877](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L872-L877) 发 `damage:100`；`ApplyPlayerDamage` 无无敌帧（[#L517-L523](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L517-L523)），2 秒警告后视线成立即秒杀。
- 最小修法：伤害降到 ~30~45 并给可躲避的偏弹道/明显预警，或加受击无敌帧；与 P1-1 散布联动。

### P1-3 RetryCurrentBeat 不清累计统计、可重复领补给【证实，持久化影响受限】
- [GameSimulation.cs#L267-L309](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L267-L309)：保留 Score/Kills/Shots/Hits/Headshots，敌人整批重建可重复击杀；`SupplyCollected=false` 可重领 +15 血/+2 雷/+弹匣；备弹 `Max(旧, Cap×3)` 免费补。
- 持久化链路：首通累计写入 `_campaign`（[#L781-L787](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L781-L787)），但读档有 Kills/Score 钳制兜底，弹药不跨启动存档。结论：**会话内可稳定刷分/刷资源**，与文件头「重试不刷数据」设计承诺相悖。
- 最小修法：进入 beat 时对七项统计与补给状态做快照，重试整体回滚；或同 beat 重复击杀/补给不计分、不重复发放。

### P1-4 右手爆炸物在「原点/枪管被挡」时先扣弹后 return，弹体消失【证实+复核成立】
- [VRPlayerController.Combat.cs#L54-L63](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Combat.cs#L54-L63)：先 `TryShoot` 扣弹，之后才 `if (shot.Blocked) return;`。
- 复核澄清：普通「瞄墙」会正常生成弹体炸墙；吞弹只发生在手/枪口/头部线段被挡、原点被堵或物理溢出。左手独立投掷已在扣弹前判 Blocked（[Hands.cs#L252-L255](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Hands.cs#L252-L255)），左右手行为不一致。
- 最小修法：爆炸物在 `TryShoot` 前统一拦截 blocked/池满（池满已正确不扣弹），与左手对齐。

### P1-5 A/X 切装备会误取消左手正在握持的手雷【证实+复核成立，不耗雷】
- Playing 分支无条件 `InvalidateInputs()`（[Input.cs#L243-L248](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L243-L248)），而 `InvalidateInputs()` 必调 `CancelLeftGrenade()`（[#L200-L212](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L200-L212)）。
- 后果：左手握雷时按 A/X 切枪，投掷被取消、需松握重抓，破坏「双手独立」设计。
- 最小修法：切装备只复位右手输入与切枪锁存（`_rightInput.Invalidate()` + `_weaponLatched` 等），不调用全局 `InvalidateInputs()`、不取消左手雷。

### P1-6 安全暂停恢复门槛过严，左手短暂遮挡即全局停且可能难恢复【证实，属安全设计但体验偏硬】
- 要求头显 + **双手柄**都满足 Position|Rotation 追踪（[Input.cs#L174-L177](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L174-L177)）；恢复需所有按键中性且摇杆模长 <0.25（[#L86-L92](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L86-L92)）；恢复后不自动解除，需 B/Y，A/X 甚至会重开任务（[VRPlayerController.cs#L240-L242](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L240-L242)）。
- 与历史「手柄/追踪导致卡住」投诉同源。
- 最小修法：非战斗必需的左手短暂丢失改为降权/提示而非全局暂停；恢复只要求参与恢复的按键中性；明确提供「继续」而非误触重开。

### P1-7 数值曲线锯齿 + 武器断层 + 补给缺口【证实】
- 每关人数：56/120/128/**252**/120/172/200/240/212/184/132/184/**60**/188/252/176（[GameSimulation.cs#L102-L107](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L102-L107)），第 4 关后腰斩、第 13 关仅 60。
- 敌人血量长期固定 2/4/5/6/26/48，仅 Boss 随关成长；伤害固定。结合零散布，后期机枪/忍者齐射理论 3~5 秒清空 100 血。
- 武器表（[#L157-L167](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L157-L167)）：汤姆森 DPS 仅略高于手枪且伤 1 对 2HP 兵要 2 发；狙击 DPS 最低且全关仅 20 发、补给点从不补狙击；马克沁 DPS 53 但固定枪不可换弹。
- 第 13 关（index 12）无补给点、无回血（补给逻辑 [#L447-L461](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L447-L461)）。
- 最小修法：人数曲线平滑到 ±15%；引入 `1 + 0.04~0.06×stage` 的 HP/伤系数并与 P1-1 命中率联动；汤姆森伤 2 或提速；狙击加入补给；高伤关增加医疗点。**改后用 SimulationChecks 与多轮模拟复测。**

### P1-8 目标机制空转：防守/爆破名不副实【证实】
- `HoldSeconds`（守点时长）全代码无读取（[GameSimulation.cs#L152](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L152)）；`Demolish` 在 16 关零使用，`DamageObjective` 恒 return，目标进度每帧被覆盖（[#L525-L537](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L525-L537)、[#L734](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L734)）；Defend 与 Clear 结算完全相同。
- 最小修法（二选一）：实现真正的计时守点/爆破读条与目标受击；或删除死字段、把 HUD 目标文案改成按真实 RouteFeature（人质/护送）判定，避免「假目标」。

---

## P1｜真机性能 / 渲染 / VR 配置

### P1-9 单场景渲染规模大、零 LOD、无烘焙遮挡，渲染配置偏重【证实，帧耗需真机】
- [ShanghaiMain.unity](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scenes/ShanghaiMain.unity)：约 **2.46~2.54 万 GameObject、1.59~1.66 万 MeshRenderer、0 LODGroup**；`OcclusionCullingData: {fileID: 0}` 无烘焙遮挡（不同时点计数因场景被重新生成而略有差异）。
- **129 盏灯全部 Realtime**（128 Point + 1 Directional）；点光均无阴影，URP 每物体附加光上限 2（已有缓解）。
- [PicoURP.asset](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Settings/PicoURP.asset#L26-L57)：MSAA 4x、主光阴影 2048、距离 40m、3 级联、软阴影；HDR 关、renderScale 1.0、附加光阴影关（对冲项）。GraphicsSettings 指向该 asset，Quality Android 档回退全局，无更低覆盖。
- 最小修法（先抓 PICO Profiler 基线再按数据调）：MSAA 4→2；阴影 2048→1024、级联 3→2、距离 40→25；非当前关卡灯光禁用/改烘焙假光斑；静态建筑补 BatchingStatic 或合并、格子放大；烘焙 Occlusion Culling；远景/道具加 LOD。

### P1-10 无目标帧率/刷新率策略，FFR 生效未闭环【证实+需真机】
- 全工程无 `Application.targetFrameRate` / 刷新率 API；仅 [Input.cs#L126-L135](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L126-L135) 每秒把 `foveatedRenderingLevel=0.65` 重设一次（`UNITY_ANDROID && !EDITOR`），PICO runtime 是否走 Unity foveation 路径未知；OpenXR 设置 `foveatedRenderingApi:0`、PICO performance feature 未启用。
- 最小修法：显式请求 90Hz（PICO 推荐档），用 PICO Developer Profiler/日志确认 FFR 实际生效，必要时接 PICO OpenXR FFR 扩展；加帧率自适应（降 renderScale/阴影而非硬卡）。

### P1-11 单场景全量同步加载、网格资产巨大且常驻【证实】
- 仅 1 个场景（EditorBuildSettings 只含它），无 LoadSceneAsync/Addressables；生成的 `Settings/Meshes` 约 1.1GB / 1.6 万+ asset（gitignore，CI 冷重建），场景文件约 53MB，APK 280MiB、解压约 695MB。
- 后果：启动同步卡顿、16 关网格常驻内存、CI 冷构建耗时/失败面大。
- 最小修法（中长期收益最大）：按章/关拆场景或 Addressables 异步加载，只驻留当前关；短期开 `StripUnusedMeshComponents`、网格量化/UV 压缩、纹理档位复核。

### P1-12 瞄准镜在「瞄准丢失」早退路径不关闭，残留额外 RT 渲染【证实】
- [VRPlayerController.Hands.cs#L51-L64](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Hands.cs#L51-L64)：`TryGetRightAim` 失败时非编辑器分支直接 return，跳过 L74 的 `SetScopeActive(false)`；只有成功路径才设置开关。
- 后果：Kar98k 开镜后手柄追踪抖动/丢失，scope Camera（256² RT）持续每帧渲染、目镜停留旧画面，直到恢复瞄准或切枪。
- 最小修法：两个早退分支 return 前幂等调用 `_weaponVisuals?.SetScopeActive(false)`。

---

## P2｜交互 / 健壮性 / GC / 表现打磨

- [ ] **P2-1 握把特征未知会让整只手本帧输入失效**【耦合证实，触发需真机】[Input.cs#L57-L84](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L57-L84)：`gripValid=false` 时 `Invalidate()` 后直接 return，扳机/A/B/摇杆都不更新。建议只对「手雷握把」fail-closed，primary/trigger/secondary 仍正常采样。
- [ ] **P2-2 PICO 4 Ultra profile 路径/匹配串存疑**【需真机】[Pico4UltraInteractionProfile.cs#L31-L42](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Pico4UltraInteractionProfile.cs#L31-L42)：`/interaction_profiles/bytedance/pico4s_controller` 未见公开文档佐证，产品匹配正则 `Shanghai PICO Touch.*` 与真机产品名不符；官方要求 PICO 4 Ultra 用「PICO4 Ultra Touch Controller Profile」。当前同时启用 pico4 与 Oculus Touch 兜底，很可能靠兜底工作。建议真机 logcat 核对设备名/按键/`pointer` 姿态，或直接接官方 PICO Unity OpenXR SDK 的 Ultra profile。
- [ ] **P2-3 右摇杆切枪会中断按住中的自动射击**【证实】[Input.cs#L388-L398](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L388-L398)：调 `_rightInput.Invalidate()` 后需松扳机重新 arm。建议只清 `TriggerPressed` 边沿，不整手复位。
- [ ] **P2-4 握把阈值在未提交改动中放宽**【需真机】[Input.cs#L62-L66](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Input.cs#L62-L66)：0.65/0.45 → 0.48/0.28，轻压易误取雷，半按静置可能影响中性重臂。真机调参。
- [ ] **P2-5 手部姿态每帧双算**【证实】`UpdateHandheldPose` 同时挂 `LateUpdate` 与 `onBeforeRender`，双手 Slerp 每帧推进两次（[VRPlayerController.cs#L242](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L242)、[#L399](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L399)、[Hands.cs#L108-L118](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Hands.cs#L108-L118)）。建议只保留一处或按帧缓存结果。
- [ ] **P2-6 玩家爆炸无自伤（疑似刻意设计，需产品确认）**【证实】[Projectiles.cs#L263-L297](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Projectiles.cs#L263-L297)：仅 `hostile` 伤玩家，贴脸雷/火箭/油桶无损。若要战术真实可加轻度自伤与友伤开关。
- [ ] **P2-7 投射物池 16 / 油桶连锁 8 槽，满时静默吞事件**【证实】[Projectiles.cs#L19-L24](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Projectiles.cs#L19-L24)、[#L300-L318](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.Projectiles.cs#L300-L318)。敌方投掷满池被丢、连锁第 9 桶爆炸被吞。建议扩容或满池时降级为即时命中/队列。
- [ ] **P2-8 GC / 每帧查找**【证实】：特效每帧 `Camera.main`（[ShanghaiCombatEffects.cs#L508-L510](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs#L508-L510)，缓存 HeadCamera）；命中重复 `GetComponent<Renderer>()` 且未用已存字段（[#L827](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs#L827) 等）；HUD 每 0.1s `CreateCheckpoint()` 分配 + 作弊面板 `string[6]`（[ShanghaiVRHud.cs#L823](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs#L823)、[#L757](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs#L757)）。
- [ ] **P2-9 弹壳落点固定启发式，台阶/蹲姿会穿地或悬空**【证实】[ShanghaiCombatEffects.cs#L700](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs#L700)：`FloorY = Max(0.015, origin.y - 1.32)`，改为发射点向下射线求地面。
- [ ] **P2-10 瞄准镜 cullingMask 排除 layer2，但手部克隆层级未全部强制**【需真机】[ShanghaiWeaponVisuals.cs#L247](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs#L247)、手部克隆 [#L106-L110](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs#L106-L110)。若源手在 layer0，镜内下缘可能拍到自己的手；建议手部克隆递归置 layer2 后真机看镜内画面。
- [ ] **P2-11 AI 无寻路、直线移动会穿道具、掩体为硬编码点**【证实】全工程无 NavMesh；移动为直线 MoveTowards（[GameSimulation.cs#L1002-L1010](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L1002-L1010)），3 个掩体点固定（[#L839-L851](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L839-L851)），玩家仿真位置固定在路线 Z。表现为「跑向空气蹲下/穿模」。中期接 NavMesh 或锚点掩体 + 简单包抄。
- [ ] **P2-12 文案/统计小错**【证实】：手雷解锁提示「第 3 关」实际第 2 关 4 段即发（[GameSimulation.cs#L451](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L451)）；右手投手雷不计 `GrenadeThrows`（[#L569](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L569) vs [#L496](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L496)）；Combo 只累计不乘分、无 UI（[#L606-L609](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L606-L609)）；`WeaponSpec.UnlockStage` 与 `Stage()` 的 count 形参是死值；菜单「6 把」与实际 7 武器口径不一。
- [ ] **P2-13 Shader 预热缺失**【证实】无 ShaderVariantCollection、`m_PreloadedShaders:[]`，建筑 shader 多组 multi_compile，首次遇敌/阴影可能卡顿；建议建 SVC 或进关预热。
- [ ] **P2-14 AdaptivePerformance 空设**：PicoURP `m_UseAdaptivePerformance:1` 但 manifest 无 Adaptive Performance 包；要么加包要么关掉，避免无效配置。

---

## P3｜内容深度 / 产品化 / 舒适度（对标商业 VR FPS）

- [ ] **P3-1 自由度与舒适度选项几乎缺失**：仅持久化准星大小/显隐（[ShanghaiVRPreferences.cs#L19-L21](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/ShanghaiVRPreferences.cs#L19-L21)）。缺移动方式（瞬移/平滑/闪避）、转向（平滑/分段）、难度、音量、字幕、左右手、色盲。建议先做设置面板与本地持久化，再补可选平滑移动。
- [ ] **P3-2 空间感偏「轨道/正面」**：玩家固定阵地、站点间切换，敌人只从正前方 z-16~-35 刷新（[GameSimulation.cs#L1199-L1205](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L1199-L1205)），无背后/侧翼威胁。建议增加侧翼/后方进入与阵地内小幅走位（不必改成完全自由 FPS，兼顾晕动与原作节奏）。
- [ ] **P3-3 音频全合成，是「声音沙哑」根因**：[ShanghaiStoryAudio.cs#L6](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiStoryAudio.cs#L6) 明确无语音/采样音乐，18 个战斗音由 numpy 合成（[generate_combat_sfx.py](file:///Users/bytedance/hub/shanghai-vr/art-source/scripts/generate_combat_sfx.py)）。建议关键枪声/爆炸换真实或高质量采样，加音量/音质档位与空间混音。
- [ ] **P3-4 战役模板化、独特遭遇偏少**：16 关/64 站数据真实 authored，但共用同一走廊与 3 掩体，2676 个敌人条目靠角色模板取模复制，同屏 ≤8；独特体验主要是约 16 组 Boss cue。建议为关键关做专属布置/机制。
- [ ] **P3-5 收影相机无闭环**：仅右摇杆隐藏开关，拍照只把普通敌变计数 +120 分（[GameSimulation.cs#L541-L553](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/Core/GameSimulation.cs#L541-L553)），无相册/底片/收集/结局影响。
- [ ] **P3-6 载具/Boss 半接入**：卡车/摩托/炮艇多为定时过场道具（[ShanghaiRouteEncounter.cs#L105-L123](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiRouteEncounter.cs#L105-L123)），坦克/装甲车是单血条敌人；Boss 机制（假死/分身/破绽窗/决斗慢镜）真实但模型复用军官/武士。
- [ ] **P3-7 元系统与多语言缺失**：无成就/星级/升级/排行榜/多结局；仅简体中文硬编码、无 i18n、无字幕（无语音）。[docs/STORY_SCRIPT.md](file:///Users/bytedance/hub/shanghai-vr/docs/STORY_SCRIPT.md) 仍是旧 3 关网页原型剧本（藤原/陈默），与现 16 关华成龙冲突，应标注废弃。
- [ ] **P3-8 新手引导弱**：仅菜单按键表与 contextual toast，无结构化教学关/首次操作引导。

---

## 工程 / 仓库 / CI 卫生

- [ ] **E-1 无真正单元测试框架**：全仓无 `[Test]/[UnityTest]`/test asmdef；高质量真断言在 [ShanghaiVRSimulationChecks.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRSimulationChecks.cs) 但只能 Unity `-executeMethod` 手动跑。建议建 EditMode test asmdef 引用 Core+TestFramework，把核心断言包成 `[Test]` 进 CI。
- [ ] **E-2 超大 God Class**：BuilderMenu.Architecture 2178 行、EnemyVisuals 1659、WeaponVisuals 1420、Hud 1308、GameSimulation 1255（数据+规则+AI+存档）。partial 拆分方向正确但仍是同一静态状态类。建议按街区拆构建器、HUD 分组件、抽共享材质库（EnemyVisuals/WeaponVisuals/CombatGeometry 各有一套材质构造）。属架构债，不要求一次性重写。
- [ ] **E-3 assets/ 与 Unity 内 128 对同字节重复资源（约 171MB）**：脚本双写并 assert 相等，易漂移。建议明确单一源 + 导入产物，或用脚本同步校验。
- [ ] **E-4 误跟踪/过期文件**：`art-source/scripts/__pycache__/*.pyc` 被跟踪（.gitignore 对已跟踪无效）；`art/review/playthrough.mp4` 与约 13MB 评审 PNG、screenshots 占仓库体积；tracked 约 489MB、.git 约 321MB。建议移出跟踪（必要时 LFS）。
- [ ] **E-5 过时/失实文档**：[art/review/performance.md](file:///Users/bytedance/hub/shanghai-vr/art/review/performance.md) 通篇是旧 Three.js/WebGL（SwiftShader/IWER/`?emulator=1`/385 DC），与 Unity 版无关，需删除或显著标注「历史 Web 版」；LICENSES 引用的 `vendor/Three.js` 已不存在；`import_external_chars.py` 依赖的 `cc0_human_builder.py` 全仓缺失，干净检出无法重跑导入。
- [ ] **E-6 冗余/可优化包与构建设置**：`com.unity.xr.interaction.toolkit 3.0.7` 运行时代码零引用可移除（注意 `legacyinputhelpers` 是 OpenXR/xr.management 的传递依赖，**不要删**）；可开 `AndroidMinifyRelease`(R8)；交付目录勿带 `*_BurstDebugInformation_DoNotShip`。
- [ ] **E-7 Editor 裸相对路径未锚定 `Application.dataPath`**【证实，CI 冷构建未验证】：[ShanghaiVRBuilderMenu.cs#L300](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L300)、[Materials.cs#L31](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.Materials.cs#L31)、[Static.cs#L102](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRReleaseChecks.Static.cs#L102) 等。Unity batchmode 通常以 projectPath 为 CWD 故本地可行，但 game-ci 容器未被真实验证过；统一改为 dataPath 锚定更稳。
- [ ] **E-8 校验盲区**：现有 Static/Simulation/PlayMode/Graphics 断言扎实（真抛异常、像素差分），但不覆盖音频、真机 OpenXR/帧时间、APK 体积预算（现 280MB）。建议加 APK 体积阈值与真机 Profiler 基线记录。
- [ ] **E-9 next.sh 可移植性/健壮性**：硬编码 `/Users/bytedance` 与 Unity 版本路径、macOS `stat -f`；无单步超时/trap，Ctrl-C 可能不杀 Unity 子进程。建议参数化 Unity 路径、加 trap 清理。
- [ ] **E-10 小瑕疵**：BuilderMenu.cs 与 BUILD_PICO_APK.md 仍写「15 GLB」，实际 23；2 个 `.DS_Store` 无 meta；未使用源资产（civilian_suit 为 Sketchfab Standard 非 CC、ww2_soldier_hq、player_arms_leather/suit）在包外。

---

## 需真机 / 实机证据才能定论的清单

1. PICO 4 Ultra 上真实按键/握把/摇杆映射与 `pointer` 姿态（P2-2、P2-1）——logcat 看设备 product 与 profile。
2. 90Hz 是否可请求成功、FFR 0.65 是否真正生效（P1-10）。
3. PICO Profiler 帧时间 / DrawCall / Visible Renderers / 阴影 pass / 内存（P1-9、P1-11）。
4. 瞄准镜内是否拍到自己的手（P2-10）；ASTC 实际档位与 128 天空反射的画质。
5. SafetyPaused 在真实手柄遮挡/断连下的恢复体验（P1-6）。
6. 合成音效的实际听感与音量（P3-3）。

---

## 建议修复波次（每波独立可交付、可回归）

- **Batch 1 — 确定性玩法 Bug（最小 diff，不动架构）**：P1-4（吞弹）、P1-5（A/X 取消雷）、P1-2（Boss 伤害）、P1-3（重试快照）、P1-12（scope 关闭）、P2-12（文案/统计）。
- **Batch 2 — 战斗公平与手感**：P1-1（散布/命中率）、P1-7（数值曲线/武器/补给）、P1-8（目标机制或文案）、P2-6/P2-7（自伤与池容量，按需）。
- **Batch 3 — 真机性能基线与降配**：先抓 Profiler，再做 P1-9/P1-10/P2-13/P2-8；产出真机性能数据。
- **Batch 4 — VR 交互与舒适**：P1-6、P2-1/P2-2/P2-3/P2-4/P2-5、P3-1 设置面板（难度/音量/移动转向/字幕）。
- **Batch 5 — 发布与合规**：P0-1 门控、P0-2/P0-3 许可署名、P0-4/P0-5 CI 与版本号、E-1/E-7。
- **Batch 6 — 内容与音频深化**：P3-2~P3-8、P2-11（NavMesh/锚点掩体）、P1-11（分关场景）。

## 每批验收（修复阶段执行，本轮纯 CR 未运行）

1. Unity batchmode 跑 `ShanghaiVRSimulationChecks` 与 `ShanghaiVRReleaseChecks`（Static/PlayMode；Graphics 需 GPU）。
2. `python3 scripts/test-verify-apk.py`；出包后 `python3 scripts/verify-apk.py <apk>` + apksigner/aapt 版本核对。
3. 数值/战斗改动后做多次模拟与真机复测；性能改动前后各 ≥5 次 Profiler 采样对比。
4. 涉及存档结构时验证 v2 档读写、损坏/截断/备份回退、作弊字段不入档。
5. 真机回归：开火/换弹/双手雷/切枪/开镜/暂停恢复/安全暂停/90Hz 与 FFR。

---

## 当前 WIP 状态（审计时点）

未提交：`scripts/next.sh`、`ShanghaiVRBuilderMenu.Architecture.cs`、`Core/GameSimulation.cs`、`ShanghaiVRHud.cs`、`ShanghaiWeaponVisuals.cs`、`VRPlayerController.Combat/Hands/Input/Projectiles.cs`、`VRPlayerController.cs`。
内容主要是：辅助菜单/作弊与 RetryCurrentBeat、左手雷与投射物调整、HUD 菜单重构、next.sh 八步管线。该 WIP 已被 2026-12-15 23:52 的 APK 覆盖验证过，但**尚未提交，main/CI 不含**。
