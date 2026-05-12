#!/usr/bin/env bash
set -e

echo "============================================"
echo " Building DicewareGen"
echo "============================================"

# Detect OS for runtime identifier
OS="$(uname -s)"
case "$OS" in
  Linux*)   RID="linux-x64" ;;
  Darwin*)  RID="osx-x64"   ;;
  *)        RID="linux-x64" ;;
esac

echo "Target: $RID"

dotnet publish DicewareGen.csproj -c Release -r "$RID" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -o ./publish

echo ""
echo "[OK] Built: publish/DicewareGen"
echo ""
echo "Usage examples:"
echo "  ./publish/DicewareGen                        (interactive wizard)"
echo "  ./publish/DicewareGen -w 6 -n 2 -s 2 -c     (6 words + 2 digits + 2 specials)"
echo "  ./publish/DicewareGen --count 10 -w 5 --sep -"
