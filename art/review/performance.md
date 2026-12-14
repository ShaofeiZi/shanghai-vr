# 性能与验收统计（Performance & Verification）

## 测试环境与限制
- **测试环境**：Linux 容器内无头 Chromium（SwiftShader 软件 WebGL 渲染），视口 `1280×720`；同时验证桌面模式与 `?emulator=1` IWER WebXR 模拟双眼模式。
- **真机状态**：**PICO 4 Ultra 尚未验证**（本机未连接真机头显；真机帧率与双目渲染耗时需在 PICO 浏览器通过 `adb reverse tcp:5178 tcp:5178` 实测确认）。

## 资产包体积
- `assets/` 总体积：约 **29 MB**（其中 15 个运行 `.glb` 约 19 MB，`overcast-street.hdr` 512 KB，源 PBR 贴图约 9.5 MB，运行时仅加载 `.glb` 内嵌纹理与 `.hdr`）。
- 完整预加载耗时（本地静态加载）：**4.06 s**，控制台与未捕获错误数：**0**。

## 渲染统计（`SHANGHAI_VR.snapshot()` 实测）

| 场景模式 | 分辨率 / 视图口径 | Draw Calls | Triangles | Geometries | Textures |
|---|---|---|---|---|---|
| 桌面模式（第一阵地正前） | 1280×720 单眼 | 385 | 61,816 | 150 | 95 |
| IWER 模拟 VR（双目开启） | 1280×720 双眼模拟 | 397 | 62,180 | 150 | 95 |

> 说明：三角形数（~62k）远低于 150k–300k 起始预算；Draw Calls（~385）偏高是因为建筑模块、招牌、灯笼、雨棚与街边道具目前按独立节点克隆摆放。若在 PICO 4 Ultra 真机上出现 CPU 渲染提交压力，下一步可优先将静态建筑墙段、路灯、雨棚按材质做 `InstancedMesh` 或合并静态网格（预计可将 Draw Calls 压至 120 以内）。

## 玩法与交互复测结果（全通过）
- 异步预加载完成并正常进入桌面试玩：`assetsReady = true`，`errors = []`。
- 冲锋枪射击命中并击倒敌人：`shotsFired = 6`，`kills = 1`。
- 换弹（`R`）、切换收影相机（`E`）并成功拍中收影：`photosTaken = 1`，`captures = 1`，总分 `260`。
- 暂停与恢复（`P`）：`paused -> playing` 正常，动画与计时同步冻结/恢复。
- 360° 电脑转头（`front / left / right / back`）及 IWER 模拟 VR 双眼模式均正常渲染无遮挡。
