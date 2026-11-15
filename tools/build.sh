#!/usr/bin/env bash
# Build the self-contained app into build/<target>.
# Usage: bash tools/build.sh [linux-x64|win-x64]
set -euo pipefail
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}" PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
target="${1:-linux-x64}"
out="$root/build/$target"
rm -rf -- "$out"
dotnet publish "$root/src/Panel/Panel.csproj" -c Release -r "$target" --self-contained true -o "$out"
cp -- "$root/LICENSE" "$out/"
cp -R -- "$root/licenses" "$out/licenses"
printf '\nBuilt %s\n' "$out"
[[ "$target" == linux-* ]] && printf 'Install with: bash tools/install.sh\n'
