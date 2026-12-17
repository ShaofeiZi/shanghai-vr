# 1.4.16 / build 22 快速修复结果（Gemini 源码侧）

- **版本变更**：`1.4.15 (versionCode 21)` → `1.4.16 (versionCode 22)`
- **是否改动玩法规则**：**否**（仅涉及视觉表现、HUD 锚点、场景静态轿车摆放、近眼警示线裁剪、角色骨骼姿态、V09 几何断言及版本号，未改动任何玩法逻辑、碰撞体、伤害/分数或敌人兵种）。
- **已有测试适配**：在 `ShanghaiVRReleaseChecks.Graphics.cs` 的 `GraphicsRound20Evidence` V09 段新增真实线段到眼睛最短距离几何断言 `minWarnEyeSegDist >= 1.35f - 0.02f`，完整保留原 `activeWarnLines > 0` 真实投弹断言及全部 Round 17/19/20/21/22 校验。
- **执行边界**：未启动 Unity、未执行构建、未提交或重置 Git、未读取 `.env`。所有修改的 C# 文件已通过静态括号配平检查，线段-球二次方程裁剪与圆盘叉积绕序已通过数值校验。

---

## 一、实际修改文件与函数

1. `unity-project/ProjectSettings/ProjectSettings.asset`
   - `bundleVersion`: `1.4.15` → `1.4.16`
   - `AndroidBundleVersionCode`: `21` → `22`
2. `unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs`
   - `ConfigurePlayerSettings`: `PlayerSettings.bundleVersion = "1.4.16"`，`PlayerSettings.Android.bundleVersionCode = 22`
3. `unity-project/Assets/ShanghaiVR/Scripts/ShanghaiWeaponVisuals.cs`
   - `BuildRifle`：用 28 段圆形盘网格替代方形 `Quad` 作为 `Ocular lens`，直径锁定 `0.0296m`（严格位于 `0.030m` 目镜金属内圈之内）。
   - `CreateCircularDiscMesh`：28 段圆盘网格，三角索引 `(0, next, i + 1)` 经叉积验证 `Cross(v[next] - v[0], v[i+1] - v[0]) = (0, 0, -sin(dTheta))`（面向 `-Z` 玩家视线，与 Unity `PrimitiveType.Quad` 的 `(0, 2, 3)` 叉积同号，不会被背面剔除），纳入 `_meshes` 随 `Dispose()` 释放。
   - `SetScopeActive`：移除 ADS 时把 `_scopeOcular` 放大至 `0.095m`、把 `_scopeReticle` 放大至 `2.5x` 的溢出逻辑，保持 `targetFov = 6.5f` 与实时 `_scopeCamera` 画面有效。
4. `unity-project/Assets/ShanghaiVR/Scripts/ShanghaiVRHud.cs`
   - `BuildHud`：将 `_statusHud`（波次/状态牌）移至视口右上方 `(0.28f, 0.21f, 0.78f)`、旋转 `(-10f, 18f, 0f)`，避开右手武器遮挡；将 `_feedback` 提示条挂在状态牌正下方 `(0, -68, 0)`。保留 `_wrist`（近侧弹药牌）和 `_grenadeWrist`（左手手雷牌）不动。
   - `ObserveStory`：将世界锁定简报牌 `_story` 抬高至 `+ Vector3.up * 0.20f`（左偏 `0.74f`），避开枪械与左手手雷牌遮挡。
5. `unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.Architecture.cs`
   - `case 0`：`Car(stage, -7.6f, 7f, 170f)` → `Car(stage, 6.4f, 7f, 175f)`，彻底消除 `TimberGallery` 廊柱（`x = -7.0`）穿车顶与左侧人行道木箱穿车身；位于战斗走廊（`x ±4.6, z -8..-36`）外侧，保留轿车碰撞体。
   - 同步排查全战役其余 12 处 `Car(...)`，微调 3 处过紧/穿立面或柱廊位置：`case 4`（`8f -> 7.4f`）、`case 38`（`8f, -31f, 25f -> 6.6f, -31f, 15f`）、`case 39`（`10f, 13f, 90f -> 7.4f, 13f, 0f`，避开 `Colonnade` `x = 10.65` 石柱）。
6. `unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCombatEffects.cs`
   - `Warning` / `AppendWarningPoint` / `CommitWarningChain`：改为**线段-球二次方程精确求交裁剪**（安全球半径 `R = 1.35m`），处理两端点均在球外但线段穿球（如 `(-2,0,0)->(2,0,0)`）及多次进出球场景；遇到球内开区间 `(t0, t1)` 立即截断提交当前链，绝不跨球内桥接，仅在单个 `LineRenderer` 中保留最长连续球外弧段（等长时优先落点侧），同时始终保留 `_landingRings` 落点环。
   - `CreateStarFlashMesh`：收敛星形枪口焰叶片比例（宽 `0.55f -> 0.34f`、长 `1.0f -> 0.85f`）。
