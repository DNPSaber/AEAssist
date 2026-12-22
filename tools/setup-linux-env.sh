#!/usr/bin/env bash
# 云端 Linux / Ubuntu 无头环境一键初始化脚本（幂等、非交互）：
# 安装缺失的 .NET 10 SDK 与 p7zip-full、拉取 Dalamud dev 依赖并预热 NuGet 缓存。
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

MISSING_PKGS=()
if ! (command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'); then
  MISSING_PKGS+=("dotnet-sdk-10.0")
fi

if ! command -v 7z >/dev/null 2>&1 && ! command -v 7zz >/dev/null 2>&1 && ! command -v 7za >/dev/null 2>&1; then
  MISSING_PKGS+=("p7zip-full")
fi

if [ "${#MISSING_PKGS[@]}" -gt 0 ]; then
  if ! command -v apt-get >/dev/null 2>&1; then
    echo "Error: missing required tool(s) (${MISSING_PKGS[*]}) and apt-get is not available." >&2
    exit 1
  fi
  APT_PREFIX=()
  if [ "$(id -u)" -ne 0 ] && command -v sudo >/dev/null 2>&1; then
    APT_PREFIX=(sudo)
  fi
  "${APT_PREFIX[@]}" apt-get update
  "${APT_PREFIX[@]}" env DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends "${MISSING_PKGS[@]}"
fi

if ! command -v node >/dev/null 2>&1; then
  echo "Error: node (>= 20) is required but not found on PATH." >&2
  exit 1
fi

if [ -f "$HOME/.bashrc" ]; then
  sed -i '/case \$- in/,/esac/d' "$HOME/.bashrc" 2>/dev/null || true
fi
mkdir -p "$HOME"
touch "$HOME/.bashrc"
grep -qxF 'export DOTNET_NOLOGO=true' "$HOME/.bashrc" || echo 'export DOTNET_NOLOGO=true' >> "$HOME/.bashrc"
grep -qxF 'export DOTNET_CLI_TELEMETRY_OPTOUT=true' "$HOME/.bashrc" || echo 'export DOTNET_CLI_TELEMETRY_OPTOUT=true' >> "$HOME/.bashrc"

export DOTNET_NOLOGO=true
export DOTNET_CLI_TELEMETRY_OPTOUT=true

REGION="${AEASSIST_DALAMUD_REGION:-cn}"
node tools/setup-dalamud-dev.mjs --region "$REGION"
node tools/setup-dalamud-dev.mjs --check

dotnet restore AEAssist4.Headless.slnf -p:Platform=x64 -nologo
dotnet restore acr/AEAssist.ACR.sln -p:Platform=x64 -nologo

echo "AEAssist4 Linux headless environment ready."
