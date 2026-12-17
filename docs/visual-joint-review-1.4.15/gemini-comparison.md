# 1.4.15 视觉审查双方对照报告（主线程 M01–M14 vs. Gemini 239 图独立审查）

## 1. 对照前提与两项报告核清
- **原始报告冻结声明**：`gemini-independent.json/.md`、`gemini-four-images.json/.md` 与 `records.jsonl` 均保持原样未修改；本轮仅输出 `gemini-comparison.json/.md`，未修改源码/素材/工程文档，未启动 Unity 或构建。
- **双方覆盖范围**：主线程在读取 Gemini 结论前冻结（84 张原图，14 组问题 `M01`–`M14`，bundle SHA-256：`c755339ab7a6bc7b667a85e55ff13d99cca482b2acb648b3a950bf502d24f4e4`）；Gemini 独立逐张打开全部 239 张唯一原图与 4 张用户示例图（13 组问题 `ISS-01`–`ISS-13`）。

### 1.1 四图专报与独立总报告导出字段不一致核清
- **原因说明**：导出脚本字段名错配：gemini-four-images.json 实际使用顶层键 `items`（长度 4）与 `actual_originals_opened`（长度 8，含 U1–U4 及对应原图 S236/S084/S065/S126），而生成 gemini-independent.json 的脚本误以 `four_imgs.get("user_examples", [])` 读取，导致空列表写入。该问题属导出脚本字段映射失误，并非未审查四图。
- **完整对应关系（不修改原文件，于此对照报告补全映射）**：

| 示例 ID | 四图专报判定 | 对应原图 ID 与文件名 | 独立总报告判定 | 独立问题引用 |
| :--- | :---: | :--- | :---: | :--- |
| U1 | FAIL / P0 | `S236` (`03_officer_18m.png`) | FAIL / P0 | ISS-01, ISS-03 |
| U2 | FAIL / P0 | `S084` (`r20-scope-on.png`) | FAIL / P0 | ISS-02 |
| U3 | FAIL / P0 | `S065` (`r20-blade-slash.png`) | FAIL / P0 | ISS-01 |
| U4 | FAIL / P0 | `S126` (`round20-building-shikumen-grey-closeup.png`) | FAIL / P0 | ISS-04 |

### 1.2 P0 分级依据核清与统一口径校准
- **统一工程分级口径**：**P0** = 核心使用被阻断或已证实的致命故障；**P1** = 明显影响关键操作/重要视觉体验；**P2** = 美术品质或文案改进；**待复查** = 静态单帧无法确证的运行时/头显疑点。
- **原独立报告 8 项 P0 的分级说明与校准**：在冻结的独立审查阶段，Gemini 采用的是偏向“写实 VR 成品验收红线”的严格视觉分级（将 U1–U4、严重穿模、断臂、T-pose、五角星火光与 0/2676 等直接判为视觉发布阻断级 P0）。在双方对照阶段，统一对齐至上述工程分级定义（P0 严格限定于核心使用被阻断或已证实的致命故障），且不修改已冻结的独立原报告，逐项给出对照修订记录如下（每项均基于截图证据与工程定义，而非盲从对方意见）：

| 原独立问题 | 原级别 | 对照修订级别 | 依据与说明 |
| :--- | :---: | :---: | :--- |
| ISS-01 | P0 | P1 | 武士刀脱手/握刃穿模属已证实的严重近战视觉缺陷，奇幻浪人造型属题材违和，但静态图不证明近战逻辑崩溃或玩家流程被阻断，按工程口径归 P1。 |
| ISS-02 | P0 | P1（PICO 双目待复查是否升级 P0） | 开镜方形 Quad 错位并切穿 HUD 明显破坏关键狙击瞄准体验，但桌面静态图无法确证完全无法开火命中，故校准为 P1；若真机双目引发严重眩晕/遮盲则应升回 P0。 |
| ISS-03 | P0 | P1（动画状态与浅色面成因标待复查） | 士兵下蹲变形与裤部浅色异常、忍者静态 T-pose 站姿均为截图可见的 P1 视觉缺陷；但修订承认单帧无法确证“忍者动画剪辑丢失”或“白色面必为蒙皮撕裂”，具体成因列待复查。 |
| ISS-04 | P0 | P1（木柱贯车顶/摩托穿箱/拒马穿电车）+ P2（轿车与电车低模材质） | 硬几何穿模显著破坏写实视觉可信度但未阻断射击，归 P1；纯模型方块化与材质细节不足归 P2。保留对主线程 M05 漏记木柱贯车顶穿模的分歧。 |
| ISS-05 | P0 | P1 | 相机/手榴弹断臂露黑截面、贴墙穿模与重机枪单手握持显著损害第一人称沉浸与 HUD 可读性，但不证明武器无法使用，按工程口径校准为 P1。 |
| ISS-06 | P0 | P1（贯屏红条真机持续时长待复查） | 五角星火光与近眼贯屏红条均为已证实的严重视觉/视野缺陷，但单帧不能确证红条持续时长是否永久遮盲，故校准为 P1。 |
| ISS-07 | P0 | P2（0/2676 文案歧义）+ 待复查（S109–S111 蓝天灰板是否为测试机位） | 经源码核对 0/2676 系全战役总敌数拼接文案歧义，属 P2 而非致命故障；同时接受单凭 S109–S111 灰板蓝天截图不能确证“运行时场景卸载失败”，降为待复查（但保留同图 HUD/武器重叠裁切的可见缺陷）。 |
| ISS-08 | P0 | P1（载具摧毁无残骸）+ P2（S148 人质性别文案）+ 待复查（S205 坦克刷新时机） | 载具击毁原地消失影响关键战斗反馈但未阻断通关，归 P1；S148 文案/模型性别错配归 P2；S205 坦克是否延迟驶入需运行时确认。 |
| 四图导出字段 | gemini-independent.json 导出字段缺失（user_examples=[]） | 在本对照报告中补齐映射表，冻结原文件不改动 | 系导出脚本误读键名 `user_examples` 而非 `items` 导致，已在本报告 `four_images_export_reconciliation` 中给出完整 4 图/8 路径与 SHA-256 映射。 |

