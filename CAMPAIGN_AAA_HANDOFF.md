# 《血战上海滩 VR》剩余关卡（第 2–16 关）3A 写实改造 Agent 交接手册

> **交接基线**：Git `main` @ `351b55a`（2026-12-15），Unity **2022.3.55f1 + URP 14.0.11 + OpenXR + Vulkan ARM64**，目标设备 **PICO 4 Ultra 一体机（72/90 FPS）**。
>
> **已完成标杆**：第 1 关「黄浦小巷」（`stage == 0`）及全战役共享底座（Poly Haven 真实扫描 1K PBR、URP 轻量 ACES 调色、曲面毛瑟 C96 / 汤姆逊 / 露指皮手套与绷带双手 / 6,220 面二战三八式步枪敌兵、灵动战斗动画、持刀射击 Bug 修复、动态多区域刷怪与换掩体、5 层爆炸特效、极简旧铜 HUD）。详见 [STAGE1_AAA_OVERHAUL.md](STAGE1_AAA_OVERHAUL.md)。

> **完成记录**：全战役改造与最终交付结果见 [CAMPAIGN_AAA_OVERHAUL.md](CAMPAIGN_AAA_OVERHAUL.md)。基线复跑及最终日志的实际模拟断言数均为 **792,008**；本文早期的 797,925 为历史记录口径，未通过删改测试对齐数字。

---

## 一、你的任务目标

把剩余 **第 2 关～第 16 关（`stage = 1..15`，共 15 关 / 60 个站点）** 的画面精细度、亮度通透度、360° 空间封闭度、战场氛围与特色资产，全部拉齐到第 1 关「黄浦小巷」的 **明亮《战地 1》/ 现代 3A 写实战争标准**。

核心审美要求（来自用户明确反馈）：
1. **必须明亮、通透、看得清场景**——不要压成一片死黑！即便是夜战（第 4 关）或室内关（银行、教堂、实验房、官邸），也要通过清晰天光/月光/探照灯/吊灯点光/天窗光柱保证场景层次与敌兵轮廓一眼可读。
2. **3A 级细节与氛围**——所有室外/室内材质均采用真实摄影扫描 PBR（优先复用/增补 Poly Haven CC0），场景有战损废墟、接触阴影、烟尘光束与地标辨识度，360° 转头无天空/地平线漏空。
3. **补齐后续关卡解锁的英雄武器与载具精细度**——把毛瑟狙击步枪、ZB-26 轻机枪、巴祖卡火箭筒、马克沁重机枪，以及装甲车、97 式坦克升级到与第 1 关毛瑟 C96 / 二战步兵一致的质感。
4. **严守 PICO 4 Ultra 一体机性能与零回归验收**——全部自动化检查（797,925 条规则、PlayMode 物理/骨骼爆头、110+ 张 URP 真实抓图、无头 APK 打包与 `verify-apk.py`）必须 100% 绿灯。

---

## 二、八条不可触碰的工程铁律（必读，避免踩坑返工）

1. **禁止使用 Unity 场景级 Lightmap 烘焙**
   - 全部 16 关 × 4 站 = 64 个站点在同一个 `ShanghaiMain.unity` 中重叠放置、靠 `SetActive` 切换，且 GitHub CI 运行在 `-batchmode -nographics`。
   - 替代方案（已验证通过）：**接触阴影贴片（`ContactAO`）+ 高对比扫描 PBR（含真实 AO/Normal）+ 3 级联主方向光阴影 + 单站 ≤ 2 盏无阴影点光源 + ACES 轻量调色**。
2. **禁止在场景中添加 `ParticleSystemRenderer`**
   - `ShanghaiVRReleaseChecks.CheckTree()` 强校验场景内每个 `Renderer` 都必须有非空 `MeshFilter.sharedMesh`。
   - 一切烟柱、薄雾、火苗、火星、光束、水花/雪尘，必须复用 `ShanghaiVRWarDamageArt.AtmoQuad()` + `WarAtmosphereUnlit.shader` + `ShanghaiBattleAtmosphere` 的零 GC `MeshFilter + MeshRenderer` 池。
