# 血战上海滩 · PICO 4 Ultra VR

原生工程版本 **1.4.3**（第四批 3A 武器/载具与环境升级已完成桌面 Unity URP 6 步验收及 ARM64 IL2CPP APK 静态校验；尚未在 PICO 4 Ultra 真机实测），基于 **Unity 2022.3.55f1 + URP 14.0.11 + OpenXR 1.13.0**（Vulkan / Linear / ARM64 IL2CPP / ASTC），工程位于 [`unity-project/`](unity-project/)。

![第一关「黄浦小巷」3A 写实改造前后对比](screenshots/stage1-before-after.jpg)

## 核心文档

- **第四批交接与验收清单**：[docs/HANDOFF_BATCH4.md](docs/HANDOFF_BATCH4.md)
- **第一关 3A 重塑记录**：[docs/STAGE1_AAA_OVERHAUL.md](docs/STAGE1_AAA_OVERHAUL.md)
- **全战役 16 关 / 64 站点 3A 改造记录**：[docs/CAMPAIGN_AAA_OVERHAUL.md](docs/CAMPAIGN_AAA_OVERHAUL.md) · [docs/CAMPAIGN_AAA_HANDOFF.md](docs/CAMPAIGN_AAA_HANDOFF.md)
- **APK 构建与无线安装**：[unity-project/BUILD_PICO_APK.md](unity-project/BUILD_PICO_APK.md)
- **GitHub CI 自动构建与签名配置**：[docs/UNITY_CI.md](docs/UNITY_CI.md)
- **美术规范与历史版本记录**：[docs/ART_HANDOFF.md](docs/ART_HANDOFF.md) · [docs/UNITY_1_4_3_RELEASE.md](docs/UNITY_1_4_3_RELEASE.md) · [docs/UNITY_RELEASE_QA.md](docs/UNITY_RELEASE_QA.md)

## 同机位对比图

[第 1 章银行](screenshots/campaign-chapter1-before-after.jpg) · [第 2 章教堂](screenshots/campaign-chapter2-before-after.jpg) · [第 3 章白渡桥](screenshots/campaign-chapter3-before-after.jpg) · [第 4 章和室](screenshots/campaign-chapter4-before-after.jpg) · [四把解锁武器](screenshots/campaign-weapons-before-after.jpg)

## PICO 4 Ultra 操作说明

| 操作 | 手柄输入 |
|---|---|
| 射击 | 右扳机 |
| 换弹 | 左扳机 |
| 切换装备 | 右手 A / 左手 X，或右摇杆上下 |
| 调整准心大小 | 右摇杆左右 |
| 左手独立投雷 | 左握把取雷，挥动后松把投掷（不中断右手射击/换弹） |
| 转向 | 左摇杆左右 |
| 暂停 / 主菜单 | B / Y 短按暂停，长按返回主菜单 |

> 左手状态面板实时显示共享手雷数量与当前状态。

## 仓库目录结构

- `unity-project/`：Unity 2022.3.55f1 主工程（源码、场景、URP/OpenXR 配置）
- `assets/`、`art/`、`art-source/`：GLB 模型、贴图与 Blender 导入脚本
- `scripts/`：APK 静态校验脚本（`verify-apk.py`、`test-verify-apk.py`）与本地一键执行脚本（`next.sh`）
- `docs/`：设计、美术、战役、CI 与历史发布文档
- `screenshots/`：同机位改造对比截图

## 第三方开源 3D 模型署名（Batch 4）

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
