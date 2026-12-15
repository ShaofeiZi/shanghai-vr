# 1.4.3 修复与构建验收

日期：2026-12-14。引擎保持 Unity 2022.3.55f1；目标仍是 PICO 4 Ultra。1.4.2 的 commit / APK 保留作对照，不重写其交付记录。

## 已修复

1. **PICO 输入绑定（P1）**：pico4s / pico4 两个最终 action map 均增加 `/input/thumbstick/click`，Binary 类型、`Primary2DAxisClick` usage，覆盖左右手。回归检查实际生成的动作表，并从真实采样边沿检测器进入菜单相机选项和战斗准心分派；不以直接调用 `ToggleReticle()` 冒充绑定验收。
2. **Editor 存档保护（P1）**：验收进入 PlayMode 前分配独立 PlayerPrefs namespace，跨 domain reload / OnDisable / OnApplicationQuit 保持隔离。完成后先退出 PlayMode，在 EnteredEditMode 后恢复、保存和读回六个原键，最后才清快照和输出结果。正式 APK 的键名及 checkpoint schema 均不变。
3. **命中叉独立可见性（P2）**：观察者分别查询命中点 A 与当前准心 B；A 被挡、B 清楚时隐藏 A，A 清楚、B 被挡时仍能显示 A；全局关闭与暂停仍会关闭命中叉。
4. **近接触遮挡（P2）**：先比较接触 Collider / 表面，不再将接触点前 2.5cm 内的任意前景放行；独立薄板和同 BoxCollider 近棱边均有实际 Physics 回归。
5. **准心验收（P2）**：距离夹具隔离到专用 layer，每档核对首碰撞确为被移动墙面及实际接触距离；图形使用同机位开关准心差分，分别检查中心及四臂，并比较 70% / 100% / 160% 的投影像素尺寸。
6. **最终和室（P2）**：第 16 关第 4 站不再生成人行道 / 路沿，榻榻米增加实际地面 Collider；验证中央、左右 x=5.68 / 6m 的首个地面命中和 0.005m 顶面，不能只检查铺石对象名。
7. **握把缺样（P2）**：记录采样有效性。已追踪但握把数字 / 模拟值都不可读时取消本次取雷，不生成释放边沿；需有效归零才能重新取雷。额外记录仅一帧的 B/Y 持续状态丢失，取消由缺样清空的旧手势，同时保留另一手的真实暂停松开。回归走“握住 → 缺样 → 仍握住 → 松手”，确认无弹体、库存不变。
8. **空帧成本（P2）**：空弹体池先返回，去掉相邻的重复 SyncTransforms；玩家复用 Step 事件缓冲区，保留外部 `Step(delta)` 返回独立列表的原契约。这是代码与回归结果，不是 PICO 帧时间达标声明。

## 新 APK

- 文件：`build-apk/shanghai-vr-1.4.3-pico4u.apk`；默认 `shanghai-vr-pico4u.apk` 同步为此新包。
- versionName：`1.4.3`；versionCode：`9`；应用 ID：`com.shanghaivr.pico`。
- 大小：92,197,341 字节。
- SHA-256：`2d3e0c671873603085d6fb675720cf39a2a61abe5b79db4879945425a26174df`。
- APK ZIP CRC、Android manifest、ARM64-only IL2CPP / Unity / OpenXR 库均已核对。
- `apksigner verify` 通过；证书 SHA-256 与旧 1.4.2 同为 `fcdef862bdbe4f7b578212e127748c2bf3e2f7be351a387bc51a5792ebe48510`。满足同包名、递增 versionCode、相同证书的覆盖安装条件；尚未在头显执行实际升级。

## 本轮已执行的验收

- 补修前真实 action-map 测试失败：`Missing/duplicate thumbstick click usage: /interaction_profiles/bytedance/pico4s_controller`；补修后两个 profile / 边沿 / 控制分派通过。
- 规则检查：**797,925 条断言**；复用缓冲区额外回归通过。
- 场景结构：64 地点 Physics、三个追踪引用、GLB / 材质 / 静态网格及和室两侧地面检查通过。
- Runtime、全 16 关 / 64 地点 Physics 战役、Graphics 正常路径均返回 0。
- Runtime / Campaign / Graphics 分别在 Playing 中注入失败、超时，六个异常路径均按预期返回 1，均有 `PICO_PREFS_FINALIZED_AFTER_PLAYMODE`。
- 每个案例的新 Editor 进程在启动时核对前一进程退出后的六个持久键；最后再由独立进程导出核对，内容逐字一致。原有 **5 个存在键和 1 个缺失键** 的值及存在性保持不变；原存档快照仅留本机，未入库。
- Graphics：**116 张 1280×720 PNG**。背景差分五区全部非空；正面 13×13、37° 斜面 14×13；70% / 100% / 160% 实测 9×9 / 13×13 / 21×22。
- Python APK 校验脚本 6 项测试及 GameCI 输出复制回归通过；GitHub workflow 通过 actionlint；`git diff --check` 通过。

## 冷目录与证据边界

本轮从 Git 管理的源文件复制到新目录 `/tmp/shanghai-vr-143-cold`，初始不含 Library、Settings、主场景或旧 APK；在其中导入并重新生成场景，再重新配置 XR/URP、以 `CleanBuildCache` 执行 Player 构建；最后补修缺样 B/Y 边缘后再次清 Player 缓存重包，并重跑整个验收矩阵。期间的测试夹具清理和配置重载失败日志也保留，不能将中间失败写成“一次全流程成功”。最终 APK 使用此新目录，不使用原工作区的生成场景或旧 Player 构建结果。

本机证据位于 `qa-unity-v143/logs/`、`qa-unity-v143/checks/`，按 `.gitignore` 保留本地、不推 GitHub。当前工作区的 1.4.2 生成缓存 / 场景没有被覆盖；在当前工程进入 Unity 调试时，应运行 `BuildAllBatch` 重新生成。已有冷目录仅改玩家代码后的快速重包入口是 `RebuildPlayerBatch`，仍会重新配置并执行完整同步规则 / 场景检查。

以上是 Unity 桌面 / Physics / GPU 图形验证，**不是 PICO 真机控制器、双目、持续帧时间或发热验收**。下一步应对这份新包覆盖安装，测试真实摇杆点击、握把缺样 / 重连、双手并行操作、双眼近贴面与斜面准心及持续性能。

## GitHub 自动构建

已添加 `.github/workflows/pico-apk.yml`：main 源码改动或手动触发，在托管 Ubuntu runner 上固定 Unity / action 版本、从源文件冷生成、固定签名、校验包版本 / 旧证书 / SHA-256 并上传 artifact。完整配置见 [UNITY_CI.md](UNITY_CI.md)。

目前还需提供 Unity 授权 / 账户及旧包对应的 Android keystore Secret，未擅自上传本机许可证、账户密码或私钥。缺项时 preflight 明确失败；工作流文件与本机 APK 成功不等于云端已经成功出包。
