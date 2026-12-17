# Gemini ↔ 沙箱外协作执行交接单（`1.4.15 / versionCode 21`）

> **2026-12-17 用户反馈复核更正：视觉质量未通过，重新审查。** 1.4.15 的技术检查和验包通过记录保留；原整批图片视觉 PASS 与“最好可交付”的判断撤回。已确认瞄准镜面片、浪人握刀、轿车细节问题，人物地面接触待动态复查。见 [四图更正报告](VISUAL_REVIEW_CORRECTION_1_4_15.md)。
> **保留历史基线**：`1.4.14 / versionCode 20` 已验 APK（`295926799 bytes`、SHA-256 `802583de3899af45c7df1f0f561b1c40041d60f977d610e7ce9f38f39ae507ac`、Batch 5 五项 PASS、233 图 `PASS_WITH_1_EVIDENCE_GAP`、ZIP 未归档）与 `1.4.13 / versionCode 19` 归档均原样保留不动。

## 1. 协作角色与版本基线

- **代码与验收方（Gemini）**：负责设计、源码修复、测试设计、截图逐张 1:1 复核与文档更新稿。
- **外部执行方**：负责冻结校验、运行 Unity 全套回归与独立副本补拍、生成图页与执行最终 APK 构建/校验/归档。
- **已归档正式基线**：`1.4.13 / versionCode 19`
  - APK：`build-apk/releases/1.4.13/shanghai-vr-pico4u.apk`（`295926267 bytes` = `282.22 MiB`，SHA-256 `c151046f76c65aeead82d2da5483b2466a972f40e27dc5f326d9fc2e7cd37a49`）
  - 复核归档：`build-apk/review-1.4.13/`；ZIP：`build-apk/releases/1.4.13/shanghai-vr-pico4u-1.4.13.zip`
- **已验上一候选（保留未删）**：`1.4.14 / versionCode 20`
  - APK：`295926799 bytes`，SHA-256 `802583de3899af45c7df1f0f561b1c40041d60f977d610e7ce9f38f39ae507ac`
  - 验包：ARM64 / IL2CPP / OpenXR / 原 v2 签名证书通过，`799,540` 断言，Batch 5 五项 PASS，233 图复核 `PASS_WITH_1_EVIDENCE_GAP`（59 页 + 28 张 1:1 原图）；**ZIP 尚未归档**。
- **当前冻结候选**：`com.shanghaivr.pico` · **`1.4.15 / versionCode 21`**（`ProjectSettings.asset:143/172`、`ShanghaiVRBuilderMenu.cs:93-94`）；105 输入冻结，80 个 Unity 输入与独立副本一致。
- **真机状态**：**PICO 4 Ultra 未连接**；桌面验证与静态验包不代表真机双目渲染、帧率、音频、触觉或主观体验通过。

## 2. `1.4.15 / versionCode 21` 相对 `1.4.13` 累积改动清单

### A. 五批玩法反馈与可学性改善（Batch 1–5，沿自 `1.4.14`）
- **`爆头回弹 +1` 可靠可读**：提升至 `priority = 2` 且连击（`Combo >= 2`）不再省略 `+1` 文案。
- **军官指挥辨识与瓦解**：`ShanghaiEnemyVisuals.cs` 新增双面 `OfficerRallyCue` 菱形标记并在 `ApplyPose` 末尾无条件调用 `FaceOfficerRallyCue()` 面向镜头；`ShanghaiVRHud.cs` 每段最多播报一次 `敌军官指挥中 · 优先击倒或压制` 与 `敌军官指挥已瓦解 · 敌军放缓`。
- **精准打断与诚实回血**：打断警告显式提示 `+50分`（可与回弹合并）；爆炸多杀改用实加值 `LastBlastHeal`（满血 `0` 不虚报 `+5 HP`，`97 → +3 HP`，`80 → +5 HP`）。
- **结算徽章与下次目标**：结算 `_stats` 扩为 `880×78`（`fontSize = 18`），显示 `回弹 / 打断 / 多杀`、`ReplayBadges()`（`神准 / 破局 / 稳守`）及 `ReplayBadgeGoalHint()`（按 `神准 → 破局 → 稳守` 提示首个未得徽章目标；三徽章全齐留空）。纯计算，不写入 `CampaignCheckpoint Version = 2`。
- **`Controls` 战术说明与 `HeavyGun` 腕牌分离**：`Controls` `_stats` 增加第二行战术说明（不动原 6 行 `_body`）；调整 `HeavyGun` 合并弹药牌偏移，分离左手腕遮挡。
- **提示高危抢占与 0 帧防吞**：
  - `Notice(string, int, Sound?)` 返回 `bool`，被更高优先级活跃提示阻挡时返回 `false`。
  - 5 条可重试一次性提示（`敌军官指挥中`、`敌军官指挥已瓦解`、`路障引爆`、`护卫已压制`、`双手稳枪已就绪`）统一移至受击（P4）、`changedPhase`、`ObserveBoss`、危险预警（P3）**之后**，仅返回 `true` 后才置已读 / 清 pending。
  - **诚实边界**：保证**跨帧高危不丢 + 同帧高危不 0 帧被吞**；若非高危提示已显示 ≥1 帧而在后续帧被真实危险抢占，不做定时重播。