## 2. 主线程 M01–M14 逐项对照

### M01：开镜画面超出镜片（对照判定：`agree`｜建议最终优先级：**P1（头显双目复测若引发严重视差错乱可升级 P0）**）
- **主线程原结论**：`P1`；截图确认，源码佐证；原图：r20-scope-on.png, r20-scope-aim-target.png
- **Gemini 独立原结论**：`ISS-02`（原 `P0`）；关键逐图：S084 (r20-scope-on.png): FAIL/P0; S081 (r20-scope-aim-target.png): FAIL/P0; S083 (r20-scope-off.png): FAIL/P0; S134 (round20-hud-merged-rifle.png): FAIL/P0
- **共同可确认的最窄结论**：S084 与 S081 截图中明确可见矩形开镜画面伸出圆形目镜边界之外，破坏瞄准镜外观并干扰瞄准视野；源码 `ShanghaiWeaponVisuals.cs:231-257, 282-309` 佐证 ADS 将方形 Quad 由 0.030m 放大至 0.095m 并贴 256×256 RT，不能归咎于测试机位。
- **保留的分歧与不确定性**：1）Gemini 补充发现同帧存在右手手指穿插枪托及方形镜面切穿下方 HUD，主线程 M01 仅记录了镜面超出镜片；2）优先级上，按统一工程口径（P0 为核心阻断/致命故障），桌面静态图尚不能证明完全无法射击，修订为 P1（高优），但 PICO 双目立体下近眼大方形面片是否造成严重眩晕/阻断仍属头显待复查。
- **受影响原图**：S081 (r20-scope-aim-target.png), S083 (r20-scope-off.png), S084 (r20-scope-on.png), S134 (round20-hud-merged-rifle.png)
- **验收方法**：用圆形遮罩严格限制开镜画面在目镜镜筒内，提升 RT 清晰度并修正分划板；核验正常 ADS 及左右偏视下零超界、零切穿 HUD、零右手穿托，并在 PICO 真机双目复测。

### M02：刀柄握持不成立（对照判定：`partial`｜建议最终优先级：**P1**）
- **主线程原结论**：`P1`；截图确认；原图：r20-blade-approach.png, r20-blade-windup.png, r20-blade-slash.png
- **Gemini 独立原结论**：`ISS-01`（原 `P0`）；关键逐图：S064 (r20-blade-approach.png): FAIL/P0; S065 (r20-blade-slash.png): FAIL/P0; S066 (r20-blade-windup.png): FAIL/P0; S236 (03_officer_18m.png): FAIL/P0
- **共同可确认的最窄结论**：S064、S065、S066 三阶段静态帧均明确证实手掌/手指未形成可信握刀关系，刀柄与手部脱节或穿插；源码 `ShanghaiEnemyVisuals.cs:928-947, 1610-1642` 提示刀挂载在 WeaponMount 且姿态分支未驱动手指闭合（具体骨骼绑定与导入剪辑待修补时核查）。
- **保留的分歧与不确定性**：分歧点：1）主线程仅将此归为握刀绑定问题，Gemini 保留“白发蒙眼奇幻浪人造型严重偏离1937上海抗战写实美术定位”的独立意见（见 `gemini_only_issues`）；2）主线程标 P1，Gemini 原标 P0，按新统一口径该缺陷属关键近战视觉崩坏但不阻断核心流程，修订为 P1；3）动态挥刀轨迹、刀光与受击判定需运行时复核。
- **受影响原图**：S064 (r20-blade-approach.png), S065 (r20-blade-slash.png), S066 (r20-blade-windup.png), S079 (r20-moto-seq-3-others.png), S086 (r20-v07-blast-clear.png), S151 (route-02-2.png), S194 (route-13-1.png), S236 (03_officer_18m.png), S237 (04_officer_25m.png)
- **验收方法**：核查导入骨骼与武器挂载锚点，确保接近、蓄势、挥砍、恢复全阶段手掌稳定包握刀柄零脱手/零穿腕；另评估是否将奇幻浪人替换为符合1937写实风格的日军军官/突击兵模型。

### M03：下蹲姿态与裤部表面异常（对照判定：`agree`｜建议最终优先级：**P1**）
- **主线程原结论**：`P1`；截图确认，原因待定位；原图：r20-crouch-ground-crouching.png, r20-crouch-deck-crouching.png, r20-crouch-ground-standing.png, r20-crouch-deck-standing.png, r20-crouch-deck-restored.png
- **Gemini 独立原结论**：`ISS-03`（原 `P0`）；关键逐图：S067–S073 (r20-crouch-*): FAIL/P0; S082 (r20-scope-aim.png): FAIL/P0; S195–S196: FAIL/P0
- **共同可确认的最窄结论**：S067、S070 等下蹲帧明确可见腿部大幅外张/折叠扭曲及胯部/裤部突兀浅色/白色表面异常；源码 `ShanghaiEnemyVisuals.cs:1585-1603, 1665-1676` 定位到程序化下蹲大幅压低骨盆并施加局部 X 轴大角度旋转（浅色面究竟源于蒙皮权重、材质还是网格自穿插仍属待定位假设）。
- **保留的分歧与不确定性**：Gemini 接受“浅色面成因尚待排查，单帧不能断定必为蒙皮撕裂”的严谨表述，并按统一口径将该项由原 P0 校准为 P1；同时保留 S071/S236/S237 中步兵四肢比例偏细瘦（面条感）的视觉观察，以及站-蹲-起立连续过渡与靴底接地需动态复核。
- **受影响原图**：S067 (r20-crouch-deck-crouching.png), S068 (r20-crouch-deck-restored.png), S069 (r20-crouch-deck-standing.png), S070 (r20-crouch-ground-crouching.png), S071 (r20-crouch-ground-restored.png), S072 (r20-crouch-ground-standing.png), S082 (r20-scope-aim.png)
- **验收方法**：排查下蹲程序化骨骼旋转与蒙皮/材质成因，确保地面与高台站立、下蹲、恢复六姿态均无腿部过度折叠与突兀浅色破面，并通过连续帧核验靴底贴地与碰撞体一致。

