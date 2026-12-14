#!/usr/bin/env bash
# Tests ci-wait.sh without pushing anything. The dry run must snapshot exactly the tree a fresh
# index of the working tree gives, and leave HEAD, the index, every ref and the status alone; the
# guards must refuse a notice that still has [REVIEW] tags, a substitute notice outside a dry run, any
# branch but the CI one, and a run from outside the repository root, all before anything is pushed.
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
script="windows/scripts/ci-wait.sh"
cd "$root"

failures=0
check() {
  if [ "$2" = "ok" ]; then
    echo "ok   $1"
  else
    echo "FAIL $1: $2"
    failures=$((failures + 1))
  fi
}

state() {
  git rev-parse HEAD
  git for-each-ref --format='%(refname) %(objectname)'
  git status --porcelain
  git ls-files --stage | git hash-object --stdin
}

scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
before="$(state)"

# The expected tree, built the same way from an independent scratch index.
expected="$(GIT_INDEX_FILE="$scratch/expected-index" sh -c 'git add -A && git write-tree')"

output="$(bash "$script" --dry-run 2>&1)"
status=$?
[ "$status" -eq 0 ] && check "dry run exits 0" ok || check "dry run exits 0" "exit $status: $output"
actual="$(printf '%s\n' "$output" | sed -n 's/^tree: //p')"
[ "$actual" = "$expected" ] && check "dry-run tree equals git write-tree of a temp index" ok \
  || check "dry-run tree equals git write-tree of a temp index" "got '$actual', expected '$expected'"
printf '%s\n' "$output" | grep -Eq "^would push: git push --force origin [0-9a-f]{40}:refs/heads/ci/port-movez-to-windows-with-identical-loo-3a6A1J$" \
  && check "dry run names the push it would make" ok || check "dry run names the push it would make" "$output"

# A notice that still has a [REVIEW] tag stops the script before it pushes.
printf 'Notice\n\n[REVIEW] confirm this sentence\n' >"$scratch/notice.md"
output="$(bash "$script" --dry-run --health-file "$scratch/notice.md" 2>&1)"
status=$?
if [ "$status" -ne 0 ] && printf '%s' "$output" | grep -q "REVIEW" && ! printf '%s' "$output" | grep -q "would push\|^tree:"; then
  check "refuses a notice with [REVIEW]" ok
else
  check "refuses a notice with [REVIEW]" "exit $status: $output"
fi

# A substitute notice is a dry-run-only hook: without --dry-run it is refused before the snapshot is
# built, so even a clean file can never stand in for the real notice on a push (nor can this test push).
printf 'Notice\n\nNothing left to review.\n' >"$scratch/clean-notice.md"
output="$(bash "$script" --health-file "$scratch/clean-notice.md" 2>&1)"
status=$?
if [ "$status" -ne 0 ] && printf '%s' "$output" | grep -q "dry-run" && ! printf '%s' "$output" | grep -q "would push\|^tree:\|^pushed"; then
  check "refuses --health-file without --dry-run" ok
else
  check "refuses --health-file without --dry-run" "exit $status: $output"
fi

# Any other branch is refused.
output="$(bash "$script" --dry-run --branch main 2>&1)"
status=$?
if [ "$status" -ne 0 ] && ! printf '%s' "$output" | grep -q "would push\|^tree:"; then
  check "refuses another branch" ok
else
  check "refuses another branch" "exit $status: $output"
fi

# Run from a subfolder, it refuses.
output="$(cd windows && bash scripts/ci-wait.sh --dry-run 2>&1)"
status=$?
if [ "$status" -ne 0 ] && printf '%s' "$output" | grep -q "repository root"; then
  check "refuses outside the repository root" ok
else
  check "refuses outside the repository root" "exit $status: $output"
fi

after="$(state)"
[ "$before" = "$after" ] && check "HEAD, refs, index and status unchanged" ok \
  || check "HEAD, refs, index and status unchanged" "$(diff <(printf '%s\n' "$before") <(printf '%s\n' "$after"))"

if [ "$failures" -ne 0 ]; then
  echo "test_ci_wait: $failures failed"
  exit 1
fi
echo "test_ci_wait: all passed"