### B. 关卡差异化与场景交互联动（Batch 2–4，沿自 `1.4.14`）
- **第 2 关 Beat 1 `CarBlast` 真实爆炸源归属**：`ShanghaiRouteEncounter.cs` → `VRPlayerController.Projectiles.cs` → `GameSimulation.ApplyExplosion(..., bool carBlastSource = false)`；仅真实路障车引爆且位于 `CarBlast` 段时触发 `radius + 4f` 震慑波（0 直接命中亦生效）。
- **第 8 关 Beat 3 装甲车护卫联动**：`stage7EscortActive` 每帧重置，仅同段活跃未压制 `Grenadier`/`MachineGunner` 存在时给予 `ArmoredCar` 1.25× 射速加成；压制或击杀护卫当帧回落至 1.0×。新增 `Stage7EscortSuppressed` 属性，压制全部存活护卫时播报 `护卫已压制 · 装甲车射速放缓`。
- **第 11 关三高手 / 第 12 关生化部队 / 护送门控**：三名 `SwordMaster` 区分独立 `Interval` / `Pace`（打断硬直 `0.75s`）；生化兵爆头硬直 `0.65s` + `+0.25` 压制；`escortRate = 1.35f` 遵守原挟持者/守卫门控。
- **第 3 / 4 关取舍**：保留护送门控、军官标记与 `ObserveBoss` 假死播报，不继续纯文字堆叠。

### C. Round 23 远距军官标记修复（`1.4.15 / versionCode 21` 新增）
- **触发依据**：`round23-officer-attempt-2` 原图复核证实 `18m`（`diff=8`，投影 `4.2×4.7 px`）与 `25m`（`diff=4`，投影 `3.0×3.3 px`）辨读不足；`01` 首帧差分 `171406` 为未预热全屏污染。
- **产品修改**：`Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs`（`FaceOfficerRallyCue()`，1448–1463 行）加入有上限距离补偿 `distScale = Mathf.Clamp(dist / 8f, 1.0f, 2.2f)`，保留离头 `0.36m` 偏移、深度测试材质及 `pulse ∈ [0.80, 1.00]`。
- **版本修改（仅 2 处）**：`ProjectSettings.asset`（`1.4.15` / `21`）、`ShanghaiVRBuilderMenu.cs`（`"1.4.15"` / `21`）。
- **新增 PlayMode 断言**：`Assets/ShanghaiVR/Editor/ShanghaiVRReleaseChecks.PlayMode.cs`（5973–6058 行 `3e.` 块，保留全部历史断言），覆盖深度测试队列 `< 4000`、`6m/18m/25m` 朝向 `dot > 0.99` 与 `2.2×` 上限、`NotifyNearMiss` 真实压制隐藏且 `Head` 仍活跃、清除压制后恢复。
- **候选补拍脚本修复（仅 `/tmp`）**：`/Users/bytedance/hub/shanghai-vr/build-apk/releases/1.4.15/validation/officer-candidate/Round23OfficerCueCapture.cs` 增加预热帧丢弃、`ProjectBoundsRectPx` + `8px` ROI 差分限制、机位统一为常规站立眼高 `officerPos.y + 1.65f`。
- **静态核对**：剥离 C# 字符串与注释后代码花括号全部平衡（`ShanghaiEnemyVisuals.cs` `222/222`、`ShanghaiVRBuilderMenu.cs` `70/70`、`PlayMode.cs` `505/505`、`Round23OfficerCueCapture.cs` `78/78`）。

## 3. 验证结果表（技术检查通过；视觉质量重审；PICO 未测）

