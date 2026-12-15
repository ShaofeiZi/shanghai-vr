#!/usr/bin/env bash
set -euo pipefail

# 自动更新的下一步 Unity 执行脚本（当前步骤：Phase 1 + Phase 2 重构回归验证）
UNITY="/Applications/Unity/Hub/Editor/2022.3.55f1/Unity.app/Contents/MacOS/Unity"
REPO="/Users/bytedance/hub/shanghai-vr"
PROJ="$REPO/unity-project"
OUT="/tmp/shanghai-vr-refactor"

mkdir -p "$OUT"
rm -f "$OUT/regression.log" "$OUT/sim.log" "$OUT/validate.log" "$OUT/playmode.log"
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

  "$UNITY" "$@" -logFile "$logfile" &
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

    # 结合步骤区间和耗时平滑估算当前进度（封顶到 end_pct-1，完成后跳到 end_pct）
    local step_span=$(( end_pct - start_pct ))
    local est_add=$(( elapsed * step_span / 35 ))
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

echo "=== 开始 Phase 1 + Phase 2 重构回归验证（共 4 步，预计 ~1-2 分钟）==="
run_unity_step 1 4 "RegressionChecks" "$OUT/regression.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRRegressionChecks.Validate

run_unity_step 2 4 "SimulationChecks" "$OUT/sim.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRSimulationChecks.Validate

run_unity_step 3 4 "ValidateScene" "$OUT/validate.log" \
  -batchmode -nographics -quit -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.ValidateScene

# 注意：异步 PlayMode 检查严禁加 -quit
run_unity_step 4 4 "RunPlayModeChecks" "$OUT/playmode.log" \
  -batchmode -nographics -projectPath "$PROJ" \
  -executeMethod ShanghaiVR.EditorTools.ShanghaiVRReleaseChecks.RunPlayModeChecks

echo "=== NEXT_STEP_DONE: 重构回归 4 步全部通过 (100%) ==="
