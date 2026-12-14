# 血战上海滩 VR 1.4.2 交接结果

> 本文是 1.4.2 历史交付记录。后续审查发现输入绑定与 Editor 存档验收问题，不能再以文末“下一步只做真机验收”作为发布依据；1.4.3 修复与新包记录见 `UNITY_1_4_3_RELEASE.md`。

日期：2026-12-14。目标设备：PICO 4 Ultra。引擎保持 **Unity 2022.3.55f1**，未切换到 Unity 6。

## 安装包

- 版本：**1.4.2 / Android versionCode 8**
- 应用 ID：`com.shanghaivr.pico`
- 完整路径：`/Users/bytedance/abai/shanghai-vr/build-apk/shanghai-vr-1.4.2-pico4u.apk`
- 最新版别名：`/Users/bytedance/abai/shanghai-vr/build-apk/shanghai-vr-pico4u.apk`
- 大小：**92,853,632 字节 / 88.55 MiB**
- SHA-256：`cf25b61d983634e63affc1591b0674f87527c037fe42fd4348a863278a2f74d7`
- 局域网下载：<http://10.3.171.97:8090/shanghai-vr-1.4.2-pico4u.apk>

Mac 与头显需连接同一网络，Mac 需保持唤醒且 8090 白名单下载服务运行。PICO 浏览器下载后，在文件管理器的下载目录安装，再从应用库手动启动「血战上海滩VR」。若先出现系统边界或手势提示，先完成系统提示。

旧包均保留：1.4.1、1.4.0、1.3.0、1.2.0，位于同一 `build-apk/` 目录。**1.4.2 替代此前待验收的 1.4.0 / 1.4.1 候选包。**

## 功能与画面

### 银行后街样板与通用美术

- 第二关第一站「银行后街」的 15–25 米范围改为雨后街景样板：低填充冷暖光、较淡远景雾、40 米三级联主光阴影、前后景建筑延续与高低轮廓。
- 共享的不规则低浮雕铺石、湿润石材、局部修补和浅水反射；原地面和战斗碰撞不变。通用铺石与门窗细节扩展到其他室外/程序化地点。
- 沙袋使用压扁、错缝堆叠的自制网格，含折角、缝边和针脚；复用到其他沙袋阵地。
- 建筑补凹窗、窗框/窗棂、窗台、窗楣、木百叶、石材分缝、墙脚潮痕和落水管；司令部广场补充战斗通道外的侧向配楼，保留 360° 景物延续。
- 手枪补滑套、抛壳口、拉机纹、握把护片/螺钉和枪口衬套；第一人称手模型补掌心、指节、拇指和指甲；普通人物补领口、腰带、弹药袋、背带和面部轮廓。
- 新增自制、可平铺的布料与道路 PBR BaseColor/Normal/ORM 贴图。没有外部 CDN 或完整商业资产包，没有开启实时反射探针、屏幕空间反射、Bloom 或景深。

这些是有同机位差异的现代 PBR 改进，但人物和建筑仍是自制程序化资产，**不宣称达到《Half-Life: Alyx》或影视级写实水平**。

### 白色准心

- 白色细十字、深色描边和中心点；朝向观察者，跟随真实枪口查询的最近碰撞点。
- 枪口或头部到手/枪口路径受阻时显示红色；有效敌人命中和实际爆炸伤害显示短暂命中叉，标记固定在真实命中/爆炸点，不跟随后续准心移动。
- 右摇杆左右调整大小，范围 70%–160%，本地持久保存；右摇杆上下仍切换装备。战斗中按下右摇杆切换准心显示，关闭不改变真实射击查询或左手预览。
- 专用 `StereoOverlayUnlit` 使用立体宏、`ZTest Always`、`ZWrite Off` 和明确 draw order，解决斜面十字臂被自身墙面裁剪的问题。observer→contact 查询会隐藏被无关前景遮挡的准心，不把 overlay 变成全透视。

### 左手独立手雷

