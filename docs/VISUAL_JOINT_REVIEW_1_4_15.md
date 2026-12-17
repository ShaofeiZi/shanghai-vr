# 1.4.15 双方独立视觉复核与对照

2026-12-17 · 1.4.15 / build 21

**双方共同结论：视觉验收未通过，状态保持 REOPENED。此前“已经最好”“全部图片视觉 PASS”的结论继续撤回。**

P0：本轮静态证据没有确证核心不可用或致命故障。P1：镜片超界、握刀不成立、下蹲变形、重要文字/状态牌遮挡、近眼高亮红条、车辆穿模、前臂黑色截面及忍者 T 形张臂，需要优先修正。P2：车辆、电车、武器、室内、水面、灯具与残骸美术，以及指标文案仍有差距。连续动画、操作时序和 PICO 体验另列待验证。

本轮完成审查及两轮对照，未修复这些问题、未出新包、未做真机验证。既有自动化回归、APK 签名和 ZIP 完整性记录保留，其结论范围仍限于原来的功能与包检查。

## 实际覆盖与独立性

| 审查者 | 独立阶段 | 对照阶段 | 最终亲自查看的唯一原图 |
|---|---|---|---|
| 主线程 | 在读取 Gemini 发现之前打开 84 张原图，冻结逐图意见及 14 组问题 | 复看 35 张，其中 24 张为新增覆盖 | **108 张** |
| Gemini | 新会话逐张审查 239 张 1280×720 原图，并查看 U1–U4 用户裁图及关联原图 | 对照 M01–M14，再回应主线程 A01–A12 的补充证据；重点重看坦克、两种枪、暂停稳定帧、电车 | **239 张** |

主线程没有独立逐张看完 239 张。双方并非各自完整看过全部图片。

Gemini 声明独立阶段未读主线程意见、旧 PASS 报告或历史评语，先完成逐图判断，再只读核对少量源码。主线程冻结文件 SHA-256 为 `c755339ab7a6bc7b667a85e55ff13d99cca482b2acb648b3a950bf502d24f4e4`。

机器核对了 Gemini 的 239 条唯一记录：编号、文件名、路径、哈希均与输入原图匹配，`opened_original=true` 共 239 条，没有漏图或重复。239 张原图也与图册来源及页码逐项匹配。**这些检查证明记录身份和完整性，不能替代视觉判断。**

第一轮 M01–M14 对照结果为 4 项 agree、7 项 partial、2 项 needs_runtime、1 项 disagree；最后一轮 A01–A12 为 2 项 agree、8 项 partial、2 项 needs_runtime。partial 包含对缺陷范围、原因或分级的不同意见，不能解读为“没有问题”。

## 四张用户截图

| 用户图 | 双方复核结果 | 对应原图与完整图册页 |
|---|---|---|
| U1 人物 | 持械姿态不自然；同框还有握刀问题。持续悬空没有得到静帧证明 | [S236，5 页][S236] |
| U2 开镜 | 方形显示面片超出圆形目镜，确认 P1 | [S084，19 页][S084] |
| U3 挥刀 | 手指与刀柄没有形成可信握持，确认 P1；连续挥砍另验 | [S065，20 页][S065] |
| U4 轿车 | 模型材质不足为 P2；**关联全图还有木柱贯车顶、木箱嵌车体，确认 P1** | [S126，24 页][S126] |

主线程此前对 U4 仅记录了美术粗糙，漏掉同一原图中的柱/箱穿模；此次根据 Gemini 发现重新打开原图，确认并补记。

## 14 组原始意见的对照

下表的 Gemini 原级别来自对应独立问题组；一个组可能合并几种缺陷。收敛时按具体缺陷拆分，保留原记录。

