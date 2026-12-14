# 血战上海滩 · PICO 4 Ultra VR 原型

当前原生工程版本 **1.4.3** 使用 **Unity 2022.3.55f1 + OpenXR**，工程位于 [`unity-project/`](unity-project/)。

- **最新第一关 3A 重塑（2026-12-15）**：见 [STAGE1_AAA_OVERHAUL.md](STAGE1_AAA_OVERHAUL.md) —— 引入 Poly Haven CC0 真实摄影扫描 1K PBR 与 2K 晴云 HDRI、明亮午后《战地 1》光照与轻量 ACES 调色、曲面毛瑟 C96/露指皮手套与绷带双手/6,220 面二战三八式步枪敌兵模型、修复“持刀射击”与全套灵动战斗动画、动态多区域刷怪换掩体、5 层火球冲击波碎屑爆炸与极简旧铜军用 HUD。
- **全战役 3A 改造与交付记录**：见 [CAMPAIGN_AAA_OVERHAUL.md](CAMPAIGN_AAA_OVERHAUL.md) —— 覆盖 16 关 / 64 站点、四类明亮光照、扫描 PBR、全部解锁武器、装甲车 / 九七式中战车及精英敌兵，并记录全套自动化与图像验收结果。
- **最终门禁**：Regression、792,008 条模拟断言、ValidateScene、PlayMode、64 站物理战役贯通、120 张 URP 实图、无头 APK 冷建及 APK 校验均 PASS。APK 为 197,088,200 字节，SHA-256 `f3d1cec4fdbef3aa7422669204293ed263151da457e811e43bb76a5e4bb888ed`。
- **同机位对比**：[第 1 章银行](screenshots/campaign-chapter1-before-after.jpg) · [第 2 章教堂](screenshots/campaign-chapter2-before-after.jpg) · [第 3 章白渡桥](screenshots/campaign-chapter3-before-after.jpg) · [第 4 章和室](screenshots/campaign-chapter4-before-after.jpg) · [四把解锁武器](screenshots/campaign-weapons-before-after.jpg)。
- **原始改造交接手册**：见 [CAMPAIGN_AAA_HANDOFF.md](CAMPAIGN_AAA_HANDOFF.md)（包含 8 条工程铁律、4 套光照氛围模板、60 个站点逐关改造清单、自动化验证命令与直接可用的启动 Prompt）。
- APK 构建与无线安装见 [BUILD_PICO_APK.md](unity-project/BUILD_PICO_APK.md)，1.4.3 交付与验收见 [UNITY_1_4_3_RELEASE.md](UNITY_1_4_3_RELEASE.md)，1.3 基线记录保留在 [UNITY_1_3_RELEASE.md](UNITY_1_3_RELEASE.md)。

![第一关「黄浦小巷」3A 写实改造前后对比](screenshots/stage1-before-after.jpg)

GitHub 自动 APK 构建与授权/签名配置见 [UNITY_CI.md](UNITY_CI.md)。

原生 1.4 操作：右扳机射击，左扳机换弹，A/X 或右摇杆上下切装备；右摇杆左右调白色准心大小；左握把取雷、挥动后松把投掷，右手可持续射击/换弹；左摇杆左右转身，B/Y 短按暂停、长按回主菜单。左手面板显示共享手雷数量。

以下 Alpha 03 记录保留早期 WebXR 原型的电脑试玩方式。

写实美术改造交接见 [ART_HANDOFF.md](ART_HANDOFF.md)，包含模型清单、资源目录、接入约束和验收标准。

Alpha 03 是面向 PICO 4 Ultra 的三段式街机 VR 原型。敌人会从街道两侧走入、折返，在橙红色预警时停步。可以用冲锋枪，也可以用照相馆的虚构道具「收影相机」：取景框中心对准一名未被遮挡的敌人，按一次快门把他收进底片。每次过片 1.4 秒，不消耗子弹；收影也计入过关，结算时与击倒分开统计。

![Alpha 03 桌面实录：敌人横穿街道，按下快门收影](screenshots/motion-alpha03.gif)

## 电脑试玩

安装 Node.js 20 或更高版本，在此目录执行：

```sh
npm start
```

然后打开 <http://localhost:5178>，点击「桌面试玩」。也可执行 `./start.sh`。运行时无需安装 npm 依赖，Three.js 已附在 `vendor/` 中。

| 操作 | 电脑 |
|---|---|
| 瞄准 | 移动鼠标 |
| 射击 | 按住鼠标左键 |
| 切换装备 | E，或点击右下角「切换装备」 |
| 收影相机 | 对准目标，单击左键；等待过片后可再次拍摄 |
| 换弹 | R |
| 蹲下 | 按住空格 |
| 暂停 / 继续 | P、Esc 或暂停按钮 |

## 电脑模拟 VR，无需头显

启动同一个服务后，打开 **<http://localhost:5178/?emulator=1>**，点击「进入模拟 VR」。

