# 血战上海滩 VR：成熟 3A 对标差距分析与 `1.4.15 / versionCode 21` 验收说明

> **2026-12-17 用户反馈复核更正：视觉质量未通过，需要重新审查。** 用户指出的瞄准镜面片、浪人握刀、轿车细节存在漏检；撤回“全部图片视觉合格”和“现有条件下最好”的结论。见 [四图更正报告](VISUAL_REVIEW_CORRECTION_1_4_15.md)。
> **技术检查范围**：`1.4.15 / versionCode 21` 的五项自动化检查、`799,540` 条断言、16 关/64 地点贯通、105 输入一致性、APK 签名和 ZIP 完整性通过记录保留。六图军官补证只验证标记尺寸、朝向与隐藏/遮挡，不覆盖整张图的人物或美术质量。PICO 真机未测。
> **保留历史已验基线（原样未动）**：
> - `1.4.14 / versionCode 20`：APK `295926799 bytes`、SHA-256 `802583de3899af45c7df1f0f561b1c40041d60f977d610e7ce9f38f39ae507ac`、ARM64 / IL2CPP / OpenXR / 原 v2 签名证书通过、构建验证 `799,540` 断言、Batch 5 五项 PASS、`final-image-review` = `PASS_WITH_1_EVIDENCE_GAP`（233 图 / 59 页 + 28 张 1:1 原图）；**ZIP 尚未归档**。
> - `1.4.13 / versionCode 19`：`build-apk/releases/1.4.13/shanghai-vr-pico4u.apk`（`295926267 bytes` = `282.22 MiB`，SHA-256 `c151046f76c65aeead82d2da5483b2466a972f40e27dc5f326d9fc2e7cd37a49`）。  
> **诚实边界**：**不宣称达到 3A 水准，也不将自动化测试通过等同于真人主观“好玩”**。PICO 4 Ultra 未连接，无真人留存、满意度、人工通关时长、真机帧率或 GC 实测数据。

## 一、官方参考来源与适用边界

1. **Valve，《Half-Life: Alyx》官方 VR 介绍**：<https://www.half-life.com/zh-cn/alyx/vr> — 借鉴身体掩体探头与资源搜寻决策，不以 PCVR 性能代表移动头显。
2. **Call of Duty 官方，*Black Ops 6* Worldwide Reveal**：<https://www.callofduty.com/blog/2024/06/call-of-duty-black-ops-6-worldwide-reveal-announcement> — 借鉴战役遭遇变化与战术决策分化，不把平面射击滑铲搬进 VR。
3. **Meta / Oculus Studios，《Resident Evil 4》Quest 2 发布介绍**：<https://www.meta.com/blog/quest/whatre-ya-buyin-resident-evil-4-releases-on-oculus-quest-2-today/> — 借鉴身体装备位与舒适选项理念，不混同 PSVR2 或以 Quest 2 帧率代表本项目。
4. **Meta Horizon OS Developers — Locomotion Best Practices & Comfort and Usability**：<https://developers.meta.com/vr/design/locomotion-best-practices/>、<https://developers.meta.com/vr/design/locomotion-comfort-usability/> — 约束零强制转头、零头晃与低前庭冲突底线。

## 二、九大维度现状（`1.4.15 / versionCode 21` 冻结源码）

| 维度 | `1.4.15` 实际状态 | 剩余边界 / 外部限制 |
| --- | --- | --- |
| **1. 战斗决策** | 五批改善已落地：军官光环与压制瓦解、高危预警精准打断 `+50分`、爆头回弹 `+1`、爆炸多杀实加回血 `LastBlastHeal`、第 2 关真实 `CarBlast` 震慑、第 8 关护卫联动降速 | 策略是否真正让人“想玩、好玩”，必须靠真人试玩验证 |
| **2. 敌人战术与预警** | `OfficerSignal` 扩至 `{1,4,9,13}`；`OfficerRallyCue` 新增有上限 `2.2×` 距离补偿（`8m` 内 `1.0×`，`8m~17.6m` 线性放大，保留 `0.36m` 离头与深度测试）；第 8 关 Beat 3 护卫压制/击杀当帧回落 1.0×；第 11 关三高手差异节奏；第 12 关生化兵爆头硬直 | `attempt-3` 六原图已证实 `18m/25m` 可辨读且压制/遮挡有效（桌面单目 FOV 70°）；双目立体角尺寸与更深跨兵种协同待真机实测 |
| **3. 遭遇节奏与目标** | 第 1 关 4 段弧线清晰；第 3 关护送门控 + 军官标记、第 4 关 `Kameda` 假死与 `ObserveBoss` 状态播报已就位 | 零新资产前提下，第 3/4 关纯文字打磨边际收益已耗尽，主动停止 |
| **4. 武器手感与反馈** | 分武器触觉、爆头叮声、打断脉冲、双手稳枪首提示（延迟补发不抢占高危）与 `【稳瞄】` 持久标签、`HeavyGun` 腕牌分离 | 真机触觉强度、空间混音与后坐节奏感必须上头显实测校准 |
| **5. 奖励与重玩动机** | 结算显示 `回弹 / 打断 / 多杀`、`ReplayBadges()`（`神准 / 破局 / 稳守`）与 `ReplayBadgeGoalHint()` 首个未得徽章目标（不改存档 `v2`） | 待真人验证徽章与高分是否真能激发重玩 |
| **6. VR 交互与舒适度** | 零强制头晃、双手稳瞄、左手独立雷、舒适暖墨黑转场、高危优先（跨帧不丢 + 同帧不 0 帧被吞） | 缺身体装备位与物理弹匣手动拔插装填（需专业交互动画与骨骼资产） |
| **7. 叙事演出** | 状态驱动文字卡、军官/Boss/阶段程序音效与 `ObserveBoss` 提醒 | 缺真人中文配音、情绪表演与动态 NPC 过场演出（需外部配音/表演资源） |
| **8. 美术/动画/音频** | 军官标记专项补证有效；用户反馈已证实握刀姿态、瞄准镜面片和车辆细节漏检 | 先检查现有骨骼、握持挂载、显示面片与模型材质，不能一概用“缺专业资源”关闭问题；更高品质的动作、配音和美术资源另行评估 |
| **9. 性能与真机验证** | 桌面 `SinglePassInstanced` / 4x MSAA / SRP Batcher | **PICO 4 Ultra 未连接**：真机 72/90Hz、热降频、GC 峰值、双眼深度重影、眩晕度待实测 |

