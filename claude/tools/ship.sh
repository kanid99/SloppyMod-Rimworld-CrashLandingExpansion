#!/bin/bash
# Stamps the build number, writes the change notes from stdin, commits, and pushes to main and build/0.9.N.
#   printf '[h3]Fixed[/h3]\n...' | claude/tools/ship.sh "Commit title"
set -e; cd "$(dirname "$0")/../.."; N=0.9.$(( $(git rev-list --count HEAD) + 1 ))
sed -i -E "s#<modVersion>[^<]*#<modVersion>$N#; s#Build 0\.9\.[0-9]+#Build $N#" About/About.xml
{ echo "[h2]Build $N[/h2]"; cat; } > "Changelog/$N.bbcode"
git add -A; git commit -qm "$1 ($N)" ${TRAILERS:+-m "$TRAILERS"}
git push -q origin HEAD:main "HEAD:refs/heads/build/$N"; git log --oneline -1; git status -sb | head -1
# A push from Claude's workspace doesn't start the release workflow, so start it and wait for the release.
R=repos/kanid99/SloppyMod-Rimworld-CrashLandingExpansion
gh api -X POST "$R/actions/workflows/release.yml/dispatches" -f ref=main
for i in $(seq 20); do sleep 10; [ "$(gh api "$R/releases/latest" --jq .tag_name)" = "v$N" ] && { echo "released v$N"; exit 0; }; done
echo "NOT RELEASED: v$N is on main but has no release; check the Release workflow"; exit 1
