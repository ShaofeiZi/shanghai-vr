# 全战役 3A 写实改造与交付记录

日期：2026-12-15。基线为 `351b55a` 的第 1 关「黄浦小巷」重塑；本轮扩展至 **16 关 / 64 站点**，并升级全部后续解锁武器、装甲车、九七式中战车与精英敌兵。目标平台保持 **Unity 2022.3.55f1 + URP + OpenXR + Vulkan ARM64 / PICO 4 Ultra**。

## 改造范围

### 第 1 章：银行、金库与夜码头（关 02–04）

- 银行后街、门廊和街角补充烧毁轿车、散落石件、缝线沙袋、木铁拒马、弹坑和建筑接触阴影。
- 银行大厅、柜台、楼梯与金库改用 Poly Haven CC0 摄影扫描大理石；补充双吊灯、窗口尘光、柜台破损和金库径向锁栓、转轮握柄等机械细节。
- 夜码头使用冷蓝月光与少量远处火光，保留明亮轮廓和冷暖对比；补足系缆桩、盘绳、河岸远处建筑、水面法线、仓库山墙封堵和两盏无阴影暖光。

### 第 2 章：据点、跑马场、工厂与教堂（关 05–08）

- 据点与卸货区增加分层沙袋、弹壳、焦痕、废料火光、碎石和 360° 城市 backing。
- 跑马场屋顶补足下方街区与天际线；看台、栏杆、记分牌和破损帆布增强地标辨识度。
- 工厂增加铆接接收罐、金属箍、蒸汽管道、张紧铁丝和烟囱战烟，使用锈蚀铸铁与湿润铺路扫描材质。
- 礼拜堂保留完整中殿结构，增加彩色玻璃、破碎长椅、高窗光束与双暖灯；外部广场补充防御工事和装甲战损氛围。
- 解锁武器完成程序化精细模型：毛瑟狙击步枪、ZB-26、巴祖卡与马克沁二四式。

### 第 3 章：白渡桥、使馆、民宅与实验室（关 09–12）

- 白渡桥补齐桁架角板、铆钉、斜撑与桥头沙袋，河岸两侧和远景建筑保持连续。
- 使馆区增加铸铁栅栏尖饰、石柱帽、园亭、草地/泥土 PBR 与庭院石质收边。
- 民宅内院和练武台使用真实旧木地板，增加灯笼、刀架、鞘与缠绳刀柄等近景细节。
- 实验室改用脏污瓷砖扫描材质，增加标本罐、金属容器、观察窗与管线；冷绿/暖黄双点光保证可读性。
- 生化兵补齐防毒面具、滤罐、软管、背架与分层防护；双刀剑客增加道服、绑带、刀鞘与弧形刀刃。

### 第 4 章：追击、小镇、司令部与官邸（关 13–16）

- 黄昏追击使用较低角度暖阳；车厢补齐独立旧木板、螺栓、板缝和上沿铁栏，道路两侧增加飞散木板、下垂电线与路障。
- 江南小镇增加瓦顶、木制手推车、车轮辐条与沙袋阵地。
- 司令部补足宏伟建筑 backing、柱础、破损旗帜、长廊防御工事和池岸反射；九七式中战车具有倾斜装甲、独立炮塔、57 mm 炮、闭合履带、负重轮与泥污细节。
- 官邸前庭、回廊增加木石与障子细节；最终和室使用真实编织榻榻米 PBR、障子竖格、矮桌接触阴影和双暖灯。原有 `TatamiFloor` 及其碰撞面保持原高，不在最终站铺设室外路面。

## 共享武器与角色

- **毛瑟狙击步枪**：连续曲面胡桃木枪托、阶梯枪管、机匣与螺栓、开放式瞄具筒、镀膜曲面镜片、调节旋钮和安装环。
- **ZB-26**：曲面枪托、顶部倒角弹匣、开放提把、合并散热片、导气结构与两脚架。
- **巴祖卡**：24 段空心金属筒、尾喷口、加强环、曲面防盾、偏置表尺/觇孔与触发导线。
- **马克沁**：水冷筒与九道散热肋、注水盖、蒸汽管、下垂帆布弹链、弹药箱、握把和带撑杆三脚架。
- **装甲车 / 九七式**：斜甲、炮塔、舱盖、观察缝、铆钉、工具、排气、泥污；区分三轴车轮与闭合履带结构。
- 所有武器保留原装备根节点、`MuzzlePoint` 与握持方向；角色保留骨骼锚点、动画和 `Tick()` 首行 `RestorePose()`。

## 工程约束与自动化

- 不烘焙 Lightmap；不添加 `ParticleSystemRenderer`。烟尘、光束、火星和尘埃均为 `MeshFilter + MeshRenderer`，使用立体安全的 `WarAtmosphereUnlit`。
- 每站最多两盏无阴影附加点光、两束假体积光、六个动态烟层、16 个新增动态尘粒/火星；不开启深度/不透明纹理拷贝、SSAO、SSR、DoF 或重 Bloom。
- 新增 `CampaignAAASlice` 全部为视觉几何，结构门禁禁止该层出现任何 Collider；战斗走廊、玩家地面与 `GetCoverPositions` 坐标不变。
- 四套照明模板分别覆盖明亮午后、亮阴云、金橙黄昏和通透夜战/暖光室内。阴天天空、湿地反射和木材介质参数经过实图校正，避免死黑与惨白高光。
- `ValidateScene` 新增 Lightmap/粒子禁令、附加光/阴影、光束、烟尘和新增层碰撞预算检查。
- `RunGraphicsChecks` 保留全部站点、各章三向环视、全武器与和室抓图，新增装甲车和九七式近景；站点/环视/载具/和室图像同时检查空白、错误 Shader、平均亮度、近黑和过曝比例。