## 三、`1.4.14 → 1.4.15` 关键改动与取舍（含五批累积改善）

1. **五批玩法与提示优先级闭环（沿自 `1.4.14`）**：
   - `Notice(string, int, Sound?)` 返回 `bool`；5 条可重试一次性提示（军官指挥、指挥瓦解、`CarBlast`、第 8 关护卫压制、双手稳枪）统一置于受击（P4）、`changedPhase`、`ObserveBoss`、危险预警（P3）**之后**，仅返回 `true` 才置已读 / 清 pending。
   - **诚实边界**：保证**跨帧高危不丢 + 同帧高危不 0 帧被吞**；若非高危提示已显示 ≥1 帧后在后续帧被危险抢占，**不做定时重播**（避免闪回干扰战斗）。
   - 第 2 关 `CarBlast` 严格绑定真实路障车引爆源（0 直接命中亦触发 `radius + 4f` 震慑）；第 8 关 Beat 3 `ArmoredCar` 仅在同段活跃未压制护卫存在时加速至 1.25×，压制/击杀当帧回落 1.0×；`LastBlastHeal` 如实反映实加回血。
   - 结算保留 `回弹 / 打断 / 多杀`、`ReplayBadges()` 与 `ReplayBadgeGoalHint()`（纯计算，兼容存档 `v2`）。
2. **Round 23 远距军官标记修复（`1.4.15 / versionCode 21` 新增）**：
   - **起因**：`round23-officer-attempt-2` 六张真实街景原图复核显示，`6m` 正面与 `45°` 斜角清晰，但 `18m` 仅 `2×4 px`（投影 `4.2×4.7 px`）、`25m` 仅 `2×2 px`（投影 `3.0×3.3 px`），难以在背景与路障中快速辨识；`01` 首帧差分 `171406` 受未预热全屏渲染污染。
   - **最小产品修复**：`ShanghaiEnemyVisuals.FaceOfficerRallyCue()` 增加有上限距离补偿 `distScale = Mathf.Clamp(dist / 8f, 1.0f, 2.2f)`，保留离头 `0.36m` 偏移、深度测试材质（队列 `< 4000`，不透墙）与原呼吸区间 `pulse ∈ [0.80, 1.00]`（`6m` 为 `1.00×`、`18m`/`25m` 触达 `2.20×`）。
   - **新增 PlayMode 断言**：`ShanghaiVRReleaseChecks.PlayMode.cs`（`3e.` 块，保留全部历史断言）验证真实 Beat 1 军官标记深度测试队列、`6m/18m/25m` 朝向 `dot > 0.99`、`2.2×` 缩放上限、`NotifyNearMiss` 真实压制隐藏且 `Head` 仍活跃，以及清除压制后恢复。
   - **候选采集修正（仅 `/tmp`）**：`Round23OfficerCueCapture.cs` 增加预热帧丢弃、投影 ROI + `8px` margin 差分限制，并将 6 机位统一为常规站立眼高 `officerPos.y + 1.65f`。

## 四、当前质量状态与改进缺口

**结论：当前视觉质量未通过，不能称为“最好”或已到极限。** 瞄准镜矩形画面超出镜片、浪人握刀姿态不自然、轿车外形与材质粗糙已经有截图证据。人物地面接触还需动态复查。先修正这些问题，再重新逐项验收；原“233/233 PASS”不能作为当前视觉质量结论。

具体边界拆分为两类：
- **必须靠 PICO 4 Ultra 头显实测才能判定或继续优化的项**：
  1. 双目立体视下的 `OfficerRallyCue` 远近融合与重影、HUD/准心对焦舒适度；
  2. 真实 20 分钟连续游玩的 72/90Hz 帧率稳定性、热降频、GC 尖峰与加载耗时；
  3. 扳机/握把/投雷/受击触觉强度、空间音频定位与混音平衡；
  4. 追车段眩晕感、身体遮挡/探头自然度、以及最重要的**真人是否觉得好玩、哪一段想重玩**。
