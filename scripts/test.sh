#!/bin/bash
# Builds once, then runs the test suites side by side, as many at a time as there are processor cores.
# Usage: scripts/test.sh [--no-build] [Suite ...]
# Set HEXIFY_ARTIFACTS to build in a separate folder, so several people can build at the same time.
# Set HEXIFY_JOBS to change how many suites run at once.
cd "$(dirname "$0")/.." && . scripts/env.sh || exit 1
if [ "$1" = "--no-build" ]; then shift; else
  dotnet build tests/Hexify.Tests/Hexify.Tests.csproj ${HEXIFY_ARTIFACTS:+--artifacts-path "$HEXIFY_ARTIFACTS"} -v q -clp:NoSummary 2>&1 | grep -E ' error | warning ' | sort -u
  [ "${PIPESTATUS[0]}" = 0 ] || exit 1
fi
bin=tests/Hexify.Tests/bin/Debug/net10.0/Hexify.Tests; logs=artifacts/logs
[ -n "$HEXIFY_ARTIFACTS" ] && { bin="$HEXIFY_ARTIFACTS/bin/Hexify.Tests/debug/Hexify.Tests"; logs="$HEXIFY_ARTIFACTS/logs"; }
suites=("$@"); [ ${#suites[@]} = 0 ] && suites=($(grep -rhoE 'Trait\("Suite", "[A-Za-z0-9]+"' tests/Hexify.Tests --include='*.cs' | sed -E 's/.*"([A-Za-z0-9]+)"/\1/' | sort -u))
jobs_max=${HEXIFY_JOBS:-$( (sysctl -n hw.ncpu 2>/dev/null || nproc 2>/dev/null || echo 4) )}
mkdir -p "$logs"; fail=0; pids=()
# Keep generated saves and test settings together, including when a test fails.
temp_root=${TMPDIR:-/tmp}
scratch=$(mktemp -d "${temp_root%/}/hexify-tests.XXXXXXXX") || exit 1
trap 'rm -rf "$scratch"' EXIT
for s in "${suites[@]}"; do
  # macOS comes with bash 3.2, which has no "wait -n", so count the suites still running.
  while :; do
    alive=0; for p in "${pids[@]}"; do kill -0 "$p" 2>/dev/null && alive=$((alive + 1)); done
    [ "$alive" -lt "$jobs_max" ] && break
    sleep 0.2
  done
  rm -f "$logs/$s.code"
  ( TMPDIR="$scratch" "$bin" -trait "Suite=$s" -noLogo > "$logs/$s.log" 2>&1; echo $? > "$logs/$s.code" ) &
  pids+=($!)
done
wait
for s in "${suites[@]}"; do
  log="$logs/$s.log"; code=$(cat "$logs/$s.code" 2>/dev/null || echo 1)
  printf '%-14s %s\n' "$s" "$(grep -E 'Total:' "$log" | tail -1 | sed 's/^ *//')"
  [ "$code" = 0 ] || { fail=1; grep -vE '^\s*$|Discover|Starting|Finished|Summary' "$log" | head -${LINES_MAX:-40}; }
done
exit $fail
