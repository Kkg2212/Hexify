#!/bin/bash
# Sends your changes to GitHub, which tests, packages and publishes them. Everyone's app then updates itself.
# Usage: scripts/release.sh "what changed"          next version is the last one plus 0.0.1
#        scripts/release.sh "what changed" 1.2.0    choose the version
set -e
cd "$(dirname "$0")/.."
[ -n "$1" ] || { sed -n '2,4p' "$0" | cut -c3-; exit 1; }
if [ -n "$2" ]; then
  [[ "$2" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "The version must look like 1.2.0"; exit 1; }
  sed -i.bak -E "s/<Version>[^<]*</<Version>$2</" Directory.Build.props && rm Directory.Build.props.bak
fi
git add -A
git status --short
git diff --cached --quiet || git commit -m "$1"
git push
echo "Pushed. Progress: https://github.com/krishnav2007/Hexify/actions (changes to the app itself are published when it finishes)"
