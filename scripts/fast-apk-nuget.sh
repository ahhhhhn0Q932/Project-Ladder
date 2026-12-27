#!/usr/bin/env bash
# 快速取 APK：从 NuGet 全球 CDN（globalcdn.nuget.org，本网络实测 ~3MB/s）下载 ProjectLadder.Apk 并解出 APK。
# 用法: bash scripts/fast-apk-nuget.sh [版本号]   （不传版本则自动取最新）
set -euo pipefail
OUT_DIR="${OUT_APK_DIR:-/sdcard/Download/DSH-Go}"
mkdir -p "$OUT_DIR"

python3 - "$OUT_DIR/Project-Ladder.apk" "${1:-}" <<'PY'
import sys, urllib.request, json, zipfile, io, time

out, ver = sys.argv[1], sys.argv[2]
if not ver:
    # 从搜索结果或用户名下查最新版本
    r = json.load(urllib.request.urlopen('https://azuresearch-usnc.nuget.org/query?q=packageid:ProjectLadder.Apk&prerelease=true&take=1', timeout=15))
    ver = r['data'][0]['version']

url = f'https://www.nuget.org/api/v2/package/ProjectLadder.Apk/{ver}'
t0 = time.time()
data = urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'PL'}), timeout=120).read()
print(f"下载 {ver}: {len(data)/1024/1024:.1f} MiB 用时 {time.time()-t0:.1f}s")

z = zipfile.ZipFile(io.BytesIO(data))
apk = [n for n in z.namelist() if n.endswith('.apk')][0]
with open(out, 'wb') as f:
    f.write(z.read(apk))
print("APK 已保存到:", out)
PY
ls -lh "$OUT_DIR/Project-Ladder.apk"
