# 上海滩 VR 写实美术与 360° 改造回交报告（HANDOFF_RESULT）

完成日期：2026-12-13。

## 1. 本轮完成的资产与视觉改造

全部 **P0（10 项）与 P1（5 项）资产 + 阴天 HDR 环境光照**均已制作完成、落位 `assets/` 并实际接入游戏（状态全部为 `integrated`，详见 `assets/manifest.json`）：

- **手持装备与玩家手**：
  - `assets/models/items/smg.glb`：汤姆逊 M1928 风格冲锋枪（散热鳍片枪管、制退器、鼓形弹匣、胡桃木托与护木、独立可动 `BoltHandle` / `DrumMagazine` / `Trigger` 与 `MuzzlePoint` 挂点）。
  - `assets/models/items/folding-camera.glb`：1930 年代老式折叠皮腔相机，修正为真实紧凑尺度（14.5×9×13cm），含荔枝纹皮革、镀铬饰边、7 节梯形褶皱皮腔、黄铜镜筒、蓝绿镀膜镜片、旁轴取景器与可动 `ShutterButton`，彻底解决原版“巨型积木挡视野”问题。
  - `assets/models/characters/player-hands.glb`：握枪与握相机两套第一人称手部姿势。
- **绑定角色与骨骼动画**：
  - `assets/models/characters/soldier.glb`（灰绿军服 + M35 钢盔）与 `assets/models/characters/officer.glb`（深色风衣 + 大檐帽 + 斜挎武装带），统一 19 骨骼骨架与 7 个原地动画（`idle`, `walk`, `aim`, `fire`, `hit`, `death`, `capture`）。
- **场景、车辆与道具**：
  - `assets/models/environment/street-kit.glb`（灰砖石库门、红青砖洋行、抹灰立面、90° 转角楼、过街石牌坊、远处钟楼地标）、`street-surface.glb`（雨后带积水高光的青石弹格路、内嵌钢轨、排水篦子与花岗岩人行道）。
  - `assets/models/props/wood-crate.glb`（精确 `2.10×1.14×0.66m` 精细木箱，顶面与背面皆有板缝和铁包角）、`car-1930.glb`（弧面引擎盖、镀铬格栅、前后弧形轮拱、车轮、圆筒大灯与弧顶驾驶舱）、`shop-signs.glb`（8 块 2048×1024 思源宋体描金木框招牌）。
  - P1 全套：`street-lamp.glb`、`awning.glb`、`lantern.glb`、`street-clutter.glb`、`utility-kit.glb` 及架空电线。
- **光照与环境**：`assets/lighting/overcast-street.hdr`（IBL 环境反射 + 阴天天空）+ 2048×2048 `PCFSoftShadowMap` 方向光 + 半球补光 + 6 盏局部暖灯 + 冷灰 `FogExp2`。

## 2. 代码改动、Loader 与运行方式

- **新增本地 Three.js 0.180.0 Loader**（位于 `vendor/`，已改写本地相对路径，零 CDN 依赖）：
  - `vendor/GLTFLoader.js`、`vendor/HDRLoader.js`、`vendor/RGBELoader.js`、`vendor/SkeletonUtils.js`、`vendor/BufferGeometryUtils.js`。
- **代码更新**：
  - `server.mjs`：补充 `.glb`、`.gltf`、`.hdr`、`.jpg`、`.webp`、`.mp4` 等 MIME 类型。
  - `world.js`：重写为异步 `loadAssets(renderer, onProgress)` 预加载与缓存 + 完整 360° 三段老上海街景 `buildWorld(scene)` + 独立简化碰撞代理 `blockers` + 骨骼克隆与 `AnimationMixer` 角色构建。
  - `main.js`：接入预加载进度与错误重试 UI（不破坏 WebXR `requestSession` 点击时机）；接入骨骼动画驱动、骨骼挂点命中代理、敌人真实枪口挂点射击、升级收影底片与缩影过渡；新增桌面 360° 转头控制。
  - `emulator.js`、`index.html`：为模拟 VR 鼠标模式增加右键拖拽 360° 转头，并更新桌面操作提示。
