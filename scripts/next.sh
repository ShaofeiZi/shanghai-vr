#!/usr/bin/env bash
set -euo pipefail

# 自动更新的下一步 Unity 执行脚本（当前步骤：Batch 8 真机 P0 Shader 修复 + 招牌/地面修正 + 全量校验 + PICO 4 Ultra APK 重新打包）
UNITY="/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity"
REPO="/Users/bytedance/hub/shanghai-vr"
PROJ="$REPO/unity-project"
OUT="/tmp/shanghai-vr-batch8"
APK="$REPO/build-apk/shanghai-vr-pico4u.apk"

mkdir -p "$OUT"
rm -f "$OUT"/*.log
cd "$REPO"

run_unity_step() {
  local idx="$1"
  local total="$2"
  local label="$3"
  local logfile="$4"
  shift 4

  local start_pct=$(( (idx - 1) * 100 / total ))
  local end_pct=$(( idx * 100 / total ))
  local t0
  t0=$(date +%s)
  local frames=('⠋' '⠙' '⠹' '⠸' '⠼' '⠴' '⠦' '⠧' '⠇' '⠏')
  local fi=0

  SHANGHAI_VR_CHECKS_OUTPUT="$OUT" "$UNITY" "$@" -logFile "$logfile" &
  local pid=$!

  while kill -0 "$pid" 2>/dev/null; do
    local now elapsed mm ss size_bytes size_str last_line pct
    now=$(date +%s)
    elapsed=$(( now - t0 ))
    mm=$(( elapsed / 60 ))
    ss=$(( elapsed % 60 ))

    if [[ -f "$logfile" ]]; then
      size_bytes=$(stat -f%z "$logfile" 2>/dev/null || echo 0)
      if (( size_bytes >= 1048576 )); then
        size_str=$(awk -v b="$size_bytes" 'BEGIN{printf "%.1fMB", b/1048576}')
      else
        size_str="$(( size_bytes / 1024 ))KB"
      fi
      last_line=$(tail -n 12 "$logfile" 2>/dev/null | tr '\r' '\n' | sed -e 's/^[[:space:]]*//' -e '/^$/d' | tail -n 1 | cut -c1-58)
    else
      size_str="0KB"
      last_line="启动 Unity 中..."
    fi

    local step_span=$(( end_pct - start_pct ))
    local est_add=$(( elapsed * step_span / 65 ))
    if (( est_add >= step_span )); then est_add=$(( step_span - 1 )); fi
    pct=$(( start_pct + est_add ))

    printf "\r\033[K[%d/%d | %3d%%] %s %02d:%02d | 日志 %s | %s: %s" \
      "$idx" "$total" "$pct" "${frames[$fi]}" "$mm" "$ss" "$size_str" "$label" "${last_line:-运行中...}"
    fi=$(( (fi + 1) % ${#frames[@]} ))
    sleep 1
  done

  set +e
  wait "$pid"
  local rc=$?
  set -e

  local elapsed=$(( $(date +%s) - t0 ))
  local mm=$(( elapsed / 60 ))
  local ss=$(( elapsed % 60 ))

  if (( rc == 0 )); then
    printf "\r\033[K[%d/%d | %3d%%] ✓ %s 完成 (%02d:%02d)\n" "$idx" "$total" "$end_pct" "$label" "$mm" "$ss"
  else
    printf "\r\033[K[%d/%d | FAIL] ✗ %s 失败 (退出码 %d, 耗时 %02d:%02d)\n" "$idx" "$total" "$label" "$rc" "$mm" "$ss"
    echo "---- 最近 30 行日志 ($logfile) ----"
    tail -n 30 "$logfile" 2>/dev/null || true
    exit "$rc"
  fi
}

echo "=== Batch 8 真机 Shader 修复 + 场景修正 + 全量校验 + PICO 4 Ultra APK 打包（共 8 步）==="

run_unity_step 1 8 "BuildMainScene (更新场景与 Shader 保留材质)" "$OUT/build-scene.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.BuildMainScene

run_unity_step 2 8 "RegressionChecks" "$OUT/regression.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRRegressionChecks.Validate

run_unity_step 3 8 "SimulationChecks" "$OUT/simulation.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRSimulationChecks.Validate

run_unity_step 4 8 "ValidateScene" "$OUT/scene.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.ValidateScene

# 注意：以下两个异步检查严禁加 -quit
run_unity_step 5 8 "RunPlayModeChecks" "$OUT/playmode.log" \
  -batchmode -nographics -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks

run_unity_step 6 8 "RunGraphicsChecks" "$OUT/graphics.log" \
  -batchmode -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunGraphicsChecks

run_unity_step 7 8 "RebuildPlayerBatch (APK)" "$OUT/build-apk.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRBuilderMenu.RebuildPlayerBatch

echo "[8/8 |  88%] 运行 APK 静态校验..."
python3 "$REPO/scripts/verify-apk.py" "$APK"
python3 "$REPO/scripts/test-verify-apk.py"
echo "[8/8 | 100%] ✓ APK 静态校验通过"

if [[ -f "$APK" ]]; then
  ls -lh "$APK"
fi

echo "=== NEXT_STEP_DONE: Batch 8 真机修复、全量验证与 PICO 4 Ultra APK 打包完成 (100%) ==="