| 编号／主题 | 主线程原级别 | Gemini 独立组原级别 | 对照后可采用的结论与验收要求 | 代表证据 |
|---|---|---|---|---|
| M01 镜片超界 | P1 | P0 | 共识 P1。正常 ADS、左右偏视下画面须限制在目镜边界，准心和放大正常；双目效果另验 | [S084，19 页][S084] |
| M02 握刀 | P1 | P0 | 共识 P1。核对手部骨骼、刀柄挂点与姿态，覆盖接近、蓄势、挥砍、恢复；保留原作浪人角色 | [S065，20 页][S065] |
| M03 下蹲与裤部浅色面 | P1 | P0 | 共识 P1。站、蹲、恢复六姿态须无过度外张或异常浅色三角面；蒙皮、材质、自穿插成因待定位 | [S070，164 页][S070] |
| M04 持械僵硬 | P2 | P0 综合组 | 纯僵硬维度 P2；同框握刀问题按 M02/P1。用连续帧区分抬脚与持续悬空 | [S236，5 页][S236] |
| M05 轿车 | P2 | P0 | 分拆：美术 P2；新增确认柱/箱穿车为 P1。检查所有同款车辆锚点，再拍近景及交战距离 | [S126，24 页][S126] |
| M06 剧情/HUD 遮挡 | P2 | P1 | 重要剧情正文、右侧小状态牌被枪遮挡，按 P1 修正；近侧弹药牌仍可读，不能泛化为全部 HUD 失效。正常持握及抬手时验证完整手/枪体积避让 | [S132，214 页][S132]、[S222，151 页][S222] |
| M07 摩托穿箱 | P2 | P0 | 对照升为 P1。车体与木箱相交明确；滑停速度、停住时间及避障全过程需连续录像 | [S078，172 页][S078] |
| M08 高台双兵穿插 | P2 | P0 单图记录 | 共识 P2。躯干/武器相互穿插明确；核验自然重定位后的间距及站蹲过程 | [S074，168 页][S074] |
| M09 近眼红条 | P1 | P0 | 共识 P1。截图可见大面积高亮竖条；检查近眼线段裁剪并保留有效威胁方向提示。持续时间、双目舒适度未测 | [S089，128 页][S089] |
| M10 电车、窗户、室内 | P2 | P0/P1 综合组 | 美术差距 P2。电车“木拒马穿模”定性已撤回，结构归属和是否相交待核对 | [S142，117 页][S142] |
| M11 战术提示补证 | P2 补证项 | P0/P1 综合组 | 提示触发、可读性与消退仍待正常实战机位补证；蓝天灰板不能证明场景卸载或逻辑失效。图中明确遮挡单独记录 | [S110，9 页][S110] |
| M12 远端亮色边界 | 待复查 | P1 | 补看正常街景后共同确认亮带可见、需修正。**主 P2／Gemini P1 分歧保留**；具体几何成因及修法待定位 | [S235，4 页][S235]、[S160，40 页][S160] |
| M13 车轮离地疑点 | 待复查 | P0/P1 综合组 | 几何持续离地仍待模型原点、路面高度和连续帧核对；接触阴影质量为 P2 优化 | [S190，70 页][S190] |
| M14 武器、爆炸美术 | P2 | P0/P1 综合组 | 武器与爆炸简化为 P2；遮挡归 M06，星形火光另列新增主题。完整爆炸不能只看单帧 | [S025，107 页][S025]、[S224，152 页][S224] |

## Gemini 新增主题与主线程复核

以下是 9 个补充对照主题，包含同类问题扩展与待证实项，不代表另有 9 个已经确证的独立逻辑故障。

