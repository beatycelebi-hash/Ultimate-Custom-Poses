#!/bin/bash
# Builds the four language packages: packages/UltimateCustomPoses-<LANG>.zip
set -e
P="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$P/packages"
for L in ru en uk pt-br; do
  "$P/build.sh" "$L" | tail -1
  source "$P/pack/$L/strings.sh"
  ST="$P/obj/stage-$L"; rm -rf "$ST"; mkdir -p "$ST"
  APP="$ST/$APP_NAME.app"
  mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
  cp "$P/pack/launch.sh" "$APP/Contents/MacOS/launch"
  cp "$P/dist/$L/MacTools.dll" "$P/dist/$L/MacToolsLoader.dylib" "$P/pack/$L/strings.sh" "$APP/Contents/Resources/"
  [ -f "$P/pack/icon.icns" ] && cp "$P/pack/icon.icns" "$APP/Contents/Resources/icon.icns"
  cat > "$APP/Contents/Info.plist" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleExecutable</key><string>launch</string>
  <key>CFBundleIdentifier</key><string>local.badowlwitch.ultimatecustomposes.$L</string>
  <key>CFBundleName</key><string>$APP_NAME</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>NSHumanReadableCopyright</key><string>Ultimate Custom Poses by BadOwlWitch</string>
  <key>CFBundleIconFile</key><string>icon</string>
  <key>LSUIElement</key><true/>
</dict></plist>
PL
  cp "$P/pack/$L/README.txt" "$ST/$README_NAME"
  codesign -s - --force --deep "$APP" 2>/dev/null || true
  (cd "$ST" && ditto -c -k --sequesterRsrc . "$P/packages/UltimateCustomPoses-$(echo $L | tr a-z A-Z).zip")
  echo "packed $L"
done
ls -la "$P/packages"