3. **禁止阻塞战斗通道、玩家地面与和室榻榻米**
   - 每站战斗通道 **`x ∈ [-4.6, +4.6]`、`z ∈ [-36, -8]`** 和玩家站位 `y = 0` **绝不新增任何 Collider**；战损装饰、拒马、瓦砾、燃烧残骸必须放在通道外侧（`|x| >= 5.2`）或纯视觉无碰撞。
   - 最终站 `stage == 15 && beat == 3` 会原地激活 `FinalDuelChamber`（榻榻米和室），严禁在该站地面铺设室外碎石、水洼或焦痕覆盖榻榻米。
4. **守住 `GameSimulation` 797,925 条断言与 15 GLB 数量契约**
   - `GameSimulation.GetCoverPositions(stage, beat)` 被 `ShanghaiVRSimulationChecks.CheckCampaignData` 强校验精确坐标，不要修改那 3 个基础坐标；
   - 屋顶单位（`CoverPosition.y > 0f`）换位不可离开屋顶；
   - `ShanghaiVRBuilderMenu.BuildAllBatch` 与 `ValidateScene` 校验 `Assets/ShanghaiVR/Models/**/*.glb` 总数 `== 15`。升级既有模型请**原地替换**这 15 个 GLB（保持骨骼名与 `MuzzlePoint`/`HeadHitAnchor`/`TorsoHitAnchor`/`WeaponMount` 节点名不变），除非同步更新构建与校验脚本。
5. **保持 `ShanghaiEnemyVisuals.Tick()` 入口的 `RestorePose()` 与骨骼基准高度**
   - 修改敌兵动画或程序姿态时，必须保留 `Tick()` 第一行的 `RestorePose()`，且动画 `Hips` 基准高度保持 `0.94m` 左右，否则 `CheckEnemyPhysicsPose` 的蹲姿爆头物理校验会失败。
6. **运行时加载资源必须放在 `Resources/` 且 Shader 必须立体安全**
   - 运行时 `Resources.Load` 的贴图/Shader 必须放在 `unity-project/Assets/ShanghaiVR/Resources/ShanghaiVR/` 下；
   - 所有自定义 Shader 必须具备 `UNITY_VERTEX_INPUT_INSTANCE_ID` / `UNITY_VERTEX_OUTPUT_STEREO` / `UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX`（参考 [WarAtmosphereUnlit.shader](unity-project/Assets/ShanghaiVR/Resources/ShanghaiVR/WarAtmosphereUnlit.shader)）。
7. **PICO 4 Ultra 一体机性能红线（72/90 FPS）**
   - 严禁开启 `supportsCameraDepthTexture`、`supportsCameraOpaqueTexture`、SSAO、SSR、DoF、Motion Blur、重度 Bloom、附加光源阴影；
   - 单站无阴影点光源严格 `<= 2` 盏（匹配 `maxAdditionalLightsCount = 2`）；
   - 单站 `ShanghaiBattleAtmosphere` 动态火星/尘粒片 `<= 24–32`、假体积光束 `<= 3`、烟柱 `<= 6`；
   - 新增静态几何务必通过 `Box()` / `DetailMesh()` 进入 `StageDetails` 合批，并保证 `SetCampaignMeshesReadable(false)` 审计通过（`readable = 0`）。
8. **严禁提交噪声文件与敏感信息**
   - 不要提交 `Library/`、`build-apk/`、`qa-unity*/`、`Assets/XRI/`、`*.pyc`、`.env` 或 keystore；只修改需要改的脚本、贴图、模型与文档。

---

## 三、已建好的可复用基础设施（直接扩展，别重写）