此入口附带 IWER 2.9.2 WebXR 模拟运行时，可在电脑上运行游戏的 VR 分支，显示左右眼画面，模拟头部姿态和两只控制器。手柄按钮编号按 PICO 4 Ultra 的官方 `pico-4u` 输入配置设置。

- 中文工具条点击「鼠标瞄准」：移动鼠标瞄准，E 模拟 A 键切换装备，左键模拟右扳机使用当前装备，R / Q 模拟左扳机换弹，P 模拟 B 键暂停，空格模拟蹲下。
- 再点「手柄面板」返回开发面板，可独立调整头部与左右手柄。
- 左右手柄面板：调整位置和旋转，点击 Trig、Grip、X/Y、A/B 模拟按钮。
- 中文工具条：模拟蹲下 / 站起、切换单眼 / 双眼，以及结束 VR 会话。

IWER 仅在显式打开本机 `?emulator=1` 入口且无原生 VR 设备时启用。普通入口和 PICO 浏览器继续使用原生 WebXR。

PICO 官方另有 [PICO Emulator](https://developer-cn.picoxr.com/document/spatial-toolkit/install-pico-emulator/) 的 Windows / Mac 本地包。当前官方版本主要模拟 PICO OS 6，支持 APK、空间应用及交互调试；本项目的电脑模拟入口使用 IWER，验证范围是 WebXR 行为与 PICO 按钮布局。Ultra 的硬件性能、画面质量和佩戴体验需要真机验证。

## PICO 4 Ultra 试玩

使用 PICO 浏览器。头显本身不需要安装 Node.js，游戏服务运行在电脑上。

1. 在电脑上运行 `npm start`。
2. 用 USB 数据线连接 Ultra，开启头显的开发者模式与 USB 调试，并在头显中确认调试授权。
3. 在电脑执行 `adb devices`。设备状态为 `device` 后执行：

   ```sh
   adb reverse tcp:5178 tcp:5178
   ```

4. 在头显的 PICO 浏览器中打开 **http://localhost:5178**，拿起两个手柄，点击「进入 VR 战场」并允许 VR 权限。

`adb reverse` 将头显的 localhost 端口转发到电脑，因此能使用 WebXR 要求的安全上下文。若通过网络分享，需要 HTTPS 地址；普通局域网 IP 的 HTTP 地址不满足这一条件。

| 操作 | VR 手柄 / 头显 |
|---|---|
| 瞄准 | 转动右手柄 |
| 连续射击 | 按住右扳机 |
| 切换装备 | 点按右手 A 或左手 X；左手状态面板显示当前装备 |
| 拍照 | 收影相机对准目标，点按一次右扳机 |
| 换弹 | 左扳机；也支持侧握键 |
| 暂停 / 继续 | B / Y |
| 蹲下避弹 | 实际蹲下，让视线降到木箱后 |
| 暂停和结果菜单 | 手柄射线指向按钮，按扳机 |
| 查看生命和弹药 | 查看左手柄上的状态面板 |

如果设备未列出，先检查调试授权与数据线。多台设备同时连接时，为 adb 命令加上 `-s <设备序列号>`。

## 已实现内容

- 弄堂口、永安街、十字街口三个阵地，共 21 名敌人。
- 三维枪械、枪口效果、弹道、命中反馈、手柄震动接口与自制射击音效。
- 普通命中、爆头、连击分数、弹匣和有限备用弹药。
- 敌人预警与攻击；车辆、木箱和街景能实际遮挡双方射击。
- 暂停、恢复、通关、失败和重新开始。
- 移动和步态由同一战斗时钟驱动；暂停冻结，换装不会补弹或跳过相机过片。
- 街区之间淡出、转移、淡入；VR 视角由头显追踪控制。
- WebXR 需要 `immersive-vr` 与 `local-floor`；此原型使用 WebXR 路线。

## 验证情况

接下来缺的关卡、存档、舒适性和发行工作见[第一章开发优先级](roadmap.md)。

电脑浏览器已完成桌面实际输入测试和本地 WebXR 模拟测试，包括 VR 整局通关、手柄换弹、三维菜单、追踪高度与断开恢复。详见 [验证记录](verification.md)。

**PICO 4 Ultra 真机尚未验证。** 本轮电脑未连接头显，双眼画面、实际手柄按钮映射、追踪高度、震动和帧率需要连接后确认。当前交付是 WebXR 玩法原型。

## 文件

- `main.js`：输入、WebXR、射击射线、音效与界面。
- `simulation.js`：战斗规则和三个街区的状态流转。
- `world.js`：自制街景、枪械和敌人。
- `server.mjs`：仅绑定本机的静态服务器。
- `emulator.js`：可选的本地 WebXR 开发模拟入口。
- `vendor/`：Three.js 0.180.0、IWER 2.9.2 及开发面板，保留第三方许可。

服务端口默认为 5178。需要更改时执行 `PORT=5180 npm start`，并同步修改 adb 转发与浏览器地址。
