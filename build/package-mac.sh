#!/usr/bin/env bash
# Makes "ROUNDS Mod Loader.app" for one kind of Mac and zips it. Runs on a Mac (it needs codesign and ditto).
#   build/package-mac.sh osx-arm64 dist   -> dist/ROUNDS-Mod-Loader-Mac-Apple-chip.zip
#   build/package-mac.sh osx-x64 dist     -> dist/ROUNDS-Mod-Loader-Mac-Intel.zip
set -euo pipefail

rid="${1:?give osx-arm64 or osx-x64}"
out="${2:-dist}"
case "$rid" in
  osx-arm64) kind="Apple-chip"; arch="arm64" ;;
  osx-x64) kind="Intel"; arch="x86_64" ;;
  *) echo "unknown Mac kind: $rid" >&2; exit 1 ;;
esac

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/src/RoundsModLoader/RoundsModLoader.csproj"
version="$(dotnet msbuild "$project" -getProperty:Version)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# One file for the app's own code; the native libraries stay next to it as separate files. A Mac only
# signs an app whose Contents/MacOS holds nothing but native code, so the .dll files must not be loose there.
dotnet publish "$project" -c Release -r "$rid" --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=none -o "$work/publish"

app="$work/ROUNDS Mod Loader.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
cp "$root/build/mac/icon.icns" "$app/Contents/Resources/icon.icns"
sed "s/__VERSION__/$version/g" "$root/build/mac/Info.plist" > "$app/Contents/Info.plist"
chmod +x "$app/Contents/MacOS/RoundsModLoader"
echo "In Contents/MacOS:"
ls -l "$app/Contents/MacOS"

# Signed without an Apple developer account ("ad-hoc"): Macs with an Apple chip won't run unsigned code at all.
# Every native library first, then the app around them (which signs its main program).
for f in "$app/Contents/MacOS/"*; do
  name="$(basename "$f")"
  if ! file -b "$f" | grep -q "Mach-O"; then
    echo "Not native code, a Mac won't sign the app with it in Contents/MacOS: $name" >&2
    exit 1
  fi
  [ "$name" = "RoundsModLoader" ] && continue
  codesign --force --sign - "$f"
done
codesign --force --sign - "$app"
codesign --verify --deep --strict --verbose=2 "$app"

# Waits up to 60 seconds for the app started in the background to close; returns its exit code.
finish() {
  for _ in $(seq 1 60); do
    kill -0 "$1" 2>/dev/null || break
    sleep 1
  done
  if kill -0 "$1" 2>/dev/null; then
    kill "$1"
    echo "The app didn't close by itself within 60 seconds" >&2
    return 1
  fi
  wait "$1"
}

if [ "$(uname -m)" = "$arch" ]; then
  # Start the finished app, when this Mac can run it: it opens its window, makes a zip of a test mod, drops
  # it and puts it in (src/RoundsModLoader/SmokeTest.cs), then closes by itself.
  "$app/Contents/MacOS/RoundsModLoader" --smoke-test &
  finish $! || { echo "The app failed its smoke test (see above)" >&2; exit 1; }
  echo "The app started, handled a zip of mods and closed normally"

  # Moved while open: a Mac lets people move an app, or replace it with a newer version, while it is open,
  # and the app then can't load the parts it hasn't used yet. It must notice (src/RoundsModLoader/ProgramFile.cs)
  # and ask to be opened again.
  signal="$work/moved-test"
  mkdir -p "$signal" "$work/elsewhere"
  "$app/Contents/MacOS/RoundsModLoader" --smoke-test-moved "$signal" &
  pid=$!
  for _ in $(seq 1 60); do
    [ -e "$signal/ready" ] && break
    sleep 1
  done
  mv "$app" "$work/elsewhere/"
  touch "$signal/go"
  noticed=1
  finish "$pid" || noticed=0
  mv "$work/elsewhere/ROUNDS Mod Loader.app" "$app"
  [ "$noticed" = 1 ] || { echo "The app didn't notice that it was moved while open (see above)" >&2; exit 1; }
  echo "Moved while open: the app noticed and asks to be opened again"
fi

mkdir -p "$out"
zip="$out/ROUNDS-Mod-Loader-Mac-$kind.zip"
rm -f "$zip"
ditto -c -k --keepParent "$app" "$zip"
echo "Made $zip (version $version)"
