#!/usr/bin/env bash
set -euo pipefail

ADB=$(command -v adb || echo "/Applications/Unity/Hub/Editor/2022.3.55f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
DEST="/Users/bytedance/hub/shanghai-vr/pico-screenshots"

mkdir -p "$DEST"

if ! "$ADB" get-state >/dev/null 2>&1; then
  echo "未检测到已授权的 PICO 4 Ultra，请确认头显已点「允许 USB 调试」。"
  "$ADB" devices -l
  exit 1
fi

echo "=== 扫描 /sdcard/Pictures/Screenshots ==="
FILES=$("$ADB" shell 'find /sdcard/Pictures/Screenshots -maxdepth 3 -type f \( -iname "*.png" -o -iname "*.jpg" -o -iname "*.jpeg" -o -iname "*.webp" \) 2>/dev/null' | tr -d '\r' | sort -r | head -n 20 || true)

if [[ -z "$FILES" ]]; then
  echo "未匹配到图片文件，列出目录完整内容："
  "$ADB" shell "ls -laR /sdcard/Pictures/Screenshots"
  exit 0
fi

FOUND=0
while IFS= read -r f; do
  [[ -z "$f" ]] && continue
  echo "拉取：$(basename "$f")"
  "$ADB" pull "$f" "$DEST/" >/dev/null
  FOUND=$((FOUND + 1))
done <<< "$FILES"

echo ""
echo "✓ 共拉取 $FOUND 张截图到：$DEST"
ls -lh "$DEST"
