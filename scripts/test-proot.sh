#!/usr/bin/env bash
# 在手机 proot 环境本地运行 Core 与 Data 单元测试（绕过 VSTest 在 proot 下误判进程架构的问题）。
# 电脑端与 GitHub Actions 请直接运行标准 `dotnet test`。
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
RUN_DIR="${LADDER_PROOT_RUN_DIR:-/tmp/ladder-proot-run}"
RUNNER_OUT="/tmp/ladder-proot-test-runner/out"

dotnet build "$ROOT/tests/Core.Tests" --disable-build-servers --no-restore -v q
dotnet build "$ROOT/tests/Data.Tests" --disable-build-servers --no-restore -v q
dotnet restore "$ROOT/scripts/proot-test" --ignore-failed-sources -p:RestoreSources="" --disable-build-servers >/dev/null 2>&1 || true
dotnet build "$ROOT/scripts/proot-test" -o "$RUNNER_OUT" --disable-build-servers --no-restore -v q

mkdir -p "$RUN_DIR"
rm -f "$RUN_DIR"/*.dll "$RUN_DIR"/*.json
rm -rf "$RUN_DIR/runtimes"
cp "$ROOT/tests/Core.Tests/bin/Debug/net8.0/"*.dll "$ROOT/tests/Core.Tests/bin/Debug/net8.0/"*.json "$RUN_DIR/"
cp "$ROOT/tests/Data.Tests/bin/Debug/net8.0/"*.dll "$ROOT/tests/Data.Tests/bin/Debug/net8.0/"*.json "$RUN_DIR/"
cp -r "$ROOT/tests/Data.Tests/bin/Debug/net8.0/runtimes" "$RUN_DIR/"

SQLITE_DIR="$RUN_DIR/runtimes/linux-arm64/native"
export LD_LIBRARY_PATH="${SQLITE_DIR:-}"
cd "$RUN_DIR"
dotnet "$RUNNER_OUT/proot-test.dll" "$RUN_DIR/ProjectLadder.Core.Tests.dll" "$RUN_DIR/ProjectLadder.Data.Tests.dll"
