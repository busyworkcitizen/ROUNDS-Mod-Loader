#!/usr/bin/env bash
# Makes "ROUNDS Mod Loader.app" for one kind of Mac and zips it. Runs on a Mac (it needs codesign and ditto).
#   build/package-mac.sh osx-arm64 dist   -> dist/ROUNDS-Mod-Loader-Mac-Apple-chip.zip
#   build/package-mac.sh osx-x64 dist     -> dist/ROUNDS-Mod-Loader-Mac-Intel.zip
set -euo pipefail

rid="${1:?give osx-arm64 or osx-x64}"
out="${2:-dist}"
case "$rid" in
  osx-arm64) kind="Apple-chip" ;;
  osx-x64) kind="Intel" ;;
  *) echo "unknown Mac kind: $rid" >&2; exit 1 ;;
esac

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/src/RoundsModLoader/RoundsModLoader.csproj"
version="$(dotnet msbuild "$project" -getProperty:Version)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

dotnet publish "$project" -c Release -r "$rid" --self-contained true -p:DebugType=none -o "$work/publish"

app="$work/ROUNDS Mod Loader.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
cp "$root/build/mac/icon.icns" "$app/Contents/Resources/icon.icns"
sed "s/__VERSION__/$version/g" "$root/build/mac/Info.plist" > "$app/Contents/Info.plist"
chmod +x "$app/Contents/MacOS/RoundsModLoader"

# Signed without an Apple developer account ("ad-hoc"): Macs with an Apple chip won't run unsigned code at all.
# Every native file first, then the app around them.
find "$app/Contents/MacOS" -type f \( -name "*.dylib" -o -perm -u+x \) -print0 |
  while IFS= read -r -d '' f; do codesign --force --sign - "$f"; done
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"

mkdir -p "$out"
zip="$out/ROUNDS-Mod-Loader-Mac-$kind.zip"
rm -f "$zip"
ditto -c -k --keepParent "$app" "$zip"
echo "Made $zip (version $version)"