### M04：角色持械姿态僵硬（对照判定：`partial`｜建议最终优先级：**P2（纯姿态僵硬维度；同框浪人握刀按 M02/P1 处理）**）
- **主线程原结论**：`P2`；截图确认；持续悬空未证实；原图：03_officer_18m.png, huangpu-enemy-closeup.png
- **Gemini 独立原结论**：`ISS-03, ISS-01`（原 `P0`）；关键逐图：S236 (03_officer_18m.png): FAIL/P0; S024 (huangpu-enemy-closeup.png): FAIL/P1
- **共同可确认的最窄结论**：S236 与 S024 中近距敌军角色手臂、手掌及持枪姿态明显僵硬不自然；单帧静态图不能证实角色存在“持续悬空”，步态抬脚与持续离地须由连续帧区分。
- **保留的分歧与不确定性**：分歧点：1）主线程将 M04 定为 P2，Gemini 认为单纯持械僵硬可归 P2，但 S236 同框包含的浪人握刀穿模（M02/ISS-01）与明显四肢比例失真直接影响主视野战斗观感，整图不应因单独拆出 M04 而降为轻微问题；2）同意“持续悬空未证实”，将其明确定性为运行时待复查。
- **受影响原图**：S236 (03_officer_18m.png), S024 (huangpu-enemy-closeup.png), S234 (01_officer_6m_front.png), S235 (02_officer_6m_oblique_45deg.png), S237 (04_officer_25m.png)
- **验收方法**：优化近中距步兵/军官持枪手臂与手掌贴合度，拍摄行走、停步、瞄准连续帧确认脚底接触地面而非持续悬空。

### M05：轿车模型与材质不足（对照判定：`partial`｜建议最终优先级：**拆分处理：模型/材质粗糙为 P2；建筑木柱/木箱贯穿车身穿模为 P1**）
- **主线程原结论**：`P2`；截图确认；原图：round20-building-shikumen-grey-closeup.png, r20-vehicle-car-before.png, route-12-1.png
- **Gemini 独立原结论**：`ISS-04`（原 `P0`）；关键逐图：S126 (round20-building-shikumen-grey-closeup.png): FAIL/P0; S093 (r20-vehicle-car-before.png): FAIL/P1; S190 (route-12-1.png): FAIL/P0; S215 (street-1.png): FAIL/P0; S216 (street-2.png): FAIL/P0
- **共同可确认的最窄结论**：双方完全确认绿色老爷车模型方块化、车窗/轮组/曲面与材质粗糙，远未达写实预期。
- **保留的分歧与不确定性**：关键分歧：主线程 M05 仅将轿车列为 P2“模型与材质不足”，漏掉了同一张 S126（以及 S215、S216、S008、S009、S011、S013–S015、S020–S021）中明确肉眼可见的**建筑木柱垂直贯穿车顶、木箱嵌入车身侧面**的硬几何穿模缺陷。模型精度可归 P2，但建筑柱贯车顶属于明确 P1 场景穿模故障，不能合并降级为 P2。
- **受影响原图**：S126 (round20-building-shikumen-grey-closeup.png), S093 (r20-vehicle-car-before.png), S190 (route-12-1.png), S215 (street-1.png), S216 (street-2.png), S008 (bank-sample-view-180.png), S009 (bank-sample-view-270.png), S011 (chapter-0-view-180.png), S013 (chapter-0-view-90.png), S014 (chapter-1-view-180.png), S015 (chapter-1-view-270.png)
- **验收方法**：1）先移正全图所有老爷车锚点，确保与立柱、电线杆、木箱零穿模；2）升级车体曲面、车窗与轮组 PBR 材质并在近景与常规交战距离复拍验收。

### M06：剧情卡被手或枪遮挡（对照判定：`partial`｜建议最终优先级：**P1**）
- **主线程原结论**：`P2`；截图中重叠确认，常态影响需动态验证；原图：round20-hud-merged-normal.png, round20-hud-merged-low-health.png, r20-hostage-before.png, bank-sample-close-cover.png
- **Gemini 独立原结论**：`ISS-09`（原 `P1`）；关键逐图：S132 (round20-hud-merged-normal.png): FAIL/P1; S131 (round20-hud-merged-low-health.png): FAIL/P0; S075 (r20-hostage-before.png): FAIL/P1; S007 (bank-sample-close-cover.png): FAIL/P0
- **共同可确认的最窄结论**：S132、S131、S075、S007 等截图证实第一人称手/枪体积与 HUD/剧情卡存在直接重叠遮挡，仅用单一瞄准射线检测防遮挡不足以保证可读性。
- **保留的分歧与不确定性**：关键分歧：主线程基于 84 张样本将其定为 P2 且限于“剧情卡”；Gemini 覆盖全部 239 张后发现，这是遍及几乎所有关卡路线（S146–S209）与全部 8 种武器检视帧（S220–S227）的系统性 HUD 布局冲突（右侧波次 HUD 被枪身完全或大半挡住、简报压住手雷牌），直接影响关键战斗信息读取，建议升至 P1；同时确认 VR 头部转动下的动态常态可读性仍需真机复测。
- **受影响原图**：S007 (bank-sample-close-cover.png), S075 (r20-hostage-before.png), S131 (round20-hud-merged-low-health.png), S132 (round20-hud-merged-normal.png), S146–S209 (route-* 全线), S220–S227 (weapon-* 全线)
- **验收方法**：重构左侧简报/手雷牌与右侧波次 HUD 的世界空间锚点，按手+枪完整包围盒做避让校验，确保 8 种武器持握及正常抬手瞄准时关键文字零遮挡，并在真机复测。

