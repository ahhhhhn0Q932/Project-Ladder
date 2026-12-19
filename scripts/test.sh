#!/usr/bin/env bash
# 运行全部测试。产物放 /tmp：/sdcard 是 FUSE，.NET 无法从那里加载 e_sqlite3 原生库。
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
ARTIFACTS="${LADDER_TEST_ARTIFACTS:-/tmp/ladder-test-artifacts}"
dotnet test --artifacts-path "$ARTIFACTS" "$@"
