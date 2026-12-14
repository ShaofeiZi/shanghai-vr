# 第一关「黄浦小巷」3A 写实画面与战斗重塑记录

日期：2026-12-15。目标平台：**PICO 4 Ultra 一体机（Unity 2022.3.55f1 + URP + OpenXR + Vulkan ARM64）**。

本轮围绕开场第一关「黄浦小巷」（`Stage 0`）进行全面重塑，将原画面从“偏暗、程序噪点、硬盒拼接、动作僵硬、固定刷怪、单球爆炸”升级为明亮通透、接近《战地 1》/《烽火十四》写实战争质感的现代 VR 标杆。

![第 1 关「黄浦小巷」前后同机位对比](screenshots/stage1-before-after.jpg)

## 核心改进

### 1. 明亮通透的《战地 1》午后光照 + Poly Haven 真实摄影扫描 PBR
- **真实扫描 PBR 与晴云 HDRI**：新增 [fetch_polyhaven_pbr.py](art-source/fetch_polyhaven_pbr.py)，引入 **Poly Haven CC0** 真实 2K 晴云天空盒（`bf1-daylight-clouds.hdr`）与 15 组 1K 真实摄影扫描贴图（旧灰砖 `brick_4`、红砖抹灰 `plaster_brick_01`、剥落灰浆 `damaged_plaster`、湿青石板 `cobblestone_floor_04`、花岗岩路沿 `cobblestone_02`、深色旧木 `dark_wooden_planks`、军用木箱 `medieval_wood`、粗麻袋 `fabric_pattern_05`、烤蓝枪钢 `metal_plate_02`、胡桃木 `fine_grained_wood`、旧铸铁 `rusty_metal_02`、军服布料 `denim_fabric` / `denim_fabric_03`、旧皮革 `brown_leather`、钢盔金属 `blue_metal_plate`），统一打包为 glTFast `R=AO / G=Roughness / B=Metallic` 并按 Android ASTC 压缩。
- **URP 轻量 ACES 电影调色**：在 `ShanghaiVRBuilderMenu.ConfigureRenderPipeline()` 绑定内置 `PostProcessData`，主相机开启 `renderPostProcessing = true`，并生成全局 `WarFilmicProfile.asset`（仅启用 `ACES Tonemapping` + 明亮 `ColorAdjustments` + 冷暖 `ShadowsMidtonesHighlights` + 极轻 `Vignette`，严禁 Depth/Opaque 纹理拷贝、SSAO、SSR、DoF、重度 Bloom，保证一体机帧率预算）。
- **第 1 关场景与战损叙事**：[ShanghaiVRWarDamageArt.cs](unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRWarDamageArt.cs) + [WarAtmosphereUnlit.shader](unity-project/Assets/ShanghaiVR/Resources/ShanghaiVR/WarAtmosphereUnlit.shader) + [ShanghaiBattleAtmosphere.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiBattleAtmosphere.cs) 封严左前与左转 270° 侧巷漏空，补齐残破石库门角楼与战火天际线、前景掩体侧翼沙袋与弹壳、铁丝网木拒马、碎砖瓦砾堆、贴地接触阴影裙边、墙面焦痕/弹孔、两处无阴影闪烁火光残骸、上升黑烟柱、金色尘光束与 24 颗零 GC 飘浮火星。

### 2. 近景枪械、解剖级手套双手与二战写实敌兵
- **近景毛瑟 C96 驳壳枪 & 汤姆逊冲锋枪**：[ShanghaiWeaponVisuals.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs) 将毛瑟 C96 升级为 16 段光滑曲面胡桃木驳壳握把 + 防滑纹 + 尾环 + 阶梯枪管与八角枪膛 + 游标表尺 + 环形击锤 + 斜角弹仓；[gen_items_chars.py](art-source/scripts/gen_items_chars.py) 将 `smg.glb` 升级至 2,860 面。
- **第一人称双手（`player-hands.glb`，2,596 面）**：粗呢制服袖口 + 做旧手腕绷带 + 缝线露指皮手套 + 三节弯曲关节手指（配套战损皮肤/手套/绷带 PBR 见 [gen_face_and_glove_textures.py](art-source/gen_face_and_glove_textures.py)）。
- **二战敌兵与军官（`soldier.glb` 6,220 面、`officer.glb` 6,040 面）**：重塑褶皱军服立领、口袋铜扣、皮质三联弹药盒与 Y 型背带、帆布背囊与毛毯卷、水壶、刺刀鞘、小腿绑腿与钉底皮靴、九〇式钢盔（带星徽）/ 军官大檐帽、立体眉眼五官，手持武器升级为**三八式步枪配固定刺刀**。

