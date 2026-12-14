---
name: game-dev-workflow
description: End-to-end game development workflow skill covering concept/GDD, greybox prototype, vertical slice, 3D/PBR asset & audio pipeline, core systems integration, VR/3D QA & performance profiling, and build/release packaging. Use when planning, building, handing off, or shipping a 3D or VR game project across design, art, engineering, and QA stages.
---

# 游戏开发全流程标准工作流（Game Dev Workflow）

本 Skill 定义一套适用于独立团队、小型工作室以及多 Agent 协作的标准游戏开发全流程（重点兼容 **3D / WebXR / Unity OpenXR VR** 项目）。执行任何开发阶段时，严格遵循本流程的**阶段产出物、验收门禁（Exit Gate）与交接规范**，杜绝“只做概念不验证”或“资产与代码脱节”。

## 阶段总览（7 个标准阶段）

```text
[1. 立项与设计 GDD] -> [2. 灰盒原型 Prototype] -> [3. 垂直切片 Vertical Slice]
       -> [4. 美术与音频量产] -> [5. 系统集成与关卡打磨]
       -> [6. QA / 性能 / 真机验收] -> [7. 打包发布与复盘]
```

---

## 阶段 1：立项与核心设计（Concept & GDD）
- **目标**：把模糊想法收敛成可执行的范围、核心玩法循环（Core Loop）和技术选型。
- **必做动作**：
  1. 用一句话定义 **高概念（High Concept）** 与 **核心体验支柱（3 Pillars）**。
  2. 明确目标平台（如 PICO 4 Ultra / PC / Mobile）、技术栈（WebXR vs Unity OpenXR）与硬性性能预算（帧率、Draw Calls、面数、包体积）。
  3. 编写轻量可落地的 **游戏设计文档（GDD）**（模板见 `references/gdd-template.md`）与 **世界观/剧本大纲**。
- **验收门禁**：核心循环能在 30 秒内说清楚；明确“本版本不做（Out of Scope）”清单，防止范围蔓延。

## 阶段 2：灰盒原型（Greybox Prototype）
- **目标**：在零写实美术投入的前提下，验证“好不好玩、操作顺不顺手、空间尺度对不对”。
- **必做动作**：
  1. 用纯几何白模（Box/Cylinder/Capsule）搭建可运行的最小关卡。
  2. 跑通核心输入与状态机（如移动/转头、射击/交互、掩体遮挡、受伤/胜负、暂停/重开）。
  3. VR 项目必须在此阶段锁定 **真实米制尺度**（站立视线 1.65m、蹲下 0.83m、掩体高度、手柄射线与握持点）。
- **验收门禁**：完整局内闭环可从头打通到结算，核心逻辑独立于渲染层（如 `simulation.js` / `GameSimulation.cs`）。

## 阶段 3：垂直切片（Vertical Slice / 样板段）
- **目标**：不急着铺满全图，先用 **15–25 米的一小段样板场景** 把最终品质标准跑通。
- **必做动作**：
  1. 同时接入 1 套代表性资产：1 个主角手持装备、1 个带骨骼动画的敌人、1 处近景掩体、1 段建筑立面与地面、以及最终光照/环境贴图（HDR/IBL）。
  2. 打通异步资源加载、材质 PBR 管线（BaseColor sRGB + Normal + ORM）、骨骼动画驱动与碰撞/命中代理分离。
  3. 输出样板段多角度游戏内实机截图（含 360° 四向与近景特写），确认品质达标后再进入量产。
- **验收门禁**：游戏内实时渲染效果（非建模软件离线渲染图）达到目标质感，且无明显穿模、悬浮或视野遮挡。

