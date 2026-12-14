# Unity / PICO GitHub 自动构建

## 已实现的流程

`.github/workflows/pico-apk.yml` 在 `main` 的 Unity 源码、包配置、APK 校验脚本或流程修改时自动执行；也支持 GitHub Actions 的 **Run workflow**。

- GitHub 托管 Ubuntu 22.04 runner + 固定 SHA 的 GameCI v4，不在开发者 Mac 上安装长期 runner。
- Unity 2022.3.55f1，Android ARM64 / IL2CPP / OpenXR / Vulkan。
- 不恢复 Library 缓存；从源码重新导入 GLB、生成 Settings 和主场景，并使用 `CleanBuildCache` 构建 Player。
- 先运行两个 PICO profile 的最终 action map 检查、按钮边沿/缺样回归、近贴面遮挡及 A/B 命中叉独立可见性、模拟规则和 64 地点场景检查。
- 核对应用 ID / 版本和与旧 1.4.2 相同的签名证书，产出 `shanghai-vr-pico4u.apk`、SHA-256、公开签名信息和 ARM64/OpenXR 库清单，作为 Actions artifact 保留 14 天。
- 不自动创建 Release、不自动安装到头显、不上传开发者存档或密钥。

**当前尚未配置授权和签名 Secret，云端构建不能直接成功。** 缺项时流程明确失败并列出 Secret 名称，不把跳过构建伪装成绿灯。已安装的本机 Unity 授权不等于 GitHub 托管 runner 已获授权。

## 一次性配置

进入仓库 **Settings → Secrets and variables → Actions**，添加：

| Secret | 内容 |
|---|---|
| `UNITY_LICENSE` | Unity Personal 的合法 `.ulf` 授权内容；与 `UNITY_SERIAL` 二选一 |
| `UNITY_SERIAL` | Unity Pro 等支持该方式的有效序列号；与 `UNITY_LICENSE` 二选一 |
| `UNITY_EMAIL` | 用于 CI 授权的 Unity 账户邮箱 |
| `UNITY_PASSWORD` | 对应 Unity 账户密码 |
| `ANDROID_KEYSTORE_BASE64` | 与已有安装包证书一致的 keystore，以 Base64 编码 |
| `ANDROID_KEYSTORE_PASSWORD` | keystore 密码 |
| `ANDROID_KEY_ALIAS` | 该 keystore 中的签名 alias |
| `ANDROID_KEY_ALIAS_PASSWORD` | alias 密码 |

授权方式及席位限制按 Unity / GameCI 当前规则处理；不要为 CI 擅自退出本机 Unity Hub、返回本机许可证，或把 `.ulf` / `.keystore` 放进 Git。配置指引：https://game.ci/docs/github/activation/ 。

### 保证 1.4.2 → 1.4.3 覆盖升级

1. 先用 Android SDK 的 `apksigner verify --print-certs` 读取旧 1.4.2 APK 的证书 SHA-256。
2. 确认用于 CI 的 keystore 对应同一证书。旧包若使用本机 debug keystore，也必须使用同一份；云端临时生成的 debug key 不支持覆盖升级。
3. CI 使用固定签名；四个签名 Secret 缺任何一个都拒绝打包，不退回随机 debug key。
4. 新包的 versionName 是 `1.4.3`、versionCode 是 `9`，应用 ID 保持 `com.shanghaivr.pico`，正式玩家存档键和 schema 不变。
5. 下载新 artifact 后再次核对证书、包版本及 SHA-256，再在 PICO 上覆盖安装。生成 APK 不等于已完成头显验收；每次构建的下载校验使用该次 artifact 附带的 SHA-256，不要求与某次本机候选包的哈希相同。

## 本地构建与验收

以下命令不修改或删除当前工作区的 Library / 原 APK；冷构建时请使用只含入库源文件的新目录。

```sh
ROOT=/Users/bytedance/hub/shanghai-vr
UNITY=/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity
mkdir -p "$ROOT/qa-unity-v143/logs"
"$UNITY" -batchmode -nographics -quit -buildTarget Android \
  -projectPath "$ROOT/unity-project" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch \
  -logFile "$ROOT/qa-unity-v143/logs/build.log"
python3 "$ROOT/scripts/verify-apk.py" "$ROOT/build-apk/shanghai-vr-pico4u.apk"
```

`BuildAllBatch` 继续使用本机已有签名设置；`BuildAllBatchCI` 只在调用期间应用 CI 签名，另外将新 APK 同步到 GameCI 指定的 `-customBuildPath`，避免 action 的输出目录检查失败；随后在 `finally` 恢复设置、删除本次临时 key 文件。

异步验证**不要加 `-quit`**，方法自行等 PlayMode 退出、回调完成、存档核验后返回退出码：

| 检查 | `-executeMethod` 后缀 |
|---|---|
| Runtime | `ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks` |
| Campaign | `ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunCampaignChecks` |
| Graphics（不要 `-nographics`） | `ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunGraphicsChecks` |
| Runtime / Campaign / Graphics 注入失败 | 对应 `RunRuntimeFailureChecks` / `RunCampaignFailureChecks` / `RunGraphicsFailureChecks` |
| Runtime / Campaign / Graphics 注入超时 | 对应 `RunRuntimeTimeoutChecks` / `RunCampaignTimeoutChecks` / `RunGraphicsTimeoutChecks` |

可用环境变量 `SHANGHAI_VR_CHECKS_OUTPUT` 分开各次报告和图像。失败注入预期退出码为 1，但必须有 `PICO_PREFS_FINALIZED_AFTER_PLAYMODE` 标记；普通成功检查必须还有对应成功标记。

GitHub APK job 运行同步输入/规则/场景检查；完整 Runtime、Campaign、Graphics 与 PICO 实际输入、双眼/帧时间仍需另跑，不能凭 CI artifact 宣称 72/90Hz 或真机通过。