## CC0 资产

新增扫描材质均来自 [Poly Haven](https://polyhaven.com/)：`marble_01`、`dirty_tiles`、`old_wood_floor`、`grass_path_2`、`grey_roof_tiles`、`tatami_mat`；新增天空为 `kloofendal_overcast_puresky` 与 `industrial_sunset_02_puresky`。获取、色调与 ORM 打包流程见 [fetch_polyhaven_pbr.py](art-source/fetch_polyhaven_pbr.py)，夜战天空由 [generate_war_skybox.py](art-source/generate_war_skybox.py) 可复现。

## 最终验证与产物

全部交付门禁已在同一最终代码/场景上执行并通过：

| 门禁 | 最终结果 |
|---|---|
| `ShanghaiVRRegressionChecks.Validate` | **PASS** |
| `ShanghaiVRSimulationChecks.Validate` | **PASS**，792,008 条断言 |
| `ShanghaiVRReleaseChecks.ValidateScene` | **PASS**，16 关 64 站、15 GLB、网格不可读、无 Lightmap/ParticleSystemRenderer、美术预算与和室保护 |
| `ShanghaiVRReleaseChecks.RunPlayModeChecks` | **PASS**，实际射击、薄墙拦截、蹲姿骨骼爆头、独立手雷、HUD、暂停/存档/生命周期 |
| `ShanghaiVRReleaseChecks.RunCampaignChecks` | **PASS**，16 关 64 站贯通；362 批增援、13 次实物补给、9 处破坏、7/7 护送、22 处运载物位移、室内决斗完成，完成位 65535 |
| `ShanghaiVRReleaseChecks.RunGraphicsChecks` | **PASS**，120 张 1280×720 URP 实图；79 张曝光计量帧全部通过 |
| `ShanghaiVRBuilderMenu.BuildAllBatch` | **PASS**，无头冷建 Android ARM64 + IL2CPP + Vulkan + OpenXR APK |
| `scripts/verify-apk.py` | **PASS**，包结构与 ARM64 OpenXR/Unity/IL2CPP 原生库完整 |
| `scripts/test-verify-apk.py` | **PASS**，6/6 单元测试 |
| `git diff --check -- '*.cs' '*.shader' '*.py'` | **PASS** |

最终 64 站平均亮度（0–255）为：第 1 章 **96.0**、第 2 章 **109.3**、第 3 章 **114.3**、第 4 章 **110.2**；最低单站为夜仓库 **63.8**。79 张计量帧的最大近黑比例为 **2.1%**，最大过曝比例为 **4.4%**，均低于验收上限。

> **断言计数说明**：交接文档写有 797,925 条，但基线 `351b55a` 在本机复跑即为 **792,008**。本轮没有修改 `GameSimulation.cs` 或 `ShanghaiVRSimulationChecks.cs`，最终日志仍为 792,008；未通过删除、跳过或放宽断言来凑数。

### APK

- 路径：`build-apk/shanghai-vr-pico4u.apk`（本地构建产物，按仓库规则不入 Git）
- 大小：**197,088,200 字节**
- SHA-256：**`f3d1cec4fdbef3aa7422669204293ed263151da457e811e43bb76a5e4bb888ed`**
- 配置：**1.4.3 / versionCode 9 / ARM64 / IL2CPP / Vulkan / OpenXR / ASTC**

### 代表截图

| 内容 | 文件 |
|---|---|
| 第 1 章同机位前后对比 | [campaign-chapter1-before-after.jpg](screenshots/campaign-chapter1-before-after.jpg) |
| 第 2 章同机位前后对比 | [campaign-chapter2-before-after.jpg](screenshots/campaign-chapter2-before-after.jpg) |
| 第 3 章同机位前后对比 | [campaign-chapter3-before-after.jpg](screenshots/campaign-chapter3-before-after.jpg) |
| 第 4 章和室同机位前后对比 | [campaign-chapter4-before-after.jpg](screenshots/campaign-chapter4-before-after.jpg) |
| 四把解锁武器前后对比 | [campaign-weapons-before-after.jpg](screenshots/campaign-weapons-before-after.jpg) |
| 装甲车近景 | [campaign-armored-car.png](screenshots/campaign-armored-car.png) |
| 九七式中战车近景 | [campaign-type97-chi-ha.png](screenshots/campaign-type97-chi-ha.png) |
| 最终和室 | [campaign-final-duel.png](screenshots/campaign-final-duel.png) |

### 仍需真机复核

本轮未连接 PICO 4 Ultra。双目观感、72/90 FPS 帧时间与热稳定性、真实控制器采样、Floor tracking、长时间运行内存/温度和实际 APK 安装升级仍需在设备上复核。桌面 URP 截图、无头物理贯通和 APK 结构校验不能替代这些真机项目。
