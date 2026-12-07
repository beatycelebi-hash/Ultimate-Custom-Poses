#!/bin/bash
# MacTools launcher: starts My Dystopian Robot Girlfriend (Mac version) with the mod injected.
R="$(cd "$(dirname "$0")/../Resources" && pwd)"
source "$R/strings.sh"
DATA="$HOME/Documents/$DATA_NAME"
mkdir -p "$DATA"
xattr -dr com.apple.quarantine "$R" 2>/dev/null

alert() { osascript -e "display alert \"MacTools\" message \"$1\" as critical" >/dev/null 2>&1; }

GAME=""
SAVED="$(cat "$DATA/game_path.txt" 2>/dev/null)"
for c in "$SAVED" \
  "$HOME/Applications/My Dystopian Robot Girlfriend.app" \
  "/Applications/My Dystopian Robot Girlfriend.app" \
  "$HOME/Desktop/My Dystopian Robot Girlfriend.app" "$HOME/Downloads/My Dystopian Robot Girlfriend.app"; do
  if [ -n "$c" ] && [ -d "$c" ]; then GAME="$c"; break; fi
done
if [ -z "$GAME" ]; then
  GAME="$(osascript -e "POSIX path of (choose file with prompt \"$MSG_CHOOSE\" of type {\"com.apple.application-bundle\"} default location (path to applications folder))" 2>/dev/null)"
  GAME="${GAME%/}"
  [ -z "$GAME" ] && exit 0
fi
if [ ! -f "$GAME/Contents/Resources/Data/Managed/GameAssembly.dll" ]; then
  alert "$MSG_NOTMONO"
  rm -f "$DATA/game_path.txt"
  exit 1
fi
echo "$GAME" > "$DATA/game_path.txt"
EXE="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$GAME/Contents/Info.plist" 2>/dev/null)"
[ -z "$EXE" ] && EXE="My Dystopian Robot Girlfriend"

export MACTOOLS_DLL="$R/MacTools.dll"
export MACTOOLS_DATA="$DATA"
export DYLD_INSERT_LIBRARIES="$R/MacToolsLoader.dylib"
# start the game directly (NOT via nohup/env: macOS strips DYLD_* when a system binary is in between)
exec "$GAME/Contents/MacOS/$EXE" >/dev/null 2>&1