- 左握把取雷，挥动后松把投掷；显示左手/手雷模型、共享数量、抛物线和落点。右手继续持枪，左扳机仍换弹，旧版右手装备手雷方式保留。
- 速度历史采样真实释放锚点，手腕转动也会贡献速度；保留基础街机投掷辅助，上限 12 m/s。预览与实投共用重力、首碰撞和遮挡规则。
- 共用有限库存、爆炸、伤害与遮挡；独立投掷不修改右手装备、弹药、备用弹药、冷却或换弹状态。
- 暂停、失焦、断连、换站、追踪恢复和 HUD/控制器销毁取消待投掷；旧松把不能出雷。已合法投出的弹体仍在暂停时冻结、恢复后继续。
- 头部/手/释放点在墙内时 fail-closed，不消费库存；30° 快转重置速度历史，不把 rig 旋转算成甩雷速度。

## Codex 审查后的改进

1. **斜面准心 P1**：改为立体 overlay，并新增 37° 斜面实际像素完整性检查与无关前景遮挡测试。
2. **爆炸命中归因**：`ApplyExplosion()` 返回本次是否造成实际伤害，不再用全局 Hits 决定反馈。连锁爆炸先占满 Hits 后，后续真实伤害仍显示命中叉。
3. **静态网格内存配置**：生成/合批时可读，保存场景前通过序列化 `m_IsReadable` 关闭；敌人 GLB 不受影响。场景去重引用 **4,934 个静态网格资产，运行时 readable = 0**。未声称实测 PICO RSS 改善。
4. **重复物理预测**：左手完整预测只在输入/释放阶段计算，BeforeRender 仅更新显示；右手预览按帧、位姿和装备缓存。开火与松把仍完整重算。
5. **HUD 生命周期**：真实禁用/销毁会取消待投掷，旧释放无效；真实组件重建测试替代只反射调用 `OnDestroy()` 的夹具。

完整逐项说明见 `qa-unity-v14/codex-review-response.md`。

## 两份合并审查后的补充修复

1. 命中叉保存实际命中/爆炸点；新增“命中 A 后转瞄 B”回归。
2. 同一 Collider 按接触法线和平面区分表面，不再豁免绕角遮挡；同平面 overlay 仍正常。
3. Runtime/Graphics/Campaign 在进入 PlayMode 前快照正式 Editor PlayerPrefs，退出时先执行玩家 `OnDisable` 保存，再恢复并读回验证；成功和异常路径一致。
4. 准心尺寸测试实际比较 1.2/4/25 米角尺寸，并验证 70%–160% 渲染比例与钳制。
5. 补齐战斗中右摇杆按下的准心开关和 HUD 提示。
6. 最终和室所在特殊站不再生成室外铺石，榻榻米恢复可见。
7. 潮痕材质按 GreyBrick、RedBrick、AgedPlaster、StoneTrim 分键缓存，场景检查核对各自纹理来源。

逐项记录见 `qa-unity-v14/combined-review-response.md`。审查期间的临时哈希差异已由最终 `source-sha256.json` 重新生成并核对。

## 最终验证

| 项目 | 实际结果 |
| --- | --- |
| 纯规则 | **797,925 条断言通过**，含共享库存、零库存、非 Playing 拒绝和右枪状态不变。 |
| 场景结构 | 16 关、64 地点逐一激活；地面、掩体、15 个 GLB、三路 6DoF、离线字体和 360° 覆盖通过；全部静态战役网格不可读。 |
| 实际 Physics / Runtime | 枪口/准心/曳光同源、薄墙、双眼 ±32 mm 投影、1.2/4/25 米实际角尺寸与 70%–160% 比例、准心开关、斜面 overlay、同 Collider 绕角和无关前景遮挡、命中叉 A/B 锚定、连锁爆炸反馈、左手投掷、右枪同时射击/换弹、暂停/失焦/追踪取消、头在墙内、快转、真实 HUD 生命周期、骨骼、存档与 PlayerPrefs 恢复通过。 |
| 完整物理战役 | 16 关、64 地点、362 批增援；观测 2,676 个出场 ID。3,869 发、3,520 次命中、2,675 击杀；13 处补给、9 处破坏、7/7 护送、22 处载具位移。战斗角色峰值 5，含终态峰值 6。 |
| GPU 图形 | **108 张 1280×720 URP 实际渲染图**：64 地点、四向视角、8 种装备、银行近景/转身、准心正向/37°斜面/受阻/命中、左手持雷右手持枪及抛物线。斜面与正向做中央区域白色像素比较；最终和室榻榻米及四类墙材来源人工复查。 |
| 字体 | 离线 UI 字体含 **926 个所需码点，缺失 0**；完整 Noto 源字体未打入 APK。 |
| 构建 | `Build Finished, Result: Success`、`PICO_APK_SUCCESS`；最终日志无 C# 编译错误。15 个运行时脚本均进入 Android 编译输入。 |
| APK | ZIP 完整、ARM64-only、IL2CPP/OpenXR 原生库、PICO VR Manifest、16 关/64 地点、银行样板、最终和室存在；主场景与本轮编译场景哈希一致，**包内确认存在立体准心 shader**。 |
| 签名升级 | APK v2 签名通过，证书与保留的 1.4.0 APK 相同。 |
| 局域网下载 | HTTP 200 完整下载 **92,853,632 字节**，下载文件与本地 APK 的 SHA-256 完全一致。 |
| 源码卫生 | `git diff --check` 通过；未提交 Git，未读取 `.env`，旧 APK 保留。 |