| 主题 | 双方最后一轮对齐结果 | 证据及验收 |
|---|---|---|
| G01 前臂截面、双手与贴墙 | **前臂黑色截面共识 P1**。自由左手不能证明双手输入故障，握持方案另验。贴墙露蓝天部分保留为 Gemini 独立意见，主线程本轮未完整补看相关图片 | [S220，149 页][S220]、[S221，150 页][S221]；正常视野消除截面，真机验证双手及贴掩体 |
| G02 星形枪口火光 | 五角黄星可见，双方均要求改善写实火光；**主 P2／Gemini P1 分歧保留** | [S233，156 页][S233]；复验完整连续射击和强光观感 |
| G03 忍者 T 形张臂 | **共识 P1 静态姿态缺陷**；“动画剪辑缺失”未证实。保留原作忍者/浪人角色，服装写实度另作设计项 | [S207，87 页][S207]、[S208，88 页][S208]；出场、待机、攻击连续验证 |
| G04 计数与暂停 | `已完成任务清除 0/2676` 口径含糊，共识 P2。**暂停稳定帧可读**；首帧透明度不能证明持续故障 | [S046，202 页][S046]、[S232，241 页][S232]；澄清指标，录像核验淡入 |
| G05 HUD 范围扩展 | 并入 M06。共同确认右侧小状态牌遮挡；Gemini 撤回“全部 HUD 不可读”及 S222/S224“简报压住手雷牌”的泛化 | [S222，151 页][S222]、[S224，152 页][S224]；八种武器正常视点动态复查 |
| G06 载具死亡、人物与目标时序 | **整组待补证**。S085 坦克仍在；其他前后帧不能证明整个爆炸过程无残骸/烟。人质身份、性别文案及关15-4坦克刷出未核清 | [S085，174 页][S085]、[S148，28 页][S148]、[S205，85 页][S205]；核对实体配置，录完整过程 |
| G07 红光黑箱残骸 | 简化黑箱与偏饱和红光可见，双方均要求改善；**主 P2／Gemini P1 分歧保留**，火焰动态未测 | [S125，108 页][S125]；优化残骸形状、光色并运行复查 |
| G08 水面、室内、高台、弧线等 | 材质层次、交战高台支撑、山墙边界为 P2 改进。高台“雨棚”命名已撤回；弧线挂点故障、动态 Z-fighting/闪烁未证实 | [S017，100 页][S017]、[S168，48 页][S168]、[S192，72 页][S192]、[S040，123 页][S040] |
| G09 军官多视角与压制 | 斜视图未见标记、压制图人物仍站立、墙面红十字可见，**原因及连续行为待验证**。不把红点直接当军官标记穿墙，不要求删除识别标记 | [S235，4 页][S235]、[S238，7 页][S238]、[S239，8 页][S239]；录正面、斜视、压制及遮挡全过程 |

## 双方已纠正的审查记录

1. 主线程补记 S126/S011 车辆穿柱、穿箱；M05 美术不足不能覆盖这项几何缺陷。
2. Gemini 撤回 S085“坦克凭空消失”；原图坦克清晰可见。载具死亡反馈转为全过程补证。
3. Gemini 撤回 S222/S224“全部 HUD 不可读、简报压住手雷牌”；两图近侧弹药牌及手雷牌可读，右侧小状态牌被遮挡。
4. Gemini 撤回 S232“暂停持续不可读、关键按钮遮挡”；稳定帧文字和按钮可读，淡入另验。
5. Gemini 撤回 S142“木拒马穿电车”的定性，并将 S168/S169“雨棚”更正为交战高台；相交与支撑原因按实际场景核对。
6. Gemini 原独立组将 8 项列 P0，使用了“视觉成品发布红线”口径。对照后统一 P0 为核心阻断/已证实致命故障，按具体事实修订为 P1、P2或待复查；原文件保持不变。
7. 独立总报告的 `user_examples_opened=0`、空 `user_examples` 与四图专报不一致。Gemini 解释为导出脚本误读 `user_examples`，专报实际字段为 `items`；四图专报确有 4 条记录、8 个已打开路径，最终对照表补齐了与原图的哈希映射。原始总报告保留，不以空字段判定未看四图。
8. Gemini 第一轮 M03 对照将 S082 文件名误写为 `r20-scope-aim.png`，准确名称为 `r20-scope-camera-zoom.png`。239 条正式逐图记录中的文件名及哈希正确，本报告使用核对后的输入索引。

## 源码佐证与下一次验收

主线程核对的 8 个相关源码文件与 1.4.15 源码归档哈希一致。源码只用于佐证和确定排查位置，没有执行修复或运行验证。