| 文件 | 已有能力 | 你的扩展方式 |
|---|---|---|
| [fetch_polyhaven_pbr.py](art-source/fetch_polyhaven_pbr.py) | 自动拉取 Poly Haven CC0 1K 真实扫描 PBR 并打包为 `basecolor/normal/orm` + 拉取 2K HDRI | 如需补充大理石、教堂石墙、工业铁皮、瓷砖、花园草地、阴云/黄昏 HDRI，直接追加到 `jobs` 运行并入库 |
| [ShanghaiVRBuilderMenu.cs](unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs) | `MaterialTextures` 贴图映射、`ImportSkyCubemap`、`ConfigureRenderPipeline`（已绑定 `PostProcessData`）、`BuildCampaignWorld` 主循环 | 1）补充新 PBR 贴图映射；2）新增阴云/黄昏 Skybox 材质并挂到 `ShanghaiCampaignWorld`；3）在 `BuildCampaignWorld` 循环中调用每关的战损/氛围构建入口 |
| [ShanghaiCampaignWorld.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCampaignWorld.cs) | 站点切换时自动切换 Skybox、Custom Reflection Cubemap、Trilight 环境光、Sun 角度/颜色、指数雾 | 把第 1 关的明亮光照标准拆成 4 套清晰模板，覆盖 `stage = 1..15` 并按 `interior` / `night` / `dusk` / `overcast` 精细调参 |
| [ShanghaiVRWarDamageArt.cs](unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRWarDamageArt.cs) | `AtmosphereMaterial()`、`AtmoQuad()`、`BuildBarricade()`、`BuildRubblePile()`、`BuildHuangpuWarSlice()`、`BuildFilmicPostVolume()` | 拆出按章节/关卡复用的 `BuildStageWarSlice(route, stage, beat)`（避免所有关千篇一律，按地标定制封堵漏空 + 接触阴影 + 专属火光/烟柱/光束） |
| [ShanghaiBattleAtmosphere.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiBattleAtmosphere.cs) | 零 GC 驱动火光闪烁、烟柱上升、火星飘浮（随站点 `SetActive` 自动休眠） | 直接挂载到每关新增的氛围节点，无需重写运行时驱动 |
| [ShanghaiWeaponVisuals.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs) | 已完成曲面毛瑟 C96 驳壳枪（`BuildPistol` + `BuildBroomhandleMesh`） | 按同样精度升级 `BuildRifle`、`BuildMachineGun`、`BuildRocket`、`BuildHeavyGun` |
| [ShanghaiEnemyVisuals.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs) | 已完成持刀姿态修复、实时呼吸探身、步兵清理 | 重点升级 `BuildVehicle()`（装甲车 & 97 式坦克），以及 `Bio` / `Ninja` / `SwordMaster` / `Hasegawa` 视觉质感 |
| [ShanghaiCombatEffects.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs) | 5 层爆炸系统、星芒枪口焰、弹着尘雾、银色刀光 | 已全局生效，无需大改；若坦克/油桶爆炸想做更大规格，可新增 `scale` 参数放大火球与碎屑 |

---

## 四、四套标准化《战地 1》光照与氛围模板

不要再沿用旧版灰平光照参数，也不要把任何一关压黑。所有 15 个剩余关卡按下表选配并微调：

