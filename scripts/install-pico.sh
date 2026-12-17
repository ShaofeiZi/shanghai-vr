#!/usr/bin/env bash
set -euo pipefail

ADB=$(command -v adb || echo "/Applications/Unity/Hub/Editor/2022.3.55f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
APK="/Users/bytedance/hub/shanghai-vr/build-apk/shanghai-vr-pico4u.apk"

if [[ ! -x "$ADB" ]]; then
  echo "未找到 adb：$ADB"
  exit 1
fi

if [[ ! -f "$APK" ]]; then
  echo "未找到 APK：$APK"
  exit 1
fi

echo "=== 检测已连接的 PICO 4 Ultra ==="
"$ADB" devices -l

if ! "$ADB" get-state >/dev/null 2>&1; then
  echo ""
  echo "暂未检测到已授权的设备。请确认："
  echo "1. PICO 4 Ultra 已开启开发者模式与 USB 调试"
  echo "2. 戴上头显，在弹窗里点击「允许 USB 调试」"
  exit 1
fi

echo ""
echo "=== 正在安装 $(basename "$APK") ($(ls -lh "$APK" | awk '{print $5}')) ==="
"$ADB" install -r -d "$APK"
echo "✓ 安装完成！可以在 PICO 4 Ultra 的「未知来源」/ 应用库里直接启动。"