### M07：摩托车与木箱相交（对照判定：`partial`｜建议最终优先级：**P1**）
- **主线程原结论**：`P2`；截图确认，源码佐证；原图：r20-moto-seq-2-rider-dead.png, r20-moto-seq-3-others.png
- **Gemini 独立原结论**：`ISS-04`（原 `P0`）；关键逐图：S077 (r20-moto-seq-1-riding.png): FAIL/P0; S078 (r20-moto-seq-2-rider-dead.png): FAIL/P0; S079 (r20-moto-seq-3-others.png): FAIL/P0; S158 (route-04-1.png): FAIL/P0; S167 (route-06-2.png): FAIL/P0; S168 (route-06-3.png): FAIL/P0; S179 (route-09-2.png): FAIL/P0; S180 (route-09-3.png): FAIL/P0
- **共同可确认的最窄结论**：S077–S079 及多张路线帧明确证实挎斗摩托车车体直接穿入木箱/沙袋掩体；源码 `ShanghaiRouteEncounter.cs:292-323, 339-363` 佐证骑行与滑行分支直接推进 `localPosition` 而未见障碍扫描（完整物理碰撞仍待运行时验证）。
- **保留的分歧与不确定性**：优先级分歧：主线程基于 2 张序列图定为 P2；Gemini 在常规路线帧（S158、S167、S168、S179、S180）中同样高频目击该穿模，属于反复出现的核心载具穿帮，按统一口径建议定为 P1（原 Gemini P0 校准为 P1）。
- **受影响原图**：S077 (r20-moto-seq-1-riding.png), S078 (r20-moto-seq-2-rider-dead.png), S079 (r20-moto-seq-3-others.png), S158 (route-04-1.png), S167 (route-06-2.png), S168 (route-06-3.png), S179 (route-09-2.png), S180 (route-09-3.png)
- **验收方法**：为摩托车路线与滑停阶段增加掩体碰撞/避让边界并核查静态锚点，使用连续帧与速度位置日志验证骑行及骑手倒地滑停全程零穿入木箱/沙袋。

### M08：高台两名士兵相互穿插（对照判定：`agree`｜建议最终优先级：**P2**）
- **主线程原结论**：`P2`；截图确认，取景代码支持自然重定位；原图：r20-deck-position-b.png
- **Gemini 独立原结论**：`ISS-03`（原 `P0`）；关键逐图：S074 (r20-deck-position-b.png): FAIL/P0
- **共同可确认的最窄结论**：S074 静态帧明确可见高台上两名士兵间距过近并出现躯干/武器相互穿插重叠。
- **保留的分歧与不确定性**：Gemini 认可将单点高台士兵重定位穿插本身定为 P2（不再按原单图最重问题牵连标为 P0），具体重定位间距与动态站蹲是否持续穿插需连续帧验证。
- **受影响原图**：S074 (r20-deck-position-b.png)
- **验收方法**：在高台站位与自然重定位逻辑中增加角色最小互斥半径，使用站/蹲连续帧确认两名士兵躯干与武器零穿插。

### M09：近眼弹道警示出现高亮竖条（对照判定：`agree`｜建议最终优先级：**P1（若 PICO 真机高频闪现遮眼则升级 P0）**）
- **主线程原结论**：`P1`；截图确认，源码佐证；持续时间与真机效果未测；原图：r20-v09-grenade-warning-near-eye.png, r20-rear-wall-blocked.png, route-16-4.png
- **Gemini 独立原结论**：`ISS-06`（原 `P0`）；关键逐图：S089 (r20-v09-grenade-warning-near-eye.png): FAIL/P0; S080 (r20-rear-wall-blocked.png): FAIL/P0; S209 (route-16-4.png): FAIL/P0
- **共同可确认的最窄结论**：S089、S080 及常规关卡帧 S209（route-16-4）均证实敌方弹道/手雷警示靠近镜头时形成贯穿画面的实心亮红竖条；源码 `ShanghaiCombatEffects.cs:267, 486-499, 1028-1036` 佐证世界空间 `LineRenderer`（0.013m）未做近眼裁剪，因此不能归咎于测试机位。
- **保留的分歧与不确定性**：双方核心视觉事实与源码归因高度一致；Gemini 按新统一口径将此项由原 P0 校准为 P1（因静态单帧未测出持续时长与真机眩晕程度），但强调 S209 为常规关16-4实机路线帧，证明该缺陷在正常推进中即可触发。
- **受影响原图**：S080 (r20-rear-wall-blocked.png), S089 (r20-v09-grenade-warning-near-eye.png), S209 (route-16-4.png)
- **验收方法**：为弹道警示线增加近眼距离淡出/裁剪或改用落点地面指示，确保正常视点与 PICO 双目下不再出现贯屏红柱，同时保持来袭方向可读。