| 模板 | 适用关卡 | 天空盒 HDRI（Poly Haven CC0） | Sun（强度 / 俯角 / 色温） | 环境光 `ambientIntensity` | 雾效 `fogDensity` | 核心氛围特征 |
|---|---|---|---|---|---|---|
| **T1 明亮午后战火**（标杆） | 0（已完）、4、5、9、10、13 | `bf1-daylight-clouds.hdr`（已入库） | `2.15` / `34–38°` / 暖金白 `(1.0, 0.91, 0.76)` | `0.86–0.92` | `0.0062–0.0072` | 蓝天白云 + 远景黑烟柱 + 燃烧残骸 + 金色尘光束 |
| **T2 亮阴云雨后/重工业** | 1、6、7(外)、8、11(外)、14 | `kloofendal_overcast_puresky` 或 `wasteland_clouds_puresky`（建议新增入库） | `1.85–2.05` / `32–40°` / 冷暖中性 `(0.96, 0.94, 0.90)` | `0.82–0.88` | `0.0065–0.0080` | 湿润高反光青石板/钢桥 + 燃烧火堆强冷暖对比 + 压城战云 |
| **T3 明亮金橙黄昏追击** | 12（乘车追击）、15(外) | `industrial_sunset_02_puresky`（Poly Haven 拉取） | `2.10` / `24–28°` / 炽暖金 `(1.0, 0.78, 0.54)` | `0.76–0.84` | `0.0060–0.0070` | 戏剧长斜影 + 晚霞烟霾 + 沿街燃烧路障与飘浮火星 |
| **T4 通透夜战 / 暖光室内** | 3（夜码头）、2（银行大厅）、7(礼拜堂)、11(实验房)、15(和室) | 夜战：`war-night-raid.hdr`（Exposure `0.78–0.88` 保亮）；室内：对应天空 + 压雾 `×0.35` | 夜战冷月 `1.55`；室内透过天窗/高窗侧光 `1.45` | 夜战 `0.62–0.68`（绝不低于 `0.60`！）；室内 `0.75–0.84` | 夜战 `0.0095`；室内 `0.0030` | 夜战配探照灯光柱 + 2 盏码头火堆/灯塔光；室内配 2 盏暖黄吊灯点光 + 高窗假体积光束 + 清晰接触阴影 |

---

## 五、剩余 15 关（60 个站点）逐关执行清单

**强烈建议分 4 个章节批次推进（每完成 1 章立即跑 `BuildMainScene` + `RunGraphicsChecks` 逐张目检截图，修完瑕疵再进下一章）**：

### 批次 1：第 1 章收尾（`stage = 1, 2, 3`，补全第一章整体品质）

| 关 | 名称 | 4 个站点 & 特性 | 光照模板 | 必做视觉与场景改造要点 | 特色资产补强 |
|---|---|---|---|---|---|
| **关 02** (`stage=1`) | 百万黄金 | 银行后街(`C`) / 轿车路障(`X`) / 银行侧巷(`D\|H`) / 汇丰银行门廊(`S`) | **T2**（亮阴云雨后） | 保留已有 `BuildModernBankSample` 细节，叠加战损（炸毁轿车残骸冒烟、银行石柱焦痕弹孔、铁丝网拒马、接触阴影裙边、远景上升黑烟与 360° 建筑封堵） | 升级 **毛瑟狙击步枪**（`BuildRifle` 曲面胡桃木托 + 真实光学瞄具镜筒/镜片反光） |
| **关 03** (`stage=2`) | 投鼠忌器 | 银行大厅(`C`) / 柜台内侧(`H`) / 楼梯转角(`D\|S`) / 金库铁门(`V\|H`) | **T4-室内** | **引入真实扫描大理石 PBR** 替换银行地面/立柱；天花板增补吊灯暖光点光源（2 盏无阴影）+ 高窗斜射假体积光束；柜台/花盆/金库铁门加接触阴影与碎石弹痕、飘浮灰尘微粒 | 优化银行金库厚重圆钢门与转轮机械细节 |
| **关 04** (`stage=3`) | 围城打援 | 银行外的夜街(`M\|T`) / 水塔货场(`T\|D`) / 装卸仓库(`S`) / 运金船泊位(`W`) | **T4-通透夜战** | 提高夜战可读性（`ambient >= 0.64` + 清晰冷月反射 + 码头两盏暖橙探照/火盆点光）；码头河面增强水波法线与月光/火光倒影；货场木箱堆加接触阴影、焦痕与斜射探照光柱；检查四向 360° 码头背景剪影 | 优化运金船船身与龟田大佐近景外观 |

### 批次 2：第 2 章「同仇敌忾」（`stage = 4, 5, 6, 7`）

