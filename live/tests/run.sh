#!/bin/sh
# TrackVice Live page tests: build check, unit tests, Chromium page tests. Prints "N passed, M failed".
set -u
cd "$(dirname "$0")" || exit 1
if [ ! -d node_modules/playwright ] || [ ! -d node_modules/@axe-core/playwright ]; then
  npm ci --no-audit --no-fund >/dev/null || { echo "npm ci failed"; exit 1; }
fi
build_fail=0
node ../build.mjs --check || build_fail=1
out=$(node --test --test-concurrency=1 --test-reporter=tap unit/*.test.mjs e2e/*.test.mjs 2>&1)
status=$?
pass=$(printf '%s\n' "$out" | sed -n 's/^# pass //p' | tail -1)
fail=$(printf '%s\n' "$out" | sed -n 's/^# fail //p' | tail -1)
todo=$(printf '%s\n' "$out" | grep -c '^\s*not ok.*# TODO')
pass=${pass:-0}; fail=${fail:-1}
[ "$build_fail" = 1 ] && fail=$((fail + 1))
if [ "$fail" != 0 ] || [ "$status" != 0 ]; then
  printf '%s\n' "$out" | grep -E '^\s*not ok|error:|expected|actual' | head -60
fi
pass=$((pass + 1 - build_fail))
[ "$todo" != 0 ] && printf '%s\n' "$out" | grep -E '^\s*not ok.*# TODO' | sed 's/^ */open question: /'
echo "$pass passed, $fail failed"
[ "$fail" = 0 ]
