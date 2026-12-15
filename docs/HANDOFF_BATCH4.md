# 《血战上海滩 VR》第四批交接文档（Handoff）

**仓库路径**：`/Users/bytedance/hub/shanghai-vr`  
**目标平台**：PICO 4 Ultra 一体机（`Unity 2022.3.55f1`, URP `14.0.11`, OpenXR `1.13.0`, Vulkan, Linear, ARM64 IL2CPP, ASTC）  
**当前 Git 基线**：`origin/main` 已推送至 **`1a37f92`**（含全套 8 个 3A 骨骼角色、Batch 1–3 全部已验收功能：3A 双手 4 套独立手势、44.1 kHz 实感音效、3D 空间音频、抛壳、枪口青烟、细密 3D 雨幕、闪电、360° 受击方位红弧、官邸拔枪慢动作、4 张民国章节电影海报）。

---

## 一、第四批已完成落盘的全部内容（本地未提交工作区，0 冲突）

所有第四批资产打包与代码接线均已就位，**仅差执行 Unity 重建、全套校验、截图目视复查、提交推送与出 APK**：

1. **6 把第一人称 3A 二战武器（`weapons-kit.glb`）**
   - 脚本：[import_external_weapons.py](file:///Users/bytedance/hub/shanghai-vr/art-source/scripts/import_external_weapons.py)
   - 输出：`assets/models/items/weapons-kit.glb` & `unity-project/Assets/ShanghaiVR/Models/items/weapons-kit.glb`（4.4 MB，7 材质，21 张 1024px 外部 PBR PNG 位于 `unity-project/Assets/ShanghaiVR/Textures/items/ext/ExtWep_*.png`）
   - 节点：`Weapon_Pistol`（毛瑟 C96 去枪套）、`Weapon_Rifle`（98k）、`Weapon_MachineGun`（顶置弹匣轻机枪）、`Weapon_Rocket`（巴祖卡）、`Weapon_HeavyGun`（马克沁减面至 10k 面）、`Weapon_Grenade`（M24 手榴弹）
   - 运行时接入：[ShanghaiWeaponVisuals.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs)

2. **5 套 3A 战场载具 + 敌军三八大盖/武士刀（`vehicles-kit.glb`）**
   - 脚本与清单：[import_external_vehicles.py](file:///Users/bytedance/hub/shanghai-vr/art-source/scripts/import_external_vehicles.py)、[external_vehicles_meta.json](file:///Users/bytedance/hub/shanghai-vr/art-source/external_vehicles_meta.json)
   - 输出：`assets/models/props/vehicles-kit.glb` & `unity-project/Assets/ShanghaiVR/Models/props/vehicles-kit.glb`（6.6 MB，56,922 总面数，16 材质，外部 PBR PNG 位于 `unity-project/Assets/ShanghaiVR/Textures/props/ext/ExtVeh_*.png`）
   - 节点：`Vehicle_Tank`、`Vehicle_ArmoredCar`、`Vehicle_Truck`、`Vehicle_Motorbike`、`Vehicle_Gunboat`、`Enemy_Arisaka`、`Enemy_Katana`
   - 运行时接入：[ShanghaiEnemyVisuals.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs)、[ShanghaiRouteEncounter.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiRouteEncounter.cs)

3. **环境大升级 ①：世界坐标去平铺建筑着色器**
   - 文件：[ShanghaiBuildingLit.shader](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Resources/ShanghaiVR/ShanghaiBuildingLit.shader)（`Shader "ShanghaiVR/BuildingLit"`，URP 14.0.11 Single-Pass Instanced 立体渲染兼容，含世界坐标两层宏观风化、雨水竖痕、墙脚 1.45m 返潮发暗，完全兼容 glTFast ORM 通道 `R=AO/G=Rough/B=Metal`）

4. **环境大升级 ②：1937 老上海外滩天际线、立体立面、室内精装与霓虹招牌**
   - [ShanghaiVRCampaignArt.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRCampaignArt.cs)：室外尽头远景天际线（28m 江海关钟楼、26m 沙逊大厦铜绿尖顶、水塔、红砖烟囱、层次屋顶）、射线贴墙铸铁小阳台/商铺遮雨棚/落水管、汇丰银行胡桃木护墙板与吊灯晕、教堂木桁架。
   - [ShanghaiPeriodSigns.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiPeriodSigns.cs)：暖金/暗红复古霓虹边框灯管 + 铁艺卷草支架（刚已顺手修好第 145 行 `Block`→`Part` 编译报错）。

5. **统一接线已完成**
   - [ShanghaiVRBuilderMenu.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs)：已把 `models.Length` 更新为 **23**，`PrepareKitPrefab` 预制 `weapons-kit` / `vehicles-kit`，`GetSharedMaterial` 自动按前缀绑定 `ExtWep_*`（`items/ext/`）和 `ExtVeh_*`（`props/ext/`）外部 PNG，并把 `GreyBrick`/`RedBrick`/`AgedPlaster`/`StoneTrim`/`SidewalkSlab` 切至 `ShanghaiBuildingLit.shader`。
   - [VRPlayerController.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs)：`Start()` 注入 `ShanghaiEnemyVisuals.VehiclesKitTemplate = VehiclesKit` 与 `new ShanghaiWeaponVisuals(..., WeaponsKit)`。
   - [ShanghaiVRReleaseChecks.cs](file:///Users/bytedance/hub/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRReleaseChecks.cs)：已更新 `models.Length == 23`。

---

## 二、接手 Agent 立即执行的步骤

### Step 1：运行第四批全套 Unity 场景重建与验证（不要给异步检查加 `-quit`！）
```bash
UNITY="/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity"
PROJ="/Users/bytedance/hub/shanghai-vr/unity-project"
OUT="/tmp/shanghai-vr-batch4"
rm -rf "$OUT" && mkdir -p "$OUT"
set -e
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildMainScene -logFile "$OUT/build.log"
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRRegressionChecks.Validate -logFile "$OUT/regression.log"
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRSimulationChecks.Validate -logFile "$OUT/sim.log"
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.ValidateScene -logFile "$OUT/validate.log"
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks -logFile "$OUT/playmode.log"
SHANGHAI_VR_CHECKS_OUTPUT="$OUT" "$UNITY" -batchmode -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunGraphicsChecks -logFile "$OUT/graphics.log"
```

### Step 2：必须逐张目视核查以下截图（位于 `/tmp/shanghai-vr-batch4/evidence/`）
1. **第一人称 6 把 3A 武器握持与朝向**：`weapon-Pistol.png`、`weapon-Rifle.png`、`weapon-MachineGun.png`、`weapon-Rocket.png`、`weapon-HeavyGun.png`、`weapon-Grenade.png`、`left-grenade-held-right-pistol.png`（确认枪口全部朝正前、握把严密贴合 3A 双手、无品红材质/全黑贴图）。
2. **3A 载具与敌兵武器**：`vehicle-type97-chi-ha.png`、`vehicle-armored-car.png`、`route-04-2.png`（运兵卡车）、`route-01-1.png`（步兵三八大盖）、`route-02-2.png`（浪人武士刀）。
3. **环境大升级**：检查墙面是否有紫红 Shader 报错（如 `ShanghaiBuildingLit.shader` 在 Metal/Vulkan 下有编译警告或 UV/亮暗偏差，按实图微调）、检查外滩天际线（钟楼/沙逊大厦）是否自然、检查汇丰银行大厅 `left-grenade-held-right-pistol.png` 护墙板与吊灯晕效果、确认招牌霓虹不穿窗。
4. 如有任何朝向/偏移/缩放/材质瑕疵，直接在对应导入脚本或 C# 里修复并复跑 Step 1 直到所有截图完美无穿帮，然后给用户出对比图确认！

### Step 3：第四批确认无误后的封版交付
1. 清理 `.pyc` / `Assets/XR/Settings/OpenXRPackageSettings.asset` 等无意义噪音（切勿提交 `build-apk/`、`qa-unity*/`、`art-source/external_*`、`Assets/XRI/`）；
2. 构建 PICO 4 Ultra ARM64 IL2CPP APK 并运行校验脚本：
   ```bash
   "$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch -logFile /tmp/shanghai-vr-batch4/apk.log
   python3 scripts/verify-apk.py build-apk/shanghai-vr-pico4u.apk
   python3 scripts/test-verify-apk.py
   ```
3. 更新 `README.md` / CC-BY 开源模型署名，提交并推送到 `origin/main`（注：严禁声称已在真机 PICO 4 Ultra 上实测，明确说明是桌面 Unity URP + APK 静态校验）。

---

## 三、必须牢记的项目硬约束（踩坑备忘）
- **Unity `-nographics` glTFast 贴图坑**：批处理无头模式下 glTFast 内嵌 GLB 贴图会变成损坏的空纹理，**所有新引入 GLB 材质必须导出外部 PNG 并在 `ShanghaiVRBuilderMenu.GetSharedMaterial` 里用 `SetSourceTexture` 绑定**。
- **GLB 数量硬断言**：`ShanghaiVRBuilderMenu.cs` 与 `ShanghaiVRReleaseChecks.cs` 均校验 `models.Length == 23`。
- **场景硬约束**：禁止 `ParticleSystemRenderer`、禁止 Lightmap、静态场景网格导出前必须 `SetCampaignMeshesReadable(false)`。
- **异步 QA 命令**：`RunPlayModeChecks` 与 `RunGraphicsChecks` 严禁加 `-quit` 参数，否则直接抛异常退出。
- **剩余可选后续（第五批）**：详见大清单（双手扶枪稳瞄、真实 98k 光学倍镜、可打爆红油桶连锁清场、战场语音口令、PICO 4 Ultra FFR 注视点渲染 + MSAA 4x）。