7. `unity-project/Assets/ShanghaiVR/Scripts/ShanghaiEnemyVisuals.cs`
   - `ApplyPose`（士兵下蹲）：将下蹲重心下沉由 `0.53f` 调整为 `0.34f`、大腿旋转由 `-58f` 调整为 `-42f`、小腿旋转由 `108f` 调整为 `78f`，缓解过度折曲导致的腿部畸变；不改动碰撞体与 `ComputeBootLowestY()` 贴地约束。
   - `ApplyPose`（忍者 T-pose）：排查 `ninja.glb` 确认其骨骼绑定为水平 `±X` T-pose（区别于 `ronin.glb` 的 A-pose），在 `BladeUser` 分支内为 `Ninja` 增加独立手臂旋转（通过 Z 轴 roll 下垂手臂、Y 轴 yaw 前收并屈肘，覆盖戒备/蓄力/斩击全状态），不影响浪人/剑豪/刀军官。
8. `unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRReleaseChecks.Graphics.cs`
   - `GraphicsRound20Evidence`（V09）：对全部活动 `_warnings` 线段逐段计算点到线段最短距离 `minWarnEyeSegDist`，新增 `Require(minWarnEyeSegDist >= 1.35f - 0.02f, ...)` 真实几何断言，并在 `Note` 中同时输出 `minEyeSegDist`，保留原 `activeWarnLines > 0` 真实投弹断言。

---

## 二、已修复项与未修复保留项

### 已修复项
- **瞄准镜边界溢出**（`S084`/`S081`）：圆形目镜盘（叉积验证面向 `-Z`）严格限定在金属镜框内，保留 6.5° 放大与准星。
- **HUD 遮挡**（`S131`/`S132`、`S222`/`S224`）：右上状态牌与上方简报牌避开武器及左手手雷牌遮挡。
- **静态轿车穿柱/穿箱**（`S126`/`S011`、`S215`/`S216` 及 `case 4/38/39`）：轿车移至开阔路侧，保留掩体碰撞与走廊空间。
- **近眼警示红条**（`S089`/`S080`/`S209`）：线段-球二次方程精确裁剪至 `1.35m` 外且单链不跨球桥接，保留落点环，并接入 V09 线段距离断言。
- **忍者 T-pose**（`S207`/`S208`）：针对 `ninja.glb` 水平 T-pose 骨骼补充 Z-roll / Y-yaw 戒备与挥砍姿态。
- **士兵下蹲腿部畸变**（`S067`/`S070`）：缓和下蹲幅度与膝部折角，保留贴地检测。
- **星形枪口焰微调**（附带小修）：收敛枪口焰星形叶片尺寸。

### 如实保留未小改项
1. **相机与手雷前臂黑色椭圆截面**（`S220`/`S221`）：经查 `player-hands.glb`，该深色椭圆截面烘焙在 `RightHand_CameraPose` / `RightHand_GunPose` 前臂截断网格本身；仅靠代码平移手部会导致手指脱离相机机身或手雷木柄，需在后续美术资产侧修整 `player-hands.glb`。
2. **浪人握刀角度**（`S064`–`S066`）：`Enemy_Katana` 挂在 `Hand_R/WeaponMount` 且受 `GraphicsRound20Evidence` 的 `bladeDist <= 0.16f` 强约束；在无 Unity 实时视口预览的情况下盲调欧拉角/偏移存在破坏距离断言或穿胸风险，保留至 Unity 联调时微调。
3. **未实证运行态项**（载具死亡无残骸、坦克未出、军官压制 AI）：按本次范围要求未触碰。

---

## 三、主线程 Unity 验证与出包建议验收点

- **重点校验方法**：
  - `GraphicsRound17Evidence`、`GraphicsRound19Evidence`、`GraphicsRound20Evidence`（含新增 V09 `minEyeSegDist >= 1.33m` 断言）、`GraphicsRound21GameplayHudEvidence`、`GraphicsRound22Evidence`
- **重点验收截图**：
  - 瞄准镜：`r20-scope-off`、`r20-scope-on`、`r20-scope-aim-target`、`r20-scope-camera-zoom`
  - 近眼红条：`r20-v09-grenade-warning-near-eye`（确认 `activeLines > 0` 且 `minEyeSegDist >= 1.33m`）
  - 下蹲贴地：`r20-crouch-ground-standing` / `crouching` / `restored`、`r20-crouch-deck-crouching`
  - HUD 无遮挡：`r21-hud-s0b1-supply-progress`、`r21-hud-squad-arrival`、`r21-hud-tactical-interrupt`、`r22-hud-officer-cue`、`hud-r19-notice-start`、Stage 0 Beat 0 简报牌
  - 场景与角色：重建场景后的 Stage 0 Beat 0 静态轿车、忍者遭遇帧