### M10：电车、窗户与部分道具过于简化（对照判定：`partial`｜建议最终优先级：**P2（纯美术品质升级）；S142 电车与木拒马穿模单列 P1**）
- **主线程原结论**：`P2`；截图确认的美术差距；原图：round20-v05-tram-stage12-closeup.png, round20-v06-bank-arch-seam-closeup.png, round20-building-generic-recessed-3q.png, route-07-1.png, route-16-1.png, final-duel-room.png
- **Gemini 独立原结论**：`ISS-04, ISS-12`（原 `P0 / P1`）；关键逐图：S142 (round20-v05-tram-stage12-closeup.png): FAIL/P0; S143 (round20-v06-bank-arch-seam-closeup.png): FAIL/P1; S125 (round20-building-generic-recessed-3q.png): FAIL/P1; S170 (route-07-1.png): FAIL/P0; S206 (route-16-1.png): FAIL/P1; S023 (final-duel-room.png): FAIL/P0
- **共同可确认的最窄结论**：双方完全确认有轨电车、银行拱门/建筑窗户、街景道具与室内布景均存在明显简化与写实度差距。
- **保留的分歧与不确定性**：分歧点：1）按统一口径，纯美术品质差距（电车轮廓、窗户平涂、石墩造型、灯具细节）同意归为 P2；2）但 Gemini 指出 S142 中电车同时被木拒马穿插车身（几何穿模应归 P1），且 S125 路口中央存在发刺眼红光的程序化倾倒黑箱（见 `gemini_only_issues`），并非单纯“造型简化”。
- **受影响原图**：S023 (final-duel-room.png), S125 (round20-building-generic-recessed-3q.png), S142 (round20-v05-tram-stage12-closeup.png), S143 (round20-v06-bank-arch-seam-closeup.png), S170 (route-07-1.png), S194 (route-13-1.png), S196 (route-13-3.png), S206 (route-16-1.png), S213 (story-chapter-4.png)
- **验收方法**：补齐电车轮组/车窗层次并消除拒马穿模，升级银行拱门、窗户玻璃反光、室内高分辨率贴图与街道道具建模，确保移动端性能预算内观感达标。

### M11：战术提示证据不足（对照判定：`needs_runtime`｜建议最终优先级：**待复查（补证正常实战机位触发到消退）；同步修复可见 HUD 重叠与墙基白缝（P1/P2）**）
- **主线程原结论**：`P2`；补证项，不等同于已确认游戏逻辑故障；原图：r21-hud-s0b1-supply-progress.png, r21-hud-squad-arrival.png, r21-hud-tactical-interrupt.png, r22-hud-officer-cue.png, r22-hud-officer-broken.png
- **Gemini 独立原结论**：`ISS-07, ISS-09, ISS-10`（原 `P0 / P1`）；关键逐图：S106–S108 (r21-hud-*): FAIL/P1; S109 (r22-hud-officer-broken.png): FAIL/P0; S110 (r22-hud-officer-cue.png): FAIL/P0
- **共同可确认的最窄结论**：S106–S110 现有截图不足以证明正常玩家实战机位下的战术提示触发、可读性与消退逻辑正常；其中 S109–S110 截图中明确存在武器与 HUD 文字重叠裁切，S106–S108 明确可见背景墙底亮白缝隙。
- **保留的分歧与不确定性**：Gemini 接受修正：S109–S110 的纯蓝天空与浮空灰板可能是孤立测试场景/取景机位所致，单凭静态图不能确证“运行时场景卸载失败”或“战术提示逻辑故障”，因此将该部分由原 P0 降为**待复查/补证项**；但测试取景不免除 S109–S110 中肉眼可见的武器-HUD 重叠裁切及 S106–S108 的墙基白缝。
- **受影响原图**：S106 (r21-hud-s0b1-supply-progress.png), S107 (r21-hud-squad-arrival.png), S108 (r21-hud-tactical-interrupt.png), S109 (r22-hud-officer-broken.png), S110 (r22-hud-officer-cue.png)
- **验收方法**：在正常玩家实战场景与视点下，连续拍摄补给、增援、打断与军官指挥/瓦解提示从触发到消退的完整过程，并在 PICO 真机确认文字清晰无遮挡。

### M12：场景远端亮色边界（对照判定：`disagree`｜建议最终优先级：**P1（已跨多张正常路线与街景帧复现，建议主线程打开 S216、S235、S149 核验）**）
- **主线程原结论**：`待复查`；截图可见，正常视点影响未证实；原图：r20-vehicle-truck-before.png, r20-vehicle-truck-after.png
- **Gemini 独立原结论**：`ISS-10`（原 `P1`）；关键逐图：S096 (r20-vehicle-truck-after.png): FAIL/P0; S097 (r20-vehicle-truck-before.png): FAIL/P1; S149 (route-01-4.png): FAIL/P1; S167 (route-06-2.png): FAIL/P0; S181 (route-09-4.png): FAIL/P1; S187 (route-11-2.png): FAIL/P1; S199 (route-14-2.png): FAIL/P0; S216 (street-2.png): FAIL/P0; S234 (01_officer_6m_front.png): FAIL/P1; S235 (02_officer_6m_oblique_45deg.png): FAIL/P1; S238 (05_officer_suppressed_hidden.png): FAIL/P1
- **共同可确认的最窄结论**：S096、S097 截图中明确可见远端墙体底部亮白边界缝隙。
- **保留的分歧与不确定性**：明确分歧：主线程仅查看了 S096/S097 两张载具测试帧，因此认为“正常视点影响未证实”并标为“待复查”。但 Gemini 全量审查 239 张原图后证实，完全相同的建筑墙基亮白漏缝直接出现在多张正常玩家路线帧与街景帧（S149、S167、S181、S187、S199、S216、S234、S235、S238），并非仅限测试机位，因此维持已确认的视觉缺陷判定（P1/P2 级场景封底缺陷，建议 P1 或至少 P2 必改，而非仅“待复查”）。
- **受影响原图**：S096 (r20-vehicle-truck-after.png), S097 (r20-vehicle-truck-before.png), S101 (r20-w01-weapon-heavygun.png), S106–S108 (r21-hud-*), S149 (route-01-4.png), S167 (route-06-2.png), S181 (route-09-4.png), S187 (route-11-2.png), S199 (route-14-2.png), S216 (street-2.png), S234 (01_officer_6m_front.png), S235 (02_officer_6m_oblique_45deg.png), S238 (05_officer_suppressed_hidden.png)
- **验收方法**：将所有模块化建筑墙基向下延伸插入地面至少 0.3m 并封堵山墙缺口（S160），在正常玩家高度及可到达路线机位复拍确认零白缝漏光。

