#!/usr/bin/env bash
set -euo pipefail

cd /Users/bytedance/hub/shanghai-vr
echo "推送 main 分支到 origin/main..."
git push origin main
echo "=== NEXT_STEP_DONE: 已全部推送到 origin/main ==="