| 关 | 名称 | 4 个站点 & 特性 | 光照模板 | 必做视觉与场景改造要点 | 特色资产补强 |
|---|---|---|---|---|---|
| **关 05** (`stage=4`) | 血浓于水 | 中国银行卸货口(`T`) / 银行侧街(`D\|B`) / 据点外巷(`B\|S`) / 据点箱阵(`T`) | **T1**（明亮午后） | 补齐 360° 建筑漏空；据点入口增补沙袋掩体、木拒马、弹壳、墙面弹孔与燃烧货箱黑烟柱；箱阵站强化接触阴影与尘光束 | — |
| **关 06** (`stage=5`) | 亡羊补牢 | 跑马场屋顶 / 路口机枪阵地(`G\|M`) / 跑马场看台(`M\|S`) / 会所门前(`H`) | **T1**（明亮午后） | 屋顶站（`beat=0`）重点检查四周城市天际线剪影与远景黑烟柱，消除屋顶边缘空旷感；看台与会所门前增加战损栏杆、碎瓦堆、接触阴影与暖尘光束 | 升级 **马克沁二四式重机枪**（`BuildHeavyGun` 水冷筒散热肋、帆布弹链、三角架细节） |
| **关 07** (`stage=6`) | 犁庭扫穴 | 工厂街口(`M\|T`) / 基地外墙(`D\|S`) / 第一处押送点(`H`) / 基地装车区(`H\|T\|B`) | **T2**（亮阴云工业） | 强化工业红砖厂房 + 锈蚀铁皮 PBR（复用 `rusty_metal_02`）；增补铁丝网围栏、厂区烟囱黑烟、焦黑油渍与两处燃烧废料火光 | 升级 **捷克 ZB-26 轻机枪**（`BuildMachineGun` 曲面枪托、散热片枪管、提把与顶部弹匣倒角） |
| **关 08** (`stage=7`) | 力挽狂澜 | 教堂近路(`B`) / 教堂侧门(`C`) / 礼拜堂内(`H\|S`) / 教堂外广场(`S`) | 室外 **T2** / `beat=2` **T4-室内** | 礼拜堂（`beat=2`）必须重点出彩：高窗斜射金色假体积圣光束 + 2 盏暖光点光源 + 破碎长椅/砖渣/接触阴影；教堂外广场封堵 360° 视野并做焦黑弹坑迎战双装甲车 | 升级 **巴祖卡火箭筒**（`BuildRocket` 金属筒身、防盾、瞄具、尾喷口）与 **敌方装甲车**（`BuildVehicle` 真实斜甲/车轮/炮塔旧化材质） |

### 批次 3：第 3 章「群魔乱舞」（`stage = 8, 9, 10, 11`）

| 关 | 名称 | 4 个站点 & 特性 | 光照模板 | 必做视觉与场景改造要点 | 特色资产补强 |
|---|---|---|---|---|---|
| **关 09** (`stage=8`) | 咽喉要道 | 苏州河岸(`W\|B`) / 白渡桥桥头(`M\|G`) / 桥面桁架(`D\|M`) / 桥外防御工事(`G\|S`) | **T2**（亮阴云河风） | 标志性外白渡桥钢桁架用真实锈铁 PBR + 桥面接触阴影 + 桥头沙袋阵地与燃烧弹坑 + 苏州河面反光与远景上海建筑剪影；检查 `beat=0..3` 左右两岸无漏空 | 装甲目标爆炸视觉放大 |
| **关 10** (`stage=9`) | 耀武扬威 | 使馆区入口(`T\|B`) / 使馆园亭(`C`) / 灰楼街口(`D\|B`) / 使馆门楼(`S`) | **T1**（明亮午后） | 西式使馆砖石/铁艺栅栏用真实扫描石材与铸铁 PBR；园亭区引入真实草地/泥土 PBR；门楼区强化石拱门焦痕、沙袋拒马与燃烧残骸 | — |
| **关 11** (`stage=10`) | 不动如山 | 民宅外街(`M\|T`) / 民宅小门(`C`) / 浪人内院(`S`) / 练武台 | **T1**（明亮午后） | 民宅巷道封堵漏空；内院与练武台加木地板真实扫描 PBR、灯笼暖光、落尘光束与接触阴影，配合已修复的弧形军刀和 150° 劈砍动画 | 精细化三名 `SwordMaster` 双刀外观与道服层次 |
| **关 12** (`stage=11`) | 魅影重重 | 俱乐部门口(`C`) / 俱乐部花园(`T`) / 浴室与实验房(`L\|S`) / 俱乐部广场(`L`) | 室外 **T2** / `beat=2` **T4-室内** | 浴室与实验房（`beat=2`）引入真实脏污瓷砖/水泥 PBR，配冷绿/暖黄双无阴影点光源与雾气层次（保证清晰不黑！）；广场增加碎石弹坑与燃烧烟柱 | 精修 `BioSoldier`/`BioLeader` 防毒面具与背罐质感 |