## 阶段 4：资产量产管线（Art & Audio Production）
- **目标**：按优先级（P0 必须 -> P1 丰富 -> P2 延后）批量产出可复用模块化资产。
- **硬性规范**：
  1. **目录隔离**：运行成品放 `assets/`，可编辑源文件（`.blend` / 生成脚本 / 源贴图）放 `art-source/`，评审证据放 `art/review/`。
  2. **清单驱动**：维护 `assets/manifest.json`，逐项记录 `id`、`file`、`dimensionsMeters`、`origin`、`forward`、`nodeNames`、`clips`、`triangles`、`license` 和 `status`（`integrated` / `ready-to-integrate` / `blocked`）。
  3. **模块化复用**：优先用建筑套件、贴图变体、实例化（`InstancedMesh` / GPU Instancing）撑起空间丰富度，严禁靠无节制加面数或每道具一套 4K 贴图堆细节。
  4. **音频分层**：按 环境底噪（Ambience）-> 交互反馈（SFX）-> 语音（VO）-> 音乐（BGM）分层接入。
- **验收门禁**：无外部 CDN 或本机绝对路径依赖，全部资产可离线加载，来源与许可记录齐全。

## 阶段 5：系统集成与关卡打磨（Integration & Polish）
- **目标**：把剧本、全关卡、UI/HUD、特效、音效与手势/震动反馈整合成完整体验。
- **必做动作**：
  1. 完成全部关卡差异化布景（360° 无舞台空白，包含转身后的背景延续与天际线地标）。
  2. 接入剧情演出（开场引导、关卡转场、Boss 登场、多结局结算）与克制的局部 VFX（枪口焰、受击反馈、道具特效）。
  3. VR 专项舒适度打磨：严禁强全屏闪白/剧烈镜头抖动；暂停时冻结动画与战斗时钟；手柄断开或摘下头显自动暂停。
- **验收门禁**：全流程从主菜单到通关、失败重开、暂停恢复无阻断性 Bug。

## 阶段 6：QA 测试、性能优化与真机验收（QA & Profiling）
- **目标**：用实测数据验证稳定性与帧率，绝不口头假设“应该不卡”。
- **必做动作**：
  1. 对照 `references/vr-release-checklist.md` 逐项复测交互、碰撞、爆头/掩体判定与边界条件。
  2. 采集同机位渲染统计（Draw Calls、Triangles、Texture 显存、加载耗时、单眼/双眼帧率）。
  3. 性能超预算时的标准优化顺序：
     - Draw Calls 过高 -> 静态合并网格 / `InstancedMesh` / 合并图集；
     - 显存或加载慢 -> 贴图降级 1K、压缩纹理（KTX2/ASTC）、去重共享材质；
     - 片元开销大 -> 减少透明叠层、缩减实时阴影投射体与动态光源数量。
  4. 留存证据：多视角截图、实机录屏、性能报告（明确区分模拟器验证与真机验证）。
- **验收门禁**：0 控制台/未捕获报错；目标设备真机达标（移动 VR 稳 72/90fps）。

## 阶段 7：打包发布与交接复盘（Build, Release & Handoff）
- **目标**：产出可直接安装/访问的发行包，并留下下一轮迭代的清晰交接文档。
- **必做动作**：
  1. WebXR 路线：静态资源打包部署到 HTTPS 站点（或封装 PWA / Web App）；原生路线：编译签名 Release APK（ARM64 + IL2CPP + Vulkan）。
  2. 编写交接报告（`HANDOFF_RESULT.md`）：明确列出已完成项、未完成项、已知限制、运行与打包命令以及下一步优先级。
- **验收门禁**：在干净设备/环境验证一次从零安装启动成功。

---

## 多 Agent / 跨职能交接协议
当本流程在不同角色或 Agent 之间交接（如 策划 -> 美术 -> 程序 -> QA）时，交接文档必须包含：
1. **现状基线**：当前版本号、可运行命令、已知缺口。
2. **明确契约**：坐标系、原点、朝向、挂点名称、动画 Clip 名称、碰撞代理规则。
3. **验证口径**：必须附实际游戏内截图/数据，严禁把未接入的离线文件标为 `integrated`。
