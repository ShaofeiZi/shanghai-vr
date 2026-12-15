#!/usr/bin/env bash
set -euo pipefail

# 自动更新的下一步 Unity 执行脚本（当前步骤：Batch 4 封版 APK 构建 + 静态校验）
UNITY="/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity"
REPO="/Users/bytedance/hub/shanghai-vr"
PROJ="$REPO/unity-project"
OUT="/tmp/shanghai-vr-batch4"

mkdir -p "$OUT"
cd "$REPO"

echo "[1/3] 构建 PICO 4 Ultra ARM64 IL2CPP APK (BuildAllBatch)..."
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildAllBatch \
  -logFile "$OUT/apk.log"

echo "[2/3] 运行 APK 静态校验 (verify-apk.py)..."
python3 scripts/verify-apk.py build-apk/shanghai-vr-pico4u.apk

echo "[3/3] 运行校验脚本单元测试 (test-verify-apk.py)..."
python3 scripts/test-verify-apk.py

echo "=== NEXT_STEP_DONE: APK 构建与静态校验全部通过 ==="