### 批次 4：第 4 章「独力回天」（`stage = 12, 13, 14, 15`）

| 关 | 名称 | 4 个站点 & 特性 | 光照模板 | 必做视觉与场景改造要点 | 特色资产补强 |
|---|---|---|---|---|---|
| **关 13** (`stage=12`) | 风驰电掣 | 追击起点(`B`) / 登车街口(`R`) / 沿街追逐(`R\|M\|B`) / 车队交汇口(`R\|T\|B`) | **T3**（明亮金橙黄昏） | 升级 `TruckDeck()` 卡车车厢木板/铁栏杆细节与接触阴影；沿街布置高密度战火废墟、燃烧路障与长斜影，让车战追逐有强烈速度与电影感 | — |
| **关 14** (`stage=13`) | 伊贺上忍 | 小镇街口(`C\|M`) / 街角机枪位(`G\|M`) / 小镇后巷(`S`) / 忍者阵地(`G`) | **T1**（明亮午后） | 江南小镇石板路/粉墙黛瓦用真实扫描抹灰与砖瓦 PBR；封堵小镇后巷远景漏空，增补木推车/瓦砾/沙袋阵地与烟尘光束 | 精修忍者面罩、苦无/飞镖反光与伊藤鬼佐视觉辨识度 |
| **关 15** (`stage=14`) | 九死一生 | 司令部池边(`T`) / 司令部高台(`D`) / 长廊防御工事(`G\|S`) / 司令部广场(`G\|S`) | **T2**（大战场决战） | 池岸水面反光 + 高台石阶接触阴影 + 长廊廊柱光束与焦黑弹痕 + 司令部广场 360° 宏伟背景建筑与远景多处浓烟柱 | **重点升级 97 式坦克**（`BuildVehicle` 倾斜装甲、炮塔细节、履带/负重轮真实金属泥污 PBR、开火炮口焰与击毁浓烟残骸） |
| **关 16** (`stage=15`) | 国士无双 | 官邸门前(`T`) / 官邸前庭(`D`) / 官邸回廊(`S`) / 内庭与官邸里间(`F`) | 室外 **T3**（残阳终战）/ 决斗和室 **T4-室内** | 官邸前庭与回廊用真实木石 PBR + 庭院灯笼暖光 + 战斗焦痕；**`FinalDuelChamber`（和室）**：保留榻榻米不被室外铺石覆盖，增加障子门柔光透射感、暖灯点光与接触阴影，让终战决斗仪式感拉满 | 精修服部千军红衣首领与长谷川清军官制服/决斗手枪细节 |

---

## 六、强制验证流程与目检标准（严禁跳过）

### 每完成 1 个章节批次，执行以下快速验证 + 目检：
```sh
UNITY=/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity
PROJ=/Users/bytedance/hub/shanghai-vr/unity-project

# 1. 重建主场景
"$UNITY" -batchmode -nographics -quit -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildMainScene \
  -logFile /tmp/shanghai-vr-batch-scene.log

# 2. 跑模拟规则（797,925 断言）与场景结构审计
"$UNITY" -batchmode -nographics -quit -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRSimulationChecks.Validate \
  -logFile /tmp/shanghai-vr-batch-sim.log

"$UNITY" -batchmode -nographics -quit -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.ValidateScene \
  -logFile /tmp/shanghai-vr-batch-validate.log

# 3. 抓取桌面 URP 真实渲染图（注意：不加 -nographics，不加 -quit）
SHANGHAI_VR_CHECKS_OUTPUT=/tmp/shanghai-vr-batch-qa \
"$UNITY" -batchmode -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunGraphicsChecks \
  -logFile /tmp/shanghai-vr-batch-graphics.log
```