### M13：轿车轮胎与地面间隙（对照判定：`needs_runtime`｜建议最终优先级：**待复查（几何离地）；P2（补足载具底部接触阴影）**）
- **主线程原结论**：`待复查`；单帧疑点；原图：route-12-1.png
- **Gemini 独立原结论**：`ISS-04, ISS-13`（原 `P0 / P1`）；关键逐图：S190 (route-12-1.png): FAIL/P0; S218 (vehicle-armored-car.png): FAIL/P1; S219 (vehicle-type97-chi-ha.png): FAIL/P1
- **共同可确认的最窄结论**：单凭 S190 单帧确实不足以证明轿车几何坐标持续离地，但缺乏底部接触阴影造成的“漂浮观感”在 S190、S218、S219 多张载具图上均有体现。
- **保留的分歧与不确定性**：Gemini 同意将“轮胎与地面是否真实几何离地”定性为待复查（需核对模型原点、路面高度与连续帧），同时补充建议一并检查 S218 装甲车与 S219 坦克的底部接触阴影缺失问题（P2 视觉优化）。
- **受影响原图**：S190 (route-12-1.png), S218 (vehicle-armored-car.png), S219 (vehicle-type97-chi-ha.png)
- **验收方法**：核查轿车/装甲车/坦克模型原点与路面高度，补充底部接触阴影或 AO 贴花，并通过多角度及连续行驶帧确认轮胎/履带稳定贴地。

### M14：部分武器与爆炸效果仍显简化（对照判定：`partial`｜建议最终优先级：**拆分处理：武器近距材质与爆炸效果简化为 P2；同帧 HUD 遮挡/单手握持长枪及 S233 五角星火光为 P1**）
- **主线程原结论**：`P2`；截图可见的美术差距，完整效果待动态审查；原图：weapon-Gun.png, weapon-MachineGun.png, huangpu-explosion.png
- **Gemini 独立原结论**：`ISS-05, ISS-06, ISS-09, ISS-12`（原 `P0 / P1`）；关键逐图：S222 (weapon-Gun.png): FAIL/P1; S224 (weapon-MachineGun.png): FAIL/P1; S025 (huangpu-explosion.png): FAIL/P1; S233 (weapon-tracer.png): FAIL/P0
- **共同可确认的最窄结论**：双方确认汤姆森冲锋枪、ZB-26 轻机枪近距材质及黄浦爆炸火焰/碎片造型相对简化，完整爆炸节奏与粒子动态需运行时审查。
- **保留的分歧与不确定性**：关键分歧：主线程在查看 `weapon-Gun.png`（S222）和 `weapon-MachineGun.png`（S224）时仅提了 P2 美术简化，未记录同帧明确可见的 **HUD 被枪身完全遮挡**、**简报压住手雷牌**以及**双手重武器仅单手持握、左手空张悬浮**；此外主线程未覆盖 `S233 (weapon-tracer.png)` 中极其违和的**卡通五角黄星枪口火光**（源码 `ShanghaiCombatEffects.cs:180` `CreateStarFlashMesh()`）。
- **受影响原图**：S025 (huangpu-explosion.png), S222 (weapon-Gun.png), S224 (weapon-MachineGun.png), S233 (weapon-tracer.png)
- **验收方法**：1）升级枪械金属/木纹 PBR 材质与爆炸火焰烟尘粒子并在动态播放中复查；2）单独按 ISS-05/ISS-06/ISS-09 验收标准修复 HUD 遮挡、双手握持与五角星火光。

## 3. Gemini 独立新增发现（主线程 M01–M14 未覆盖项，供主线程开原图核验）

### G-ONLY-01 (原 ISS-05)：第一人称右前臂截断悬空露黑截面（相机/手榴弹）、贴墙穿模露蓝天空洞，以及双握把重机枪/双手长枪仅单手持握
- **建议优先级**：**P1（关键第一人称视觉穿帮与重机枪握持错误）**
- **受影响原图（供核验）**：S220 (weapon-Camera.png), S221 (weapon-Grenade.png), S223 (weapon-HeavyGun.png), S222 (weapon-Gun.png), S224 (weapon-MachineGun.png), S226 (weapon-Rifle.png), S227 (weapon-Rocket.png), S033 (hud-r18-reticle-off-camera-winding.png), S036 (hud-r18-reticle-off-grenade-empty.png), S098–S100, S102–S105, S129
- **截图可见证据**：S220（相机）与 S221（手榴弹）右下角右前臂明显截断悬空并露出黑色平口截面；S223（马克沁二四式重机枪）左侧铲形握把完全空置，左手却在旁边空张悬浮并挡住弹药 HUD；S098–S105 等掩体贴近帧中手臂从砖墙/沙袋穿出并偶见蓝天空洞。
- **源码线索/假设**：只读线索（待定位假设）：`VRPlayerController.Hands.cs:46-63` 直接映射手柄刚体位姿，缺少前臂延伸封口、近裁防穿墙及重武器副手吸附逻辑。
- **验收方法**：补齐前臂长度/封口与防穿墙裁剪，为马克沁双握把及长枪提供双手贴合姿态，逐一复拍 8 种武器检视帧与掩体近景帧。

