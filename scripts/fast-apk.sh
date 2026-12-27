#!/usr/bin/env bash
# 手机本地快速获取/重打包 APK（无需网页下载、绕过 MAUI ARM64 workload 限制）：
# 1) 默认：git 拉取 apk-dist 分支上的最新云端 APK，复制到 /sdcard/Download/DSH-Go/（走 SSH，快）。
# 2) 加 --local：在本机编译最新的 Core / Data 托管 DLL，替换进基础 APK 并用本机 zipalign + apksigner 重新签名。
#    适用于改了 Core/Data/收集箱/同步等业务逻辑后的秒级出包。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_DIR="${OUT_APK_DIR:-/sdcard/Download/DSH-Go}"
mkdir -p "$OUT_DIR"

LOCAL_MODE=0
if [[ "${1:-}" == "--local" ]]; then
  LOCAL_MODE=1
fi

cd "$ROOT"
echo "== 拉取云端 APK 基础包分支 apk-dist（SSH git fetch）=="
timeout 180 git fetch origin apk-dist

CACHE_DIR="/tmp/ladder-apk-cache"
rm -rf "$CACHE_DIR"
mkdir -p "$CACHE_DIR"
git archive FETCH_HEAD | tar -x -C "$CACHE_DIR"

BASE_APK="$CACHE_DIR/Project-Ladder.apk"
if [[ ! -f "$BASE_APK" ]]; then
  echo "未找到 $BASE_APK" >&2
  exit 1
fi

if [[ "$LOCAL_MODE" -eq 0 ]]; then
  cp "$BASE_APK" "$OUT_DIR/Project-Ladder.apk"
  echo "已保存到 $OUT_DIR/Project-Ladder.apk"
  ls -lh "$OUT_DIR/Project-Ladder.apk"
  exit 0
fi

echo "== 本机编译 Core 与 Data 托管库 =="
dotnet build "$ROOT/src/Data/ProjectLadder.Data.csproj" -c Release --disable-build-servers -v q
CORE_DLL="$ROOT/src/Core/bin/Release/net8.0/ProjectLadder.Core.dll"
DATA_DLL="$ROOT/src/Data/bin/Release/net8.0/ProjectLadder.Data.dll"

echo "== 替换 DLL 并重打包 APK =="
WORK_APK="$OUT_DIR/Project-Ladder-unsigned.apk"
python3 - "$BASE_APK" "$WORK_APK" "$CORE_DLL" "$DATA_DLL" <<'PYEOF'
import sys, zipfile, os
base, out, core_dll, data_dll = sys.argv[1:5]
with zipfile.ZipFile(base, 'r') as zin, zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as zout:
    for info in zin.infolist():
        # 跳过签名文件，之后统一 apksigner 签名；Android 8+ v2 签名要求重新全签
        if info.filename.startswith('META-INF/'):
            continue
        if info.filename.endswith('ProjectLadder.Core.dll'):
            zout.writestr(info.filename, open(core_dll, 'rb').read())
            continue
        if info.filename.endswith('ProjectLadder.Data.dll'):
            zout.writestr(info.filename, open(data_dll, 'rb').read())
            continue
        zout.writestr(info, zin.read(info.filename))
print('repacked ok')
PYEOF

# 对齐
ALIGNED_APK="$OUT_DIR/Project-Ladder-aligned.apk"
zipalign -f -p 4 "$WORK_APK" "$ALIGNED_APK"

# 生成自签名密钥（首次自动生成）
KEYSTORE="/root/.android/debug.keystore"
if [[ ! -f "$KEYSTORE" ]]; then
  keytool -genkeypair -v -keystore "$KEYSTORE" -alias androiddebugkey \
    -keyalg RSA -keysize 2048 -validity 10000 \
    -storepass android -keypass android \
    -dname "CN=Android Debug,O=Android,C=US"
fi

run_apksigner() {
  java -jar /root/android/sdk/build-tools/35.0.0/lib/apksigner.jar "$@"
}
run_apksigner sign --ks "$KEYSTORE" --ks-key-alias androiddebugkey \
  --ks-pass pass:android --key-pass pass:android \
  --out "$OUT_DIR/Project-Ladder.apk" "$ALIGNED_APK"

rm -f "$WORK_APK" "$ALIGNED_APK"
run_apksigner verify --print-certs "$OUT_DIR/Project-Ladder.apk" | head -3
ls -lh "$OUT_DIR/Project-Ladder.apk"
echo "本地重打包完成：$OUT_DIR/Project-Ladder.apk"