- **运行方式**：项目根目录执行 `npm start`（如 5178 端口已有服务直接访问即可），桌面打开 `http://localhost:5178/`，模拟 VR 打开 `http://localhost:5178/?emulator=1`。

## 3. 节点、动画、挂点与碰撞/命中兼容

- **坐标与原点**：人物脚底中心 `y = 0` 面向 `+Z`；手持枪/相机原点在主握持点朝向 `-Z`；静态道具底面中心在 `y = 0`；三处玩家掩体木箱中心保持 `z = 4.8 / -19.2 / -43.2`，三阵地 `rig.position.z` 保持 `6 / -18 / -42`。
- **骨骼与命中代理**：角色挂点 `HeadHitAnchor`（挂在 `Head` 骨骼）、`TorsoHitAnchor`（挂在 `Chest` 骨骼）与 `Hips` 分别绑定不可见命中代理（`headshot: true / false`），存入 `model.userData.hitProxies`，射线检测直接遍历代理列表，不受 `visible = false` 过滤影响。
- **敌人枪口**：`WeaponMount` 挂在 `Hand_R` 骨骼，下挂 `MuzzlePoint`，`enemyFire()` 直接读取其世界坐标发射子弹。
- **碰撞代理**：`world.blockers` 仅包含不可见的简化盒体代理（木箱、两段式轿车、实心货箱、建筑墙体与牌坊石柱），与视觉模型 1:1 对齐且保持 `intersectObjects(world.blockers, false)` 非递归兼容。

## 4. 验收证据路径（`art/review/`）

- 360° 第一阵地四向同机位同光照：`art/review/front.png`、`art/review/left.png`、`art/review/right.png`、`art/review/back.png`
- 第二、三阵地：`art/review/stage-02.png`、`art/review/stage-03.png`
- 近景特写：`art/review/weapon-closeup.png`、`art/review/camera-closeup.png`、`art/review/character-closeup.png`
- 双眼模拟 VR：`art/review/vr-stereo.png`
- 实机动态演示：`art/review/playthrough.mp4`
- 渲染统计与测试记录：`art/review/performance.md`、`art/review/verify_report.json`

## 5. 360° 视角与 PICO 真机验证状态

- **360° 电脑转头控制已实现**：
  - 桌面模式：支持**鼠标右键/中键拖拽**及 **`A/D` / `←/→` / `W/S` / `↑/↓`** 完整 360° 水平累计转头（`rig.rotation.y`）与受限俯仰（`camera.rotation.x`，`-55° ~ +60°`），按 `C` 键一键回正；左键照旧直接瞄准射击/拍照。
  - 模拟 VR 模式（`?emulator=1`）：在「鼠标瞄准」下支持右键拖拽转动头显 `quaternion`。
- **PICO 4 Ultra 真机验证状态**：**尚未在 PICO 4 Ultra 真机实测**（本轮验证在无头 Chromium 桌面与 IWER 双眼模拟下完成）。

## 6. 剩余优化建议与下一步

1. **PICO 4 Ultra 真机实测与 Draw Calls 优化**：当前桌面/双眼 Draw Calls 约 385–397（三角形数约 62k 很充裕）。如在 PICO 真机实测发现掉帧，优先把静态重复建筑、路灯、雨棚、灯笼合并或实例化（`InstancedMesh`），可将 Draw Calls 压至 120 左右。
2. **高精度角色与贴花迭代**：如需进一步拉高近景人物真实感，可在保持 19 骨骼名、动画 clip 名与 `HeadHitAnchor`/`TorsoHitAnchor`/`MuzzlePoint` 不变的前提下，直接替换 `soldier.glb` / `officer.glb`。
3. **可选音效升级**：当前保留原 WebAudio 合成音效；后续可在 `assets/audio/` 引入写实枪声、金属换弹、机械快门与雨后街景环境底噪。
