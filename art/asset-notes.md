# 资产说明与制作记录（Asset Notes）

## 生成管线与可复现源
- 全部 P0 与 P1 资产（15 个 `.glb` + 20 套 PBR 源贴图 + 1 个 `.hdr`）均由 `art-source/scripts/` 下的可复现 Python 脚本构建：
  - `gen_textures.py`：生成无缝平铺 BaseColor（sRGB）、OpenGL 法线贴图、ORM（`R=AO, G=Roughness, B=Metalness`）、2048×1024 思源宋体招牌图集及 Radiance RGBE `overcast-street.hdr`。
  - `gltf_builder.py`：自包含 glTF 2.0 二进制打包器，支持倒角/车削/放样网格、嵌入 PNG PBR 材质、骨骼蒙皮（`skins`）与多轨关键帧动画（`animations`）。
  - `gen_items_chars.py`：产出 `smg.glb`、`folding-camera.glb`、`player-hands.glb`、`soldier.glb`、`officer.glb`。
  - `gen_env_props.py`：产出 `wood-crate.glb`、`car-1930.glb`、`shop-signs.glb`、`street-kit.glb`、`street-surface.glb`、P1 道具集及 `assets/manifest.json`。

## 关键接入细节
- **碰撞代理分离**：`buildWorld()` 为掩体木箱（精确 `2.10 × 1.14 × 0.66 m`）、老式轿车（下车身+驾驶舱分体）、实心货箱和建筑主墙创建不可见简化 `blockers` 代理，避免射线检测遍历复杂视觉网格或误碰装饰物。
- **骨骼与命中代理**：`soldier.glb` 与 `officer.glb` 均包含 19 根骨骼与 7 个原地动画（`idle`, `walk`, `aim`, `fire`, `hit`, `death`, `capture`），运行时经 `SkeletonUtils.clone` 独立克隆骨架，并在 `HeadHitAnchor`、`TorsoHitAnchor`、`Hips` 骨骼上挂载不可见命中代理（`headshot: true/false`），确保爆头与身体命中随动画准确同步。

## 后续可继续打磨的审美项
- 士兵/军官面部和衣褶目前为中模程序化雕塑，后续如引入高精度 ZBrush/Blender 雕刻角色与 2K 写实皮肤贴图，可直接替换 `assets/models/characters/soldier.glb` 与 `officer.glb`（保持相同骨骼名、动画名和挂点即可零代码改动）。
- 远处钟楼地标立面可进一步增加拱券窗与时钟指针细节。
- 招牌、墙面污渍与弹孔贴花（`assets/textures/decals/`）可按需继续叠加丰富街区叙事感。
