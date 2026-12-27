#!/usr/bin/env bash
# 快速取 APK：从 nuget.org（本网络实测 ~374KiB/s，远快于 GitHub）下载 ProjectLadder.Apk 包并解出 APK。
# 用法: bash scripts/fast-apk-nuget.sh [版本号]   （不传版本则自动取最新）
set -euo pipefail
OUT_DIR="${OUT_APK_DIR:-/sdcard/Download/DSH-Go}"
mkdir -p "$OUT_DIR"
PKG=projectladder.apk
VER="${1:-}"
if [ -z "$VER" ]; then
  VER="$(python3 -c "import urllib.request,json;print(json.load(urllib.request.urlopen('https://api.nuget.org/v3-flatcontainer/$PKG/index.json',timeout=20))['versions'][-1])")"
fi
echo "下载 NuGet 包 $PKG $VER ..."
URL="https://api.nuget.org/v3-flatcontainer/$PKG/$VER/$PKG.$VER.nupkg"
TMP="$(mktemp -d)/pkg.nupkg"
python3 - "$URL" "$TMP" <<'PY'
import urllib.request,sys
urllib.request.urlretrieve(sys.argv[1], sys.argv[2])
print("downloaded", sys.argv[2])
PY
python3 - "$TMP" "$OUT_DIR/Project-Ladder.apk" <<'PY'
import zipfile,sys
z=zipfile.ZipFile(sys.argv[1])
n=[x for x in z.namelist() if x.endswith('Project-Ladder.apk')][0]
open(sys.argv[2],'wb').write(z.read(n))
print("APK saved:", sys.argv[2])
PY
ls -lh "$OUT_DIR/Project-Ladder.apk"
echo "完成：可直接安装 $OUT_DIR/Project-Ladder.apk"
