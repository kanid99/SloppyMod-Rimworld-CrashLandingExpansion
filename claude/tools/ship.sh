#!/bin/bash
# Stamps the build number, writes the change notes from stdin, commits, and pushes to main and build/0.9.N.
#   printf '[h3]Fixed[/h3]\n...' | claude/tools/ship.sh "Commit title"
set -e; cd "$(dirname "$0")/../.."; N=0.9.$(( $(git rev-list --count HEAD) + 1 ))
sed -i -E "s#<modVersion>[^<]*#<modVersion>$N#; s#Build 0\.9\.[0-9]+#Build $N#" About/About.xml
{ echo "[h2]Build $N[/h2]"; cat; } > "Changelog/$N.bbcode"
git add -A; git commit -qm "$1 ($N)" ${TRAILERS:+-m "$TRAILERS"}
git push -q origin HEAD:main "HEAD:refs/heads/build/$N"; git log --oneline -1; git status -sb | head -1
