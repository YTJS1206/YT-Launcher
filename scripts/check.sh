#!/usr/bin/env bash
# 本地 CI：构建 + 自检 + 契约漂移检查
set -euo pipefail
cd "$(dirname "$0")/.."

DOTNET=${DOTNET:-dotnet}

echo "== 构建 =="
$DOTNET build src/YTLauncher.App -v q --nologo

echo "== 自检 =="
$DOTNET run --project tools/YTLauncher.Probe -- selftest

echo "== 契约漂移检查 =="
tmp=$(mktemp -d)
$DOTNET run --project tools/YTLauncher.Contract -- "$tmp" > /dev/null

for f in rules maven substitute merge args; do
  if ! diff -q "contract/$f.json" "$tmp/$f.json" > /dev/null; then
    echo "契约漂移：$f.json"
    echo "  改行为后请重新生成：dotnet run --project tools/YTLauncher.Contract -- contract"
    diff -u "contract/$f.json" "$tmp/$f.json" | head -40 || true
    exit 1
  fi
done

rm -rf "$tmp"
echo "全部通过"