自动战役使用加速时钟和自动瞄准，但遵守真实枪口 Physics、有限弹药、换弹、生命和出枪窗口；不直接标死敌人或启用无敌。它不代表真人难度、实际游戏时长或头显操作验收。图形日志中的三角形数是资源统计，不是实际 GPU 提交量。

## 真机未验证与已知限制

本轮 ADB 可用，但**没有发现已连接头显**。因此没有安装 1.4.2，也没有完成本版本的：

- PICO 实际启动、真实 OpenXR 握把/扳机采样和持续双手追踪；
- 双眼准心舒适度、不同佩戴姿态和真实头显画质判断；
- 左手真实挥动/释放手感、双手同时操作和系统菜单恢复；
- 40 米阴影、增加几何后的持续 72/90 FPS、帧时间、实际内存、发热与长时间稳定性。

桌面 URP 截图、单目偏移投影和 shader 检查不能替代这些结论。1.1.1 的旧真机可玩记录也不能替代 1.4.2 验收。

## 操作

- 右扳机：射击；左扳机：换弹。
- 左握把：取雷；挥动后松把：投掷。右枪可同时射击/换弹。
- A/X 或右摇杆上下：切换装备；右摇杆左右：调整准心；战斗中按下右摇杆：准心开关。
- 左摇杆左右：30° 转身；B/Y 短按：暂停/继续；长按：回主菜单。
- 左手状态板：查看共享手雷数量和释放受阻状态。

## 证据与复现

- 最终检查摘要：`qa-unity-v14/final-release-checks.md`
- 机器验收回执：`qa-unity-v14/editor-validation.json`
- APK 回执：`qa-unity-v14/apk-receipt.json`、`build-apk/BUILD_RECEIPT.json`
- 下载与设备回执：`qa-unity-v14/download.json`、`qa-unity-v14/device.json`
- 同机位前后对比：`qa-unity-v14/screenshots/bank-back-street-before-after.jpg`
- 银行样板总览：`qa-unity-v14/screenshots/bank-sample-contact-sheet.jpg`
- 交互与斜面准心总览：`qa-unity-v14/screenshots/interaction-contact-sheet.jpg`
- 四章总览：`qa-unity-v14/screenshots/chapter-1.jpg` 至 `chapter-4.jpg`
- Codex 审查处理：`qa-unity-v14/codex-review-response.md`
- 两份合并审查处理：`qa-unity-v14/combined-review-response.md`
- 静态网格审计：`qa-unity-v14/static-mesh-audit.json`
- 源码哈希：`qa-unity-v14/source-sha256.json`
- 全部成功及中间失败日志：`qa-unity-v14/logs/`

重新构建：

```sh
/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit -buildTarget Android \
  -projectPath /Users/bytedance/abai/shanghai-vr/unity-project \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch \
  -logFile /Users/bytedance/abai/shanghai-vr/qa-unity-v14/logs/review2-apk-build-final.log
```

重新启动白名单下载服务：

```sh
/usr/bin/python3 -I /Users/bytedance/abai/shanghai-vr/qa-unity-v14/tools/serve.py
```

下一步只做真机验收：安装启动；双眼/明暗/距离准心；左手取雷投掷与右枪同时操作；贴墙、暂停、断连和追踪恢复；银行后街及其他地点的 360° 画质；持续帧时间、实际内存、发热和稳定性。