### 强制图片目检清单（用图像读取工具逐张核查 `/tmp/shanghai-vr-batch-qa/evidence/`）：
- **本批次全部 `route-XX-1.png` ~ `route-XX-4.png`**
- **本批次 `chapter-X-view-90.png` / `180.png` / `270.png`**
- **本批次升级的 `weapon-*.png` 与 `final-duel-room.png`（第 4 章）**
- 逐张核查 5 项硬指标：
  1. **亮度通透**：画面清晰可读，无大面积死黑或惨白过曝；
  2. **360° 无漏空**：正前及 90°/180°/270° 无灰白/天空穿帮缺口；
  3. **零错位穿帮**：无悬空光晕球、无贴片 Z-fighting、无遮挡中央准心与射界；
  4. **地标清晰**：银行、码头、跑马场、教堂、白渡桥、使馆、民宅、俱乐部、司令部、官邸和室各有鲜明视觉辨识度；
  5. **和室保护**：`final-duel-room.png` 榻榻米清晰可见，未被室外地面覆盖。

### 全部 4 章完成后的最终交付门禁：
```sh
# 4. PlayMode 全量物理/交互/骨骼爆头/HUD/存档验收（不加 -quit）
SHANGHAI_VR_CHECKS_OUTPUT=/tmp/shanghai-vr-final-runtime \
"$UNITY" -batchmode -nographics -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks \
  -logFile /tmp/shanghai-vr-final-runtime.log

# 5. 完整物理战役通关验证（可选但推荐，16 关 64 站点全流程物理跑通）
SHANGHAI_VR_CHECKS_OUTPUT=/tmp/shanghai-vr-final-campaign \
"$UNITY" -batchmode -nographics -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunCampaignChecks \
  -logFile /tmp/shanghai-vr-final-campaign.log

# 6. 无头冷建 PICO 4 Ultra ARM64 APK 并校验产物
"$UNITY" -batchmode -nographics -quit -buildTarget Android -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch \
  -logFile /tmp/shanghai-vr-final-apk.log

python3 /Users/bytedance/hub/shanghai-vr/scripts/verify-apk.py \
  /Users/bytedance/hub/shanghai-vr/build-apk/shanghai-vr-pico4u.apk
python3 /Users/bytedance/hub/shanghai-vr/scripts/test-verify-apk.py
git diff --check -- '*.cs' '*.shader' '*.py'
```

---

## 七、可直接发给下一位 Agent 的启动提示词

```text
请先完整阅读仓库根目录的 CAMPAIGN_AAA_HANDOFF.md 和 STAGE1_AAA_OVERHAUL.md。
第 1 关「黄浦小巷」已经完成明亮《战地 1》级 3A 改造作为标杆。
请你严格遵守 CAMPAIGN_AAA_HANDOFF.md 中的八条工程铁律与四套光照模板，按批次（先第 1 章剩余关 02–04，再第 2 章、第 3 章、第 4 章）把剩余第 2–16 关（60 个站点）以及狙击步枪/ZB-26/火箭筒/重机枪/装甲车/97式坦克全部拉齐到第 1 关的画面与细节标准。
每完成一个批次必须重建场景、跑通 SimulationChecks + ValidateScene + RunGraphicsChecks，并亲自读取渲染截图排查暗黑、漏空、错位与穿帮后再继续下一批次。全部完成后跑通 RunPlayModeChecks、BuildAllBatch 和 verify-apk.py，更新文档并提交推送。
```