| 检查项 | `1.4.14 / 20`（历史留档） | `1.4.15 / 21`（当前候选） | 备注 |
| --- | :---: | :---: | --- |
| **Runtime / PlayMode** | **PASS**（Batch 5） | **PASS**（`runtime-release-attempt-1`） | `exit 0`；含新增 `3e.` 军官标记断言，105 输入逐阶段一致 |
| **Graphics（233 图）** | **`PASS_WITH_1_EVIDENCE_GAP`** | **技术 PASS / 视觉重审** | 程序 `exit 0` 保留；原 233 张 AI 视觉结论存在漏检，已登记瞄准镜、握刀与车辆问题，不再作为整批质量验收依据 |
| **Simulation** | **PASS**（`799,540` 断言） | **PASS**（`799,540` 断言） | `simulation-release-attempt-1`，`exit 0` |
| **Regression** | **PASS** | **PASS**（`regression-release-attempt-1`） | `exit 0`；105 输入逐阶段一致 |
| **Campaign（16/64）** | **PASS**（362 增援 / 14 补给 / 8 破坏 / 7 护送 / 21 载具） | **PASS**（`campaign-release-attempt-1`） | `exit 0`；16 关 / 64 地点 / 362 增援 / 14 补给 / 8 破坏 / 7 护送 / 21 载具 |
| **Round 23 六原图补拍** | attempt-2：`18m/25m` 辨读不足 | **PASS**（`round23-officer-attempt-3`） | `6/6` 通过，机器核验 6 哈希/遥测/105+80 身份全通过；报告见 `officer-cue-final-review.json/.md` |
| **APK 构建 / 静态验包 / v2 签名 / 归档** | **PASS**（`295926799 B`，SHA-256 `802583de…e507ac`，ZIP 未归档） | **PASS**（`releases/1.4.15`） | APK `295927355 B`、SHA-256 `55c840049bd455afd7c7e571fd62d38bc3025fd49d7a19f5168aaf8e7d47add8`；ZIP `274818339 B`、SHA-256 `03faf8d3fba3689508f8fcb88486d1f7e1d570ea7ba079f8b922782a133315af`（CRC/解压同 SHA）；v2 原证书/ARM64/IL2CPP/OpenXR；源码 105 已归档；**PICO 未测** |

## 4. 当前未完成工作与未验证边界

- **当前不能作为“最好”收口**：用户反馈已证实视觉漏检。先处理瞄准镜显示面片、握刀姿态与车辆细节，再逐项复核其余图片；当前仅保留技术回归和验包通过结论。
- **剩余必须依赖外部条件的限制（不可用自动化替代）**：
  1. **必须靠 PICO 4 Ultra 真机实测**：72/90Hz 帧率、热降频、GC 峰值、双眼深度与远距标记重影、HUD 对焦舒适度、扳机/握把/投雷触觉强度、空间混音、眩晕感，以及真人是否觉得好玩、想重玩。
  2. **需要评估专业美术 / 配音 / 动画资源**：更高品质的手部交互、动作、真人配音、材质和环境音。基本握持挂载与镜片显示问题应先检查现有实现，不能直接归为资源限制。

## 5. PICO 4 Ultra 真机试玩清单（设备连接后执行）

1. **第 1 关（4 段）**：夜街→油桶补给→楼上投弹→持刀军官节奏；核对 `爆头回弹+1`、`精准打断+50分`、双手稳枪首提示、合并牌不遮准心。
2. **第 2 关（百万黄金）**：轿车路障引爆震慑（含 0 直接命中）、`2.2×` 补偿后 `OfficerRallyCue` 双目远距可读性与压制后 `指挥已瓦解` 反馈。
3. **第 8 关（双装甲车）**：先救人再领火箭筒，验证压制投弹手/重机枪手后双装甲车压迫感是否真实下降。
4. **第 11 关（三高手）**：三名新阴流高手节奏差异与破绽打断硬直手感。
5. **第 12 关（生化双头目）**：爆头点停生化兵是否改善“打肉靶”感。
6. **第 13 关（追车）**：确认无强制转头、低晕动感与左右追兵可视性。
7. **第 16 关（决斗）**：服部/长谷川清假意求饶转决斗节奏与防误杀软锁。
8. **性能 / 舒适基线**：20 分钟连续游玩平均/1% 低帧、热量、GC 卡顿、HUD/菱形立体对焦舒适度、扳机/握把/投雷触觉反馈。

## 6. 历史里程碑索引（摘要）

- **`1.4.4 / 10`**：NavGrid 物理避障与 5 类行为回归、存档续玩回调继承、首次实机安装。
- **`1.4.5 / 11`**：输入隔离（握把丢样不影响同手按键/B/Y）与切枪保留扳机状态。
- **`1.4.6 / 12`**：方案 A 战役首页与分页菜单重构、呈现动效与安全提示分层。
- **`1.4.7 / 13`**：`Won` 确认保护、主动暂停平滑回稳、主菜单 `_menuMaterial` 近掩体防遮挡。
- **`1.4.8 / 14`**：暂停切关二次确认、失败态文案与触觉修正。
- **`1.4.9 / 15`**：长按返回首页进度指示。
- **`1.4.12 / 18`**：Round 20 六态合牌、98K 瞄准镜同帧验证、地面/高台靴底修正（`226` 图 PASS，归档 `build-apk/releases/1.4.12/`）。
- **`1.4.13 / 19`**：Round 21 第 1 关四段弧线、军官光环、精准打断、爆头回弹、爆炸多杀与 N01/N02 修复（`229` 图 PASS，归档 `build-apk/releases/1.4.13/`）。
- **`1.4.14 / 20`**：五批玩法深化与提示优先级防丢闭环（Batch 5 五项 PASS、`799,540` 断言、233 图 `PASS_WITH_1_EVIDENCE_GAP`、APK 静态验包通过，ZIP 未归档）。