![全新二战敌兵近景与冲锋姿态](screenshots/stage1-enemy-closeup.jpg)

### 3. 修复“持刀射击”与僵硬动作 + 动态多区域刷怪
- **根治持刀射击**：[ShanghaiEnemyVisuals.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs) 接管 `Hand_R` 骨骼，重做弧形军刀并移除 `BladeOfficer` 腹部违和球体和方块五官；[EnemyController.cs](unity-project/Assets/ShanghaiVR/Scripts/EnemyController.cs) 不再对持刀兵播放端枪 `aim` 动画，改为高举蓄力 + 150° 斜下斩击与银色刀光（[VRPlayerController.cs](unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs)）。
- **灵动战斗动画**：重写全部 7 段骨骼动画（大幅冲锋 `walk`、战斗呼吸与瞄准微晃 `aim`、强劲后坐 `fire`、剧烈中弹踉跄 `hit`、屈膝侧翻倒地 `death`），叠加逐人异相实时呼吸与探身动作，并在 `Tick()` 中严格执行 `RestorePose()` 以保证蹲姿骨骼爆头物理 100% 同步。
- **动态刷怪与主动换掩体**：[GameSimulation.cs](unity-project/Assets/ShanghaiVR/Scripts/GameSimulation.cs) 将步兵入场拆分为侧门/骑楼突袭、中段巷道穿插与街尾增援三大区域，射击装填后地面步兵会主动跨街冲刺切换其他掩体（保留确定性种子、屋顶单位高度约束与 792,008 条模拟规则全过）。

### 4. 5 层《战地 1》级爆炸特效与极简暗铜 HUD
- **多阶段零 GC 爆炸系统**：[ShanghaiCombatEffects.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs) 实现瞬时橙红爆炸闪光点光源 + 炽白火核与 3 瓣翻涌火球 + 柔和冲击波扩散环 + 3 团上升黑烟柱 + 10 块带重力弹跳的 3D 焦黑碎屑 + 9 秒焦黑弹坑，以及子弹击墙灰尘溅射与星芒枪口焰。
- **极简旧铜/烟炭小铭牌 HUD**：[ShanghaiVRHud.cs](unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs) 将战斗面板缩小约 40%，改为半透明深烟炭底（`alpha = 0.64`）配做旧暗黄铜四边细框，左手手雷铭牌同步精简，保留全部验收字段与零缺字中文字体。

![5 层爆炸实时渲染效果](screenshots/stage1-explosion.jpg)

## 验证结果与产物

| 检查项 | 结果 |
|---|---|
| `ShanghaiVRRegressionChecks.Validate` + `ShanghaiVRSimulationChecks.Validate` | PASS（792,008 条规则与边界断言全过） |
| `ShanghaiVRReleaseChecks.ValidateScene` | PASS（64 站点、15 GLB、`PostProcessData`、ACES `WarFilmicProfile`、`WarAtmosphereUnlit`、静态网格 `readable = 0`、离线字体 0 缺字） |
| `ShanghaiVRReleaseChecks.RunPlayModeChecks` | PASS（射线同源、蹲姿骨骼爆头还原、左手独立手雷、HUD 双视线与生命周期、连锁爆炸反馈全过） |
| `ShanghaiVRReleaseChecks.RunGraphicsChecks` | PASS（110 张 1280×720 桌面 URP 真实渲染与斜面准心检查全过） |
| `ShanghaiVRBuilderMenu.BuildAllBatch` + `scripts/verify-apk.py` | PASS（ARM64 + IL2CPP + Vulkan + OpenXR，APK `145,694,834` 字节，SHA-256 `f25b0d1f2a626e7f57746b4040ac86544e74c1b87044f1a0a8cf129b7632e90a`） |

> 计数复核：2026-12-15 在基线 `351b55a` 重新执行同一入口，日志为 792,008 条；早期 797,925 记录已据实修正。全战役最终结果见 [CAMPAIGN_AAA_OVERHAUL.md](CAMPAIGN_AAA_OVERHAUL.md)。
>
> 注：本轮验证在未连接 PICO 4 Ultra 真机的情况下于桌面 Unity 2022.3.55f1 与无头 Android 构建完成；双目 72/90 FPS 实测帧时间与真实屏幕观感需在 PICO 4 Ultra 上安装最新 APK 复核。

## 第三方 CC0 资产鸣谢

- 建筑、地面、木材、金属、布料、皮革扫描贴图与晴云 HDRI 来自 [Poly Haven](https://polyhaven.com/)（CC0 1.0 Public Domain），可通过 [fetch_polyhaven_pbr.py](art-source/fetch_polyhaven_pbr.py) 复现。
