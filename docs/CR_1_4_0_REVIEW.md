# 血战上海滩 VR 1.4.0 代码审查

日期：2026-12-14。范围：另一个 Agent 本轮实现的画面改进、白色准心、左手独立手雷及相关回归。

**结论：当前保留 4 项 P2；审查发现的 1 项 P1 编译错误已追加改写，完整构建仍待验证。** 未发现 P0。两名独立复核者逐项确认了全部五个审查问题；P1 的后续改写由主审追加核对。审查中源码持续更新，本报告按保存的固定快照复核，并补充了结束前的修改状态。左手手雷的共享库存、右枪状态隔离和取消链路暂未发现确定的新缺陷。本次没有修改游戏源码或构建、安装游戏。

**[P1] 修正记录：只读网格属性赋值已改写，待完整构建验证。**

原问题：[ShanghaiVRModernArt.cs:20（固定快照）](file:///tmp/shanghai-vr-cr-v14/latest/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRModernArt.cs#L20)。当前改写：[项目源码:18–25](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRModernArt.cs#L18-L25)。

新增的 `SetCampaignMeshesReadable` 执行 `mesh.isReadable = readable`，但 Unity 2022.3.55f1 的 `Mesh.isReadable` 是只读属性。使用本机 Unity 自带 Mono/Roslyn 和实际 `UnityEngine.CoreModule.dll` 编译该最小片段，主审及两名复核者均得到：

```text
error CS0200: Property or indexer 'Mesh.isReadable' cannot be assigned to -- it is read only
```

该错误阻断审查快照的编辑器编译、场景生成和新出包。结束前已确认最新源码改用 `SerializedObject` 修改 `m_IsReadable`，原只读赋值已经移除。需重跑完整 Unity 编译、场景生成和构建，验证这轮改写。原交接构建成功日志早于这些追加修改。

**1. [P2] 同一碰撞体的前景遮挡被豁免，准心透过墙角显示。**

位置：[VRPlayerController.cs:1255–1256](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L1255-L1256)。

新代码用 `ZTest Always` 的 Overlay 绘制准心，并用 `ObserverBlocksAim` 检查头部到命中点的遮挡。它在前景首碰撞与枪口命中属于同一 Collider 时直接返回 `false`，没有区分这个碰撞体的正面和侧面。

可达的墙角复现：在同一水平面，墙范围为 `x=[-0.5,0.5]、z=[4.5,5.5]`，头部在 `(0,0)`，枪口在 `(0.65,0)`，枪口首碰撞为侧面 `(0.5,5.1)`。头部视线先遇到正面 `(0.441176,4.5)`，比命中点早约 0.603 米；身份豁免仍允许 Overlay 显示被墙遮住的准心。

建议按头部首碰撞与命中点的距离判断遮挡，保留接触点附近的小偏移容差，补充同一 BoxCollider 正面遮挡侧面命中点的验证。本次复现是几何和代码分支计算，未新增 GPU 或头显验证。

**2. [P2] 缺少方案要求的准心开关。**

位置：[VRPlayerController.cs:1315–1316](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/VRPlayerController.cs#L1315-L1316)。

正常战斗中仅依据遮挡自动显示。控制器及 HUD 没有玩家可用的关闭入口，大小调节的最低比例为 0.7，也不能关闭。[既定方案:35–37](file:///Users/bytedance/abai/shanghai-vr/VISUAL_AND_HANDS_PLAN.md#L35-L37) 明确要求“保持可开关”。

建议提供独立显示选项，仅控制准心呈现，继续执行真实命中查询，并保持手雷轨迹独立。这是 1.4 方案遗漏；缺少 1.3 源码，不能认定为旧版开关的回归。

**3. [P2] 新增室外铺石覆盖最终和室的榻榻米。**

位置：[ShanghaiVRModernArt.cs:67–79（当前行号）](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRModernArt.cs#L67-L79)；[固定快照:63–75](file:///tmp/shanghai-vr-cr-v14/latest/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRModernArt.cs#L63-L75)。后续网格属性改写仅使此段移行，道路逻辑未变。

第 16 关第 4 站仍生成室外铺石。其顶面为 `y=0.010–0.016`，高于 [榻榻米顶面:752–753](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L752-L753) 的 `y=0.005`。长谷川出现后，[和室激活:81–85](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Scripts/ShanghaiCampaignWorld.cs#L81-L85) 没有隐藏道路，因此室内中央的大部分榻榻米被覆盖。

已有同机位截图可直接核对：[1.3 和室](file:///Users/bytedance/abai/shanghai-vr/qa-unity-v13/screenshots/final-duel-room.png)、[1.4 和室](file:///Users/bytedance/abai/shanghai-vr/qa-unity-v14/screenshots/final-duel-room.png)。建议修正地板层叠关系，或在和室启用时隐藏重叠铺石，保留之前的室外场景和原地面碰撞。

**4. [P2] 潮痕材质的缓存键遗漏墙材类型。**

位置：[ShanghaiVRBuilderMenu.cs:908–909](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L908-L909)。

不同墙材都调用 `WorldTint("MasonryRisingDamp", wall, …)`，但 [WorldTint:543–565](file:///Users/bytedance/abai/shanghai-vr/unity-project/Assets/ShanghaiVR/Editor/ShanghaiVRBuilderMenu.cs#L543-L565) 仅按名称缓存，命中即返回。正常生成顺序中首栋建筑使用 `GreyBrick`，后续 `StoneTrim`、`RedBrick`、`AgedPlaster` 的潮痕均复用首个灰砖材质，导致来源墙材参数失效。

当前生成资产也支持这一结论：潮痕的 BaseColor、Normal、ORM 三张纹理引用均与灰砖相同，石材使用另一组纹理。建议在该派生材质的名称及资产路径中加入 `wall`，使缓存按来源区分；改动可集中在这一调用处。

**画面反馈与下一轮重点**

[银行同机位对比](file:///Users/bytedance/abai/shanghai-vr/qa-unity-v14/screenshots/bank-back-street-before-after.jpg) 能看到铺路、门窗、沙袋和远景层次有改善。但人物轮廓、手枪近景和建筑重复感仍明显，离你希望的现代写实质感还有距离。下一轮建议优先改善人物、手和枪的近景资产，再调整建筑轮廓与光照；这属于美术方向建议，未计入上述代码缺陷。

先重跑完整编译和构建，验证 P1 改写，再处理四项 P2，针对准心、和室及不同墙材重做画面验证。PICO 上仍需验证双目准心、真实左手释放、双手同时操作、系统菜单恢复和持续帧时间。

**验证边界**

审查依据为固定的 1.4 源码快照、既定方案、原始验证日志及保留截图。已核对规则、Runtime、完整战役、Graphics 和 APK 构建的最终成功标记；这些是原执行记录，本轮没有重跑。1.3 仅保留可用哈希和截图，缺少可逐行比较的源码。

交接记录明确说明 1.4 未完成真机安装、试玩或帧率验收。桌面自动通关与截图不能证明这些项目通过。原始日志对应交接构建；输入、效果、规则、材质、网格优化等追加修改按另存快照完成了源码复核，本次没有核验这些追加修改的完整构建或真机结果。

固定证据目录为 `/tmp/shanghai-vr-cr-v14`，文件取用顺序为 `latest/`、`current/`、原始快照；候选与双复核回执摘要同目录保留。截止后追加核对了网格属性改写及准心绘制顺序；四项 P2 的相关逻辑仍成立。编译探针只验证实际 API 的原问题赋值，没有启动或改动 Unity 游戏工程。

交互式 CR 插件因工作区超过 1000 个文件未能捕获快照，本次采用固定源码快照和本 Markdown 报告交付。
