#!/usr/bin/env bash
# Builds an unsigned HrtGame.app and zips it. Usage: installer/build-mac.sh [version]
# Chroma (>= 0.63) only bundles ARM64 macOS natives, so this targets osx-arm64 (Apple Silicon only).
set -euo pipefail

VERSION="${1:-0.1.0}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PUBLISH="$ROOT/artifacts/mac-publish"
APP="$ROOT/artifacts/mac/HRT Game.app"
OUT="$ROOT/artifacts/installer/HrtGame-mac-$VERSION.zip"

rm -rf "$PUBLISH" "$ROOT/artifacts/mac"
mkdir -p "$ROOT/artifacts/installer"

dotnet publish "$ROOT/src/HrtGame" -c Release -r osx-arm64 --self-contained -o "$PUBLISH"

mkdir -p "$APP/Contents/MacOS"
cp -R "$PUBLISH"/. "$APP/Contents/MacOS/"
find "$APP" -name '*.pdb' -delete
# The app may run from a read-only translocated path (Gatekeeper), but Chroma always extracts its
# natives to <app dir>/Natives and writes boot.json there. So ship both pre-populated:
# boot.json (with checksum verification skipped, so nothing is rewritten) and the extracted natives.
cp "$ROOT/installer/mac/boot.json" "$APP/Contents/MacOS/boot.json"
# Launching once extracts Natives/ (happens in a module initializer, before any window is created).
# It is expected to fail afterwards on a headless build machine, so ignore the exit code.
"$APP/Contents/MacOS/HrtGame" --smoke </dev/null >/dev/null 2>&1 || true
if ! ls "$APP/Contents/MacOS/Natives/"*.dylib >/dev/null 2>&1; then
  echo "Native libraries were not extracted into the app bundle" >&2
  exit 1
fi
ls "$APP/Contents/MacOS/Natives"
rm -rf "$APP/Contents/MacOS/Logs" "$HOME/hrtgame-crash.txt" "${TMPDIR:-/tmp}/hrtgame-crash.txt"
chmod +x "$APP/Contents/MacOS/HrtGame"

# Numeric-only version for the plist (strip any prerelease suffix)
PLIST_VERSION="${VERSION%%-*}"
cat > "$APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>HRT Game</string>
  <key>CFBundleDisplayName</key><string>HRT Game</string>
  <key>CFBundleIdentifier</key><string>com.adamfoneil.hrtgame</string>
  <key>CFBundleExecutable</key><string>HrtGame</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleVersion</key><string>$PLIST_VERSION</string>
  <key>CFBundleShortVersionString</key><string>$PLIST_VERSION</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF

# Ad-hoc sign (no developer account); keeps the bundle structurally valid.
codesign --force --deep -s - "$APP"

rm -f "$OUT"
ditto -c -k --keepParent "$APP" "$OUT"
echo "Mac build: $OUT"
