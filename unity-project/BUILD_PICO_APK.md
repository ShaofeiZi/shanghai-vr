# 导出 PICO 4 Ultra 独立 APK（免 USB 线安装）

本目录是 Unity URP + OpenXR + glTFast 原生工程。目标版本为 **1.4.3（Android versionCode 9）**，配置保持 **ARM64 + IL2CPP + Vulkan + Linear**。

生成器引用全部 15 个 `.glb`：街道和建筑模块、木箱、汽车、八种招牌、路灯、雨棚、灯笼、街边杂物、建筑附属、玩家手、冲锋枪、折叠相机、士兵和军官。`overcast-street.hdr` 用作天空和环境反射；共享材质引用交付的源 PBR 贴图。资源存在不等于验收通过，生成和出包仍需执行下述流程。

## 一、编译生成 `.apk`

### 无头构建

本项目匹配 Unity **2022.3.55f1**。安装 Android Build Support、SDK/NDK 和 OpenJDK 后执行：

```sh
mkdir -p /tmp/shanghai-unity-apk
/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit -buildTarget Android \
  -projectPath /Users/bytedance/hub/shanghai-vr/unity-project \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch \
  -logFile /tmp/shanghai-unity-apk/build.log
```

`BuildAllBatch` 顺序执行：配置 Android、启用正确的 `UnityEngine.XR.OpenXR.OpenXRLoader` 和 PICO/Oculus 兼容控制器配置、强制同步导入全部 15 个 GLB、重新生成主场景、检查三个 `TrackedPoseDriver`、执行 `ShanghaiVRSimulationChecks.Validate()` 和 `ShanghaiVRReleaseChecks.ValidateScene()`，最后导出 APK。验证不通过即停止，不能跳过、注释或用旧场景冒充本轮结果。

`ShanghaiVRHud` 挂在 rig 上，由其运行时自行创建 HUD；生成器不另外制作界面。HUD、模拟检查和发布检查均已接入构建链。主场景从空场景重建，不保存测试用模拟头高或 QA 位姿，Floor tracking 仍由真实头显提供。本轮实际验收记录见上一级的 [UNITY_1_4_3_RELEASE.md](../UNITY_1_4_3_RELEASE.md)。

批处理中的所有对话框都有 `!Application.isBatchMode` 保护。构建失败会抛出错误；成功还需检查 APK 存在且非空，不能将目录中之前的 APK 当作新包。

实际输出位于工程目录的上一级：

```text
/Users/bytedance/hub/shanghai-vr/build-apk/shanghai-vr-pico4u.apk
```

### Unity 编辑器菜单

1. 在 Mac 上安装 **Unity Hub**，并在 Hub 中安装 **Unity 2022.3.55f1**（安装模块务必勾选 **Android Build Support** 及其下的 **OpenJDK** 和 **Android SDK & NDK Tools**）。
2. 在 Unity Hub 点 **Add -> Add project from disk**，选择本文件夹：
   `/Users/bytedance/hub/shanghai-vr/unity-project`
3. 工程打开、自动拉完 OpenXR 与 glTFast 包后，在顶部菜单栏依次点击：
   - **Shanghai VR -> 1. 配置 PICO 4 Ultra (Android + Vulkan + Linear)**
   - **Shanghai VR -> 1b. 配置 Android OpenXR 和移动 URP**
   - **Shanghai VR -> 2. 一键搭建 360° 老上海主场景**
   - **Shanghai VR -> 3. 导出 PICO 4 Ultra APK**
4. 编译完成后会在 `shanghai-vr/build-apk/shanghai-vr-pico4u.apk` 生成安装包。

推荐正式候选包统一使用 `BuildAllBatch`，确保模型强制导入、场景重建和出包检查按同一顺序执行。单独的「3. 导出」也会执行模拟和场景检查，但不会替代前面的配置与场景生成步骤。

## 二、场景与资源约定

