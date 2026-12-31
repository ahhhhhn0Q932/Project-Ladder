#!/usr/bin/env bash
# 生成固定 Android 发布签名密钥，并打印 GitHub Secrets 需要填的 4 个值。
# 用法: bash scripts/gen-android-signing.sh [输出路径，默认 $HOME/ladder-release.keystore]
# 默认密码已预设 081202，如需更换可传环境变量: ANDROID_KEYSTORE_PASSWORD=xxx bash scripts/gen-android-signing.sh
# 注意：生成的密钥文件不要提交到仓库，也不要放进 /sdcard/github；丢失后无法再覆盖安装同一签名。
set -euo pipefail
OUT="${1:-$HOME/ladder-release.keystore}"
ALIAS="${ANDROID_KEY_ALIAS:-ladderrelease}"
PASS="${ANDROID_KEYSTORE_PASSWORD:-081202}"

if [ -f "$OUT" ]; then
  echo "已存在密钥文件：$OUT（不覆盖，直接使用）。"
else
  keytool -genkeypair -v -keystore "$OUT" -alias "$ALIAS" \
    -keyalg RSA -keysize 2048 -validity 10000 \
    -storepass "$PASS" -keypass "$PASS" \
    -dname "CN=Project-Ladder,O=ahhhhhn0Q932,C=CN"
fi

echo
echo "================ 请在 GitHub 仓库 Settings → Secrets and variables → Actions 里新建以下 4 个 secret ================"
echo "1) ANDROID_KEYSTORE_BASE64  ← 复制下面这一整行（不含说明）："
base64 < "$OUT" | tr -d '\n'; echo
echo "2) ANDROID_KEYSTORE_PASSWORD  ← $PASS"
echo "3) ANDROID_KEY_ALIAS  ← $ALIAS"
echo "4) ANDROID_KEY_PASSWORD  ← $PASS"
echo "=============================================================================================="
echo "密钥文件位置（请备份，勿上传公开仓库）：$OUT"
echo "首次改用固定签名后，手机上已安装的旧版（Debug 签名）需要卸载一次；之后就能直接覆盖更新。"
