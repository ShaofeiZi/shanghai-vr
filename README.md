# 血战上海滩 · PICO 4 Ultra VR

基于 **Unity 2022.3.55f1 + URP 14.0.11 + OpenXR 1.13.0**（Vulkan / Linear / ARM64 IL2CPP / ASTC）构建的原生 VR 第一人称射击游戏，主工程位于 [`unity-project/`](unity-project/)。

## 核心特性

- **16 关 / 64 站点完整战役**：涵盖黄浦小巷、汇丰银行大厅、新天安堂、外白渡桥、码头与日军司令部等 1937 老上海场景，含世界坐标去平铺风化砖墙着色器（`ShanghaiBuildingLit`）、外滩远景天际线与复古霓虹招牌。
- **写实 3A 武器与载具**：第一人称双手握持毛瑟 C96、Kar98k、ZB-26 轻机枪、巴祖卡、马克沁重机枪与 M24 柄式手榴弹；敌方配置三八大盖、武士刀、九七式坦克、装甲车、运兵卡车、摩托与炮艇。
- **PICO 4 Ultra 原生交互**：完整 6DoF 头手追踪、左手独立取雷投掷、武器后坐力/换弹手感、手柄震动与 3D 空间音效。

## PICO 4 Ultra 操作说明

| 操作 | 手柄输入 |
|---|---|
| 射击 / 拍照 | 右扳机 |
| 换弹 | 左扳机 |
| 切换装备 | 右手 A / 左手 X，或右摇杆上下 |
| 调整准心大小 | 右摇杆左右 |
| 左手独立投雷 | 左握把取雷，挥动后松把投掷（不中断右手射击/换弹） |
| 转向 | 左摇杆左右 |
| 暂停 / 主菜单 | B / Y 短按暂停，长按返回主菜单 |

> 左手状态面板实时显示共享手雷数量与当前状态。

## 工程结构

- `unity-project/`：Unity 2022.3.55f1 主工程（URP / OpenXR 配置与资源）
  - `Assets/ShanghaiVR/Scripts/Core/`（`ShanghaiVR.Core.asmdef`）：纯战役仿真、关卡路线与偏好配置
  - `Assets/ShanghaiVR/Scripts/`（`ShanghaiVR.Runtime.asmdef`）：VR 玩家控制（按职责拆分为 `Input` / `Hands` / `Combat` / `Enemies` / `Projectiles`）、武器/敌人/特效/HUD/空间音频
  - `Assets/ShanghaiVR/Editor/`（`ShanghaiVR.Editor.asmdef`）：场景生成、材质与建筑构建、静态/PlayMode/渲染回归校验与 APK 打包
- `assets/`、`art/`、`art-source/`：GLB 模型、贴图与导入脚本
- `scripts/`：APK 静态校验（`verify-apk.py`、`test-verify-apk.py`）与本地执行脚本（`next.sh`）
- `docs/`：构建、CI、美术与 QA 参考文档

## 构建与校验

详细打包与无线安装步骤见 [unity-project/BUILD_PICO_APK.md](unity-project/BUILD_PICO_APK.md)，CI 配置见 [docs/UNITY_CI.md](docs/UNITY_CI.md)。

```bash
# 构建场景与 PICO 4 Ultra ARM64 IL2CPP APK
Unity -batchmode -nographics -quit -projectPath unity-project \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch

# 静态校验 APK 与单元测试
python3 scripts/verify-apk.py build-apk/shanghai-vr-pico4u.apk
python3 scripts/test-verify-apk.py
```

## 第三方开源 3D 模型署名

- **Mauser Gun C96** — Andriy Shekh ([Sketchfab](https://sketchfab.com/3d-models/mauser-gun-c96-be1e0793a5be47b199e3c97172e371df)), CC-BY-4.0
- **Kar98k Free Model** — Danya ([Sketchfab](https://sketchfab.com/3d-models/kar98k-free-model-e88c90c8e203401fa28e8f4ef03e657f)), CC-BY-4.0
- **Nambu Type 99 Machine Gun** — Alexander Kirby ([Sketchfab](https://sketchfab.com/3d-models/nambu-type-99-machine-gun-82365dfca7d7420bb05fde249c62d44b)), CC-BY-4.0
- **WW2 US Bazooka** — Tactical_Gamer ([Sketchfab](https://sketchfab.com/3d-models/ww2-us-bazooka-6b1d0c8c2f78483d8b398b8d923a8928)), CC-BY-4.0
- **Vicker's Machine gun (ww1)** — Janovich ([Sketchfab](https://sketchfab.com/3d-models/vickers-machine-gun-ww1-fd9943363a5b47128e8a99777d7e70b7)), CC-BY-4.0
- **Stielhandgranate WW2 german grenade** — den4ik4irik ([Sketchfab](https://sketchfab.com/3d-models/stielhandgranate-ww2-german-grenade-2408cf6f9ce7495e9ec7aea83774e8c2)), CC-BY-4.0
- **Type 38 Arisaka rifle** — Snijboer ([Sketchfab](https://sketchfab.com/3d-models/type-38-arisaka-rifle-40d06bd1d25b45e48fb9965c39901b13)), CC-BY-4.0
- **Katana** — KangaroOz 3D ([Sketchfab](https://sketchfab.com/3d-models/katana-6270bc1dff604281b6f66ea588e7da17)), CC-BY-NC-4.0
- **Type 95 Ha-Go** — Jesper Landin ([Sketchfab](https://sketchfab.com/3d-models/type-95-ha-go-9ebd80d2ea12441dae8e41ad695d939d)), CC-BY-4.0
- **Daimler Armoured Car Mark II** — EddyNL ([Sketchfab](https://sketchfab.com/3d-models/daimler-armoured-car-mark-ii-1263c0deebc34b918d973d2fd2ccacbd)), CC-BY-4.0
- **Opel Blitz Truck** — lokeig ([Sketchfab](https://sketchfab.com/3d-models/opel-blitz-truck-9fedd4afac6d400884b90a95451a4835)), CC-BY-NC-4.0
- **Zündapp KS 750** — assg709 ([Sketchfab](https://sketchfab.com/3d-models/zundapp-ks-750-928847ca88d746dfaf27a5e296ef71a1)), CC-BY-4.0
- **Elco 80ft PT** — ThomasBeerens ([Sketchfab](https://sketchfab.com/3d-models/elco-80ft-pt-e759cb35865c480f8db77c91020e8f6c)), CC-BY-NC-4.0