- **需要进一步评估专业美术 / 配音 / 动画资源的项**：
  1. **专业动画与手部交互**：逐指手部骨骼、物理弹匣拔插/拉栓换弹、蹲姿膝部外展与浪人张掌等动作精修；
  2. **专业配音与表演**：真人中文配音、敌军呼喊与情绪反馈、动态 NPC 过场演出；
  3. **专业美术与音频资产**：更高精度 PBR 贴图与建筑/载具细节、真实实录枪声/爆炸/环境多层音景。

## 五、`1.4.15 / versionCode 21` 验证记录（技术检查通过；视觉质量重新审查）

| 检查项 | 目录 / 证据 | 结果 | 关键指标 / 备注 |
| --- | --- | :---: | --- |
| **Runtime / PlayMode** | `runtime-release-attempt-1` | **PASS** | `exit 0`；含新增 `3e.` 军官标记断言及全部历史断言，105 输入逐阶段一致 |
| **Graphics（233 图）** | `graphics-release-attempt-1` / `final-image-review.json` | **技术 PASS / 视觉重审** | 程序 `exit 0` 保留；原 AI 视觉报告存在漏检，不能据此判定整批图片合格。已登记瞄准镜、握刀和车辆问题，见四图更正报告 |
| **Simulation** | `simulation-release-attempt-1` | **PASS** | `exit 0`；`799,540` 断言通过 |
| **Regression** | `regression-release-attempt-1` | **PASS** | `exit 0`；105 输入逐阶段一致 |
| **Campaign（16 关 64 地点）** | `campaign-release-attempt-1` | **PASS** | `exit 0`；16 关 / 64 地点 / 362 增援 / 14 补给 / 8 破坏 / 7 护送 / 21 载具 |
| **Round 23 六原图补拍（attempt-3）** | `round23-officer-attempt-3/` / `officer-cue-final-review.json` | **PASS** | `6/6` 通过（桌面 1280×720 单目 FOV 70°）：`01` 首帧污染消除 `diff=64`、`02` 45° `diff=64`、`03` 18m `diff=32`、`04` 25m `diff=16`、`05` 压制 `0.4699` 隐藏 `diff=0`、`06` `WallBlocker` `5.07m` 遮挡 `diff=0`；机器核验 6 哈希/遥测/105+80 身份全通过 |
| **APK 构建 / 静态验包 / v2 签名 / 归档** | `/Users/bytedance/hub/shanghai-vr/build-apk/releases/1.4.15`（复核：`build-apk/review-1.4.15`） | **PASS** | APK `295927355 bytes`、SHA-256 `55c840049bd455afd7c7e571fd62d38bc3025fd49d7a19f5168aaf8e7d47add8`；ARM64/IL2CPP/OpenXR/v2 原证书（`fcdef862…be48510`）；build 仿真 `799,540`；ZIP `274818339 bytes`、SHA-256 `03faf8d3fba3689508f8fcb88486d1f7e1d570ea7ba079f8b922782a133315af`（CRC 与解压同 SHA 通过）；源码 105 已归档；**PICO 4 Ultra 未测** |

> **历史保留**：`1.4.14 / versionCode 20` 已验 APK（`295926799 bytes`，SHA-256 `802583de3899af45c7df1f0f561b1c40041d60f977d610e7ce9f38f39ae507ac`，ARM64/IL2CPP/OpenXR/原 v2 证书通过，`799,540` 断言，Batch 5 五项 PASS，233 图 `PASS_WITH_1_EVIDENCE_GAP`，ZIP 未归档）继续原样留档。

## 六、连接 PICO 4 Ultra 后的真机玩法验收清单

| 重点关卡 / 项目 | 真人手操验收问题（不预设固定时长） |
| --- | --- |
| **第 1 关（4 段）** | `爆头回弹+1`、`精准打断+50分`、双手稳枪首提示是否容易注意到？哪一段最想再打一遍？ |
| **第 2 关（百万黄金）** | 轿车路障引爆震慑与 `2.2×` 补偿后的 `OfficerRallyCue` 头顶菱形在双目立体视下是否清晰、远距不重影？ |
| **第 8 关（双装甲车）** | 先救负责人再领火箭筒，压制投弹手/重机枪手后双装甲车压迫感变化是否可感知？ |
| **第 11 关（三高手）** | 三名新阴流高手节奏差异与破绽打断硬直手感如何？ |
| **第 12 关（生化双头目）** | 爆头点停生化兵是否明显改善“打肉靶”枯燥感？ |
| **第 13 关（追车）** | 有无强制转头、眩晕感或左右追兵盲区？ |
| **第 16 关（决斗）** | 服部与长谷川清假意求饶转决斗节奏是否清晰、无提前误杀软锁？ |
| **性能与触觉基线** | 20 分钟连续游玩的平均/1% 低帧、热量、GC 卡顿、HUD 对焦舒适度与扳机/握把/投雷触觉。 |