### G-ONLY-02 (原 ISS-06 前半)：开火瞬间出现巨大卡通五角黄星枪口火光
- **建议优先级**：**P1**
- **受影响原图（供核验）**：S233 (weapon-tracer.png), S041 (left-grenade-held-right-pistol.png), S116 (reticle-hit.png)
- **截图可见证据**：汤姆森冲锋枪与手枪开火帧枪口处弹出面积夸张的纯黄色卡通五角星贴片，并连出笔直细橙线，与1937年写实战争风格严重割裂。
- **源码线索/假设**：只读线索（待定位假设）：`ShanghaiCombatEffects.cs:180, 204` 使用 `_flashMesh = CreateStarFlashMesh()` 程序化生成星形火光网格。
- **验收方法**：移除 `CreateStarFlashMesh()` 卡通星形网格，替换为多层次写实火药焰与硝烟粒子，并在连续射击录像中复验。

### G-ONLY-03 (原 ISS-03 忍者部分)：官邸及部分关卡掩体后忍者呈双臂水平外张的僵硬 T-pose 站姿
- **建议优先级**：**P1（运行时动画状态需同步复查）**
- **受影响原图（供核验）**：S207 (route-16-2.png), S208 (route-16-3.png), S199 (route-14-2.png), S200 (route-14-3.png)
- **截图可见证据**：S207 左中与右侧掩体后两名忍者、S208 右侧掩体后忍者均呈明显双臂平张的僵硬 T-pose 站姿，双手空张无有效持械姿势（注：单帧静态图不能确证动画剪辑缺失，但静态姿态异常清晰可见）。
- **源码线索/假设**：只读线索（待定位假设）：`ShanghaiVRBuilderMenu.cs:424` 绑定 `PrepareEnemyPrefab("ninja")`；具体动画状态机是否未进入战斗持械状态需运行时核查。
- **验收方法**：检查忍者 Animator/Animation 状态机与默认姿态，录制官邸关 16-2/16-3 忍者出场、掩体待机与攻击连续帧确认无 T-pose。

### G-ONLY-04 (原 ISS-07 计数 + ISS-09 菜单部分)：主菜单与结算显示歧义计数“已完成任务清除 0/2676”，且第一人称双手与手枪叠压主菜单/暂停菜单、暂停淡入对比度极差
- **建议优先级**：**P2（计数文案歧义）+ P1（菜单被手/枪叠压与暂停过渡低对比度）**
- **受影响原图（供核验）**：S005–S006, S026, S029–S030, S042–S057, S062, S076, S112, S144–S145, S210–S213 (story-chapter-1~4.png), S228 (weapon-pause-first.png), S229 (weapon-pause-mid.png), S232 (weapon-pause-settled.png)
- **截图可见证据**：20 张主菜单/结算图显示“已完成任务清除 0/2676”（与16关任务概念冲突）；S210–S213 与 S228–S229、S232 中第一人称左手与手枪渲染在菜单前景叠压底边，S228–S229 暂停过渡帧底板过透导致文字几乎不可读，左侧“行动前瞻”卡片存在斜切亮块伪影。
- **源码线索/假设**：只读线索：`ShanghaiVRHud.cs:1555` 将 `checkpoint.Kills + checkpoint.Captures` 与 `GameSimulation.TotalEnemies`（2676）直接拼接在“已完成任务清除”文案后。
- **验收方法**：拆分关卡进度与累计歼敌文案；打开主菜单/暂停菜单时调整渲染层级或隐藏前景武器，提高暂停底板不透明度并修复左侧预览卡斜切亮块。

### G-ONLY-05 (原 ISS-09 常规战斗 HUD 部分)：全线关卡路线帧右侧波次 HUD 被枪身遮挡、左侧简报压住“手雷 06”，且多张检视帧路面残留浮空小 HUD
- **建议优先级**：**P1**
- **受影响原图（供核验）**：S146–S209 (route-01-1 至 route-16-4 等近90张), S220–S227 (weapon-* 全线), S230–S231 (weapon-pause-pre/resumed.png), S218–S219, S234–S239 (路面残留浮空小 HUD)
- **截图可见证据**：右侧持握的手枪/冲锋枪/机枪/步枪/火箭筒/相机直接挡住右侧波次 HUD；左侧简报卡片底边普遍压住“手雷 06”文字（S209 简报第4行还出现孤立句号“。”）；S218、S219 及 S234–S239 检视帧右下路面残留浮空小号波次框。
- **源码线索/假设**：只读线索：`ShanghaiVRHud.cs:1176-1179` 固定渲染手雷 HUD 面板，与世界空间简报及右侧波次面板缺少互斥避让。
- **验收方法**：调整左右 HUD 面板坐标与深度，保证 8 种武器持握下波次板与手雷牌完整可读且不与简报重叠，清除检视/自由相机下的残留浮空小 HUD。

### G-ONLY-06 (原 ISS-08)：载具摧毁后原地完全空荡无残骸，且关1-3人质模型与文案性别不符、关15-4简报未见目标坦克
- **建议优先级**：**P1（载具摧毁无残骸）+ P2（人质性别文案不符）+ 待复查（S205 坦克延迟刷新与摧毁瞬时动画）**
- **受影响原图（供核验）**：S085 (r20-tank-death.png), S090 (r20-vehicle-boat-after.png), S092 (r20-vehicle-car-after.png), S094 (r20-vehicle-motorbike-after.png), S096 (r20-vehicle-truck-after.png), S148 (route-01-3.png), S205 (route-15-4.png)
- **截图可见证据**：5 组载具摧毁后对照帧原地完全空荡，无任何焦黑残骸或余烟；S148 简报写“救出被困女子/她”，场中人质却为男性风衣模型；S205 简报称“击毁九七式坦克”，但画面广场空无坦克。
- **源码线索/假设**：只读线索（待定位假设）：`CampaignTarget.cs:30` 与 `RouteProp.cs:29,36` 存在 `Intact.SetActive(false)` 切换，但摧毁后截图未见 `DestroyedVisual`/`Remains` 实体保留；S205 坦克是否延迟驶入需运行时确认。
- **验收方法**：载具击毁后保留焦黑残骸与余烟；统一 S148 人质模型与文案性别；运行时核查 S205 坦克刷出时机与简报同步。