| 问题 | 已读源码 | 佐证范围 |
|---|---|---|
| 镜片超界 | [ShanghaiWeaponVisuals.cs:231–309](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs#L231-L309) | 原镜面 0.030m，ADS 放大至 0.095m；需检查边界、遮罩与位置 |
| 握刀／下蹲 | [ShanghaiEnemyVisuals.cs:928–947](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs#L928-L947)、[1585–1676](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs#L1585-L1676) | 挂载与程序姿态分支；不足以直接确定指骨能力或浅色面根因 |
| 摩托穿箱 | [ShanghaiRouteEncounter.cs:292–363](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiRouteEncounter.cs#L292-L363) | 骑行/滑行直接推进位置，两段分支未见障碍扫掠 |
| 近眼红条 | [ShanghaiCombatEffects.cs:486–499](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs#L486-L499) | Warning 传入整条路径，未在该方法裁剪近眼线段 |
| 剧情卡避让 | [ShanghaiVRHud.cs:748–760](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs#L748-L760) | 仅判断瞄准方向与卡片关系，未覆盖完整手/枪体积 |
| 高台重定位 | [ShanghaiVRReleaseChecks.Graphics.cs:3906–3951](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRReleaseChecks.Graphics.cs#L3906-L3951) | 取景等待自然重定位，没有直接改角色 Pos/Destination |
| 车辆／电车结构 | [Architecture.cs:854–859](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.Architecture.cs#L854-L859)、[1078–1101](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.Architecture.cs#L1078-L1101) | 车辆放置、电车底盘/轮组/踏板；不把棕色零件直接认成拒马 |
| 菜单指标 | [ShanghaiVRHud.cs:1555](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs#L1555) | 指标为击杀加俘获与全战役敌人数，名称需要澄清 |

后续修正需先复拍确认项，再补连续画面：站蹲与握刀全动作、高台间距、摩托骑行到滑停、载具死亡、军官多角度与压制、八种武器 HUD、暂停过渡和关15-4目标刷出。涉及关卡/战斗代码的修正应跑完整 16 关／64 地点回归，并重点复查第11关浪人碰撞体。

PICO 双目、帧率与热稳定性、6DoF 追踪、触觉、真实操作手感，以及真人完整试玩和实际乐趣，本轮均未验证。截图审查结束不等于这些维度完成验收。

## 原始记录与图册

- [Gemini 最终对齐报告](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/gemini-final-alignment.md)
- [Gemini 原始独立报告（原分级保留，修订见最终对齐）](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/gemini-independent.md)
- [Gemini 第一轮 14 组对照](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/gemini-comparison.md)
- [主线程独立 84 张冻结记录](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/main-comparison-inputs.json)
- [主线程对照阶段 35 张记录与 12 项意见](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/main-after-gemini.json)
- [记录完整性及冻结文件校验](file:///Users/bytedance/hub/shanghai-vr/docs/visual-joint-review-1.4.15/review-integrity.json)
- [此前四图更正](file:///Users/bytedance/hub/shanghai-vr/docs/VISUAL_REVIEW_CORRECTION_1_4_15.md)
- [完整画面图册：239 图／241 页](file:///Users/bytedance/hub/shanghai-vr/docs/picture-atlas-1.4.15/shanghai-vr-1.4.15-完整画面图册.pdf)

原图链接如下，页码均指完整图册。

[S084]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-scope-on.png
[S065]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-blade-slash.png
[S070]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-crouch-ground-crouching.png
[S236]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/officer-cue-evidence/03_officer_18m.png
[S126]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/round20-building-shikumen-grey-closeup.png
[S132]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/round20-hud-merged-normal.png
[S222]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-Gun.png
[S078]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-moto-seq-2-rider-dead.png
[S074]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-deck-position-b.png
[S089]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-v09-grenade-warning-near-eye.png
[S142]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/round20-v05-tram-stage12-closeup.png
[S110]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r22-hud-officer-cue.png
[S235]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/officer-cue-evidence/02_officer_6m_oblique_45deg.png
[S190]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-12-1.png
[S025]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/huangpu-explosion.png
[S224]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-MachineGun.png
[S220]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-Camera.png
[S221]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-Grenade.png
[S233]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-tracer.png
[S207]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-16-2.png
[S208]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-16-3.png
[S046]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/menu-a-home-new.png
[S232]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/weapon-pause-settled.png
[S085]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/r20-tank-death.png
[S148]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-01-3.png
[S205]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-15-4.png
[S125]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/round20-building-generic-recessed-3q.png
[S017]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/chapter-2-view-180.png
[S168]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-06-3.png
[S160]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-04-3.png
[S192]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/route-12-3.png
[S040]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/evidence/left-grenade-arc.png
[S238]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/officer-cue-evidence/05_officer_suppressed_hidden.png
[S239]: file:///Users/bytedance/hub/shanghai-vr/build-apk/review-1.4.15/officer-cue-evidence/06_officer_cover_occluded.png
