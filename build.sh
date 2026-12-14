#!/bin/bash
# Builds MacTools.dll against the game's own (stripped) assemblies + the native loader.
#   ./build.sh          -> dist/MacTools.dll (Russian, used by the local launcher)
#   ./build.sh en|uk|ru|pt-br -> dist/<lang>/MacTools.dll (translation from i18n/<lang>.txt)
set -e
P="$(cd "$(dirname "$0")" && pwd)"
LANG_ID="${1:-ru}"
OUT="$P/dist"; [ -n "$1" ] && OUT="$P/dist/$LANG_ID"
mkdir -p "$OUT" "$P/obj"
M="$HOME/Applications/My Dystopian Robot Girlfriend.app/Contents/Resources/Data/Managed"
export DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
python3 "$P/i18n/gen.py" "$LANG_ID" "$P/obj/Lang_table.cs"
CSC=$(ls -d $DOTNET_ROOT/sdk/*/Roslyn/bincore/csc.dll | tail -1)
REFS=()
for f in "$M"/*.dll; do REFS+=("-r:$f"); done
dotnet "$CSC" -nologo -nostdlib -noconfig -target:library -langversion:9 -optimize -nowarn:CS1701,CS1702,CS0162,CS0169,CS0219,CS0414 \
  -out:"$OUT/MacTools.dll" "${REFS[@]}" "$P"/src/*.cs "$P/obj/Lang_table.cs"
clang -arch arm64 -arch x86_64 -dynamiclib -O2 -o "$OUT/MacToolsLoader.dylib" "$P/src/loader.c"
echo "BUILD OK ($LANG_ID -> $OUT)"