### G-ONLY-07 (原 ISS-11)：全图约 90 张街景与路线帧街角遍布发刺眼红光的倾倒黑箱
- **建议优先级**：**P1（高频遍布全图主视野）**
- **受影响原图（供核验）**：S065 (r20-blade-slash.png), S125 (round20-building-generic-recessed-3q.png), S214 (street-0.png), S218–S227 (vehicle-*/weapon-*), S230–S233, S235, S237 及大量 route-* 帧（共约90张）
- **截图可见证据**：左右街角反复出现外观怪异的倾倒黑色方箱并向周围石板路投射高饱和刺眼红光，视觉酷似科幻报错高亮框，破坏民国街景写实感。
- **源码线索/假设**：只读线索：`ShanghaiVRCampaignArt.cs:455-467` 用 `Box("Charred crate body")` + `AtmoQuad("Restrained flame core")` + 红色点光源程序化拼装 `"Burning battlefield wreck"`。
- **验收方法**：替换为具备真实碎木/砖瓦几何与克制火光烟雾的写实街垒残骸，降低点光源红光溢色。

### G-ONLY-08 (原 ISS-10 局部 + ISS-12)：河面纯平哑光蓝灰油漆、半空浮空无支撑雨棚与山墙纯白缺口、手雷抛物线起点脱节、低血量屏幕竖直红条及路面高光噪点/摩尔纹
- **建议优先级**：**P1（悬空雨棚、山墙缺口、抛物线脱节、低血量竖条）+ P2（河面材质与路面各向异性过滤/抗锯齿优化）**
- **受影响原图（供核验）**：河面：S017, S018, S158, S161, S178, S212, 悬空雨棚与山墙缺口：S160 (route-04-3.png), S168 (route-06-3.png), S169 (route-06-4.png), 手雷抛物线脱节：S040 (left-grenade-arc.png), S221 (weapon-Grenade.png), 低血量竖直红条：S131 (round20-hud-merged-low-health.png), 石板路摩尔纹/高光噪点：S064–S066, S073–S074, S142, S204–S205, S220–S227, S235
- **截图可见证据**：河岸关卡水面无波纹无反射呈纯平蓝灰油漆；S168–S169 两块棕色雨棚无立柱悬于半空；S160 仓库山墙现纯白虚空缺口；S040/S221 手雷橙色抛物线起点悬空在手雷左下方；S131 低血量提示呈两条生硬竖直红杠；多张湿石板路呈现刺眼高频噪点或大片摩尔纹（注：S064–S066 路面黑色撕裂是否为动态 Z-fighting 需运行时复核）。
- **源码线索/假设**：仅视觉实测确认。
- **验收方法**：补齐悬空雨棚支撑与山墙封堵；将抛物线起点绑定到手雷实体；改用平滑暗角低血量遮罩；升级河面着色器与路面 Mipmap/各向异性过滤并在真机复核闪烁。

### G-ONLY-09 (原 ISS-13 军官部分)：军官提示 45° 侧视未见图标、压制态人物站姿与常态无可见变化、掩体遮挡帧墙面残留孤立红点
- **建议优先级**：**P2（视觉反馈优化与孤立红点清除）+ 待复查（45° 侧视可见性与压制逻辑状态）**
- **受影响原图（供核验）**：S234 (01_officer_6m_front.png), S235 (02_officer_6m_oblique_45deg.png), S237 (04_officer_25m.png), S238 (05_officer_suppressed_hidden.png), S239 (06_officer_cover_occluded.png)
- **截图可见证据**：S234/S237 军官头顶悬浮游戏化亮橙菱形图标；S235 45° 侧视下该图标未见显示；S238 压制隐藏态仅隐藏图标，军官本人仍以与 S234 几乎完全一致的直立姿势站于街心；S239 虽被墙体遮挡，但右中墙角残留孤立小红十字像素点（注：压制逻辑是否实际触发及 45° 图标隐藏原因需运行时复查，不能凭单帧定为逻辑失败）。
- **源码线索/假设**：仅视觉实测确认。
- **验收方法**：连续帧核查军官多角度标记可见性与受压制时的蹲伏/躲避动作反馈，清除 S239 墙面孤立红点。

## 4. 双方共同保留的运行时与真机不确定项

- PICO 4 Ultra 真机双目立体渲染、IPD/视差舒适度（尤其是狙击开镜 Quad 与近眼红条）、实际帧率与散热稳定性均未验证。
- 6DoF 手柄实时追踪手感、双手持枪吸附、伸手贴近掩体时的近裁面防穿墙及触觉震动均未验证。
- 连续动画与物理时序：角色行走/停步脚底是否持续悬空、站-蹲-起立过渡是否持续变形、忍者 T-pose 是否属动画状态机缺失、军官 45° 侧视标记消失与受压制 AI 行为、摩托车滑停减速与碰撞、载具击毁瞬时爆炸与 S205 坦克刷出时机，均不能仅靠单帧静态图确证。
- 渲染动态表现：S064–S066 路面黑色撕裂是否为动态 Z-fighting、石板路摩尔纹/湿面高光噪点在头显头部转动时的闪烁强度、暂停淡入耗时与闪烁情况需动态复核。
- 测试取景边界：S109–S111（蓝天灰板）是否为测试场景孤立机位需在正常主流程中复核；真实玩家完整通关可玩性与乐趣无法从桌面截图推断。