- 世界单位为米，Unity 朝向使用 `+Z`。rig 初始位置 `(0, 0, 6)`、yaw `180°`；枪和相机仍挂右手、局部 yaw `180°`、单位缩放。枪口 `MuzzlePoint` 和相机 `LensPoint` 的轴向同时匹配手柄 `+Z`。右手装备姿势随当前武器启停；左手独立手雷使用镜像手模型和 `LeftGrenadeRelease` 锚点，不切换右手装备。
- 十六关分别生成 `CampaignStage_00` 至 `CampaignStage_15`，各含四个 `Route_0..3`；站点原点为 `RouteZ = 6 - stage × 140 - route × 96`。玩家掩体位于 `RouteZ - 1.2`，保持 `2.10 × 1.14 × 0.66 m` 简化碰撞。敌方三个低掩体读取 `GameSimulation.GetCoverPositions(stage,route)`，与 AI 探头位置一致。每次只激活一个站点。
- 16 处地点包括电报巷、银行门前及大厅、夜码头、跑马场、基地、教堂、白渡桥、使馆、民宅、俱乐部、追车街道、小镇、司令部和官邸。按关启停；程序化静态细节按材质和空间格合批，目标和敌人单独更新。内容及改编边界见上一级 `CAMPAIGN_REFERENCE.md`。
- 1.3 进一步拆成64处实建地点和官邸最终和室。合批网格名称包含关卡/站点，动态载具、人质、油桶和补给由 `ShanghaiRouteEncounter` 管理；角色在真实 `spawn` 事件时才实例化，终态结束即回收。
- GLB 建筑的门窗有实心背板，并非开放室内；代理跟随实心主体，保留装饰凹口。真正开放的牌坊只对柱和横梁设置碰撞，不封住中央通道。装饰雨棚、灯笼、招牌和电线不添加挡弹碰撞。
- HDR 按设备预算导入为每面 128–512px 的 HDR cubemap，供天空和自定义反射共用；战役使用明亮午后、亮阴云、金橙黄昏、通透夜战/暖光室内四套模板，逐站调整 Trilight 环境光、指数雾和单一方向光。夜码头采用冷蓝月光，银行、教堂、实验室与和室使用清晰暖光填充；不烘焙 Lightmap，不增加运行时反射探针、屏幕空间反射、Bloom 或景深。
- URP 使用 Forward、Single Pass Instanced XR、4x MSAA、SRP Batcher、40m 主光阴影、三级联、2048 阴影图和低质量软阴影。局部灯不开阴影，每物体最多两盏附加像素灯；不启用 HDR 相机目标和深度/颜色拷贝。保留模型面数和近景细节；真机帧时间仍需单独验收。
- 准心使用 `Resources/ShanghaiVR/StereoOverlayUnlit.shader` 的立体 overlay pass，避免斜面深度裁剪；observer→contact 查询阻止它透过无关前景。其他弹体和特效不使用该 overlay。
- 静态环境标记 `BatchingStatic` / `OccludeeStatic`，重复实例使用 `sharedMaterials`；材质启用 GPU instancing。具体合批收益取决于 shader 和 Unity 构建结果，未声称已达到目标 draw calls。
- 战役静态网格在生成/合批时保持可读，场景保存前通过序列化 `m_IsReadable` 关闭 CPU 可读副本；下次生成会重新开启。敌人换装和交互所需 GLB 网格不在此处理范围。
- glTFast 内嵌贴图不走普通 `TextureImporter`。生成共享材质时改绑同一交付资源的源贴图，才可使用 Android ASTC：法线、ORM、装备和招牌为 4×4，其他颜色为 6×6。法线为 NormalMap、ORM 非 sRGB，颜色为 sRGB；保留最高 2048px 的源图、1K 摄影扫描 PBR 与 2048×1024 招牌分辨率。士兵/军官生成共享材质派生 prefab，原 GLB 不改。
- 生成的材质、天空和敌人派生 prefab 位于 `Assets/ShanghaiVR/Settings/`。不要手改正在生成的 `ShanghaiMain.unity`，后续调整应改生成器再重建。

## 三、完全不插 USB 线安装到 PICO 4 Ultra

以下任选一种无线安装方式：

- **方式 1（最省事：局域网浏览器直接下载安装）**
  1. 在 Mac 上从 APK 目录启动服务：`python3 -m http.server 8090 --bind 0.0.0.0 --directory /Users/bytedance/hub/shanghai-vr/build-apk`。
  2. 确保 Mac 和 PICO 连着同一个 Wi-Fi。
  3. 戴上 PICO 打开浏览器，访问 `http://<你的Mac局域网IP>:8090/shanghai-vr-pico4u.apk` 下载。
  4. 下载完成后在 PICO **文件管理 -> 下载** 里直接点击 `shanghai-vr-pico4u.apk` 安装（首次需允许「安装未知来源应用」）。
- **方式 2（PICO 手机 App 无线传文件）**：把 APK 发到手机，通过 PICO 互联 / 局域网传输传进头显文件管理器点击安装。

安装完成后，在 PICO 应用库的「未知来源」里直接点图标即可离线全屏进入 360° VR 游玩，不再依赖电脑或浏览器。

## 四、验收边界

场景生成器修改本身不能证明 APK 可运行或 PICO 帧率达标。新包需执行 Unity 编译、模拟/场景检查、真实 PlayMode、全战役 Physics 通关及 GPU 图形检查，核对版本、签名、ARM64/OpenXR 库、包大小和下载哈希；旧包不代表本轮验证。

**1.1.1 已由用户在 PICO 4 Ultra 确认可玩。1.4.3 的新增内容仍需要本版本真机验收**：OpenXR 控制器映射、Floor tracking、360° 双目观看、站立/蹲下掩体、枪口与装备握持、左手取雷与投掷、白色准心双眼可读性、HUD 中文、纹理/反射、阴影、帧时间和持续游玩稳定性。历史 Chromium/IWER 截图及统计来自 Web 版，不能移作 Unity 或 PICO 的验收证据。

## 五、GitHub 自动构建

流程、授权 Secret 和固定签名配置见 [UNITY_CI.md](../UNITY_CI.md)。推送 `main` 中的 Unity 源码修改会触发，也可手动运行；每次从无 Library / Settings / 主场景的检出重新生成。自动包执行输入配置与采样边沿、模拟规则和场景结构检查；完整 PlayMode、Graphics 与 PICO 真机验收仍须另跑。
