#!/usr/bin/env bash
# 在 ZeroTermux / 电脑上生成一把固定的 Android 发布签名密钥，并打印要填入 GitHub Secrets 的 4 个值。
# 用法: bash scripts/gen-android-signing.sh [输出路径，默认 $HOME/ladder-release.keystore]
# 注意：生成的密钥文件不要提交到仓库，也不要放进 /sdcard/github 里；丢失后无法再覆盖安装同一签名。
set -euo pipefail
OUT="${1:-$HOME/ladder-release.keystore}"
ALIAS="${ANDROID_KEY_ALIAS:-ladderrelease}"

if [ -f "$OUT" ]; then
  echo "已存在密钥文件：$OUT（不覆盖）。下面直接打印需要填写的内容。"
else
  read -rsp "设置 keystore 密码（至少 6 位，记牢）: " PASS; echo
  read -rsp "再输入一次确认: " PASS2; echo
  if [ "$PASS" != "$PASS2" ]; then echo "两次密码不一致"; exit 1; fi
  if [ ${#PASS} -lt 6 ]; then echo "密码至少 6 位"; exit 1; fi
  keytool -genkeypair -v -keystore "$OUT" -alias "$ALIAS" \
    -keyalg RSA -keysize 2048 -validity 10000 \
    -storepass "$PASS" -keypass "$PASS" \
    -dname "CN=Project-Ladder,O=ahhhhhn0Q932,C=CN"
fi

echo
echo "================ 请在 GitHub 仓库 Settings → Secrets and variables → Actions 里新建以下 4 个 secret ================"
echo "1) ANDROID_KEYSTORE_BASE64  ← 复制下面这一整行（不含说明）："
base64 < "$OUT" | tr -d '\n'; echo
echo "2) ANDROID_KEYSTORE_PASSWORD  ← 你刚设置的 keystore 密码"
echo "3) ANDROID_KEY_ALIAS  ← $ALIAS"
echo "4) ANDROID_KEY_PASSWORD  ← 与 keystore 密码相同"
echo "=============================================================================================="
echo "另外：首次改用固定签名后，手机上已安装的旧版（Debug 签名）需要卸载一次；以后就能直接覆盖更新。"
echo "请妥善备份：$OUT"
