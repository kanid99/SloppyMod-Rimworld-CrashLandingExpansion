#!/bin/bash
# Builds the assembly the way the release does, then checks every game member it uses against the 1.7 game.
#   claude/tools/check.sh <folder with only the game's Assembly-CSharp.dll and UnityStubs.dll>
set -e
R=$(cd "$(dirname "$0")/../.." && pwd); G=$(cd "$1" && pwd); W=$(mktemp -d); trap 'rm -rf "$W"' EXIT
cd "$R"; bash .github/release.sh --no-release 2>&1 | grep -E "error|Packaged"
cp -r claude/tools/refcheck "$W/r"; dotnet run --project "$W/r" -- "$R/Assemblies/CrashLandingExpansion.dll" "$G" | tail -5   # want: 0 different
python3 -c "
import glob, xml.dom.minidom as m
for f in glob.glob('Defs/*.xml')+glob.glob('Patches/*.xml')+glob.glob('Languages/**/*.xml',recursive=True)+['About/About.xml']: m.parse(f)
print('XML reads')"
