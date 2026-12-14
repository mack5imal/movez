#!/usr/bin/env bash
# Proves the working tree on GitHub's Windows runners. It snapshots the tree as a commit without
# touching HEAD, the index or any local branch, force-pushes that commit to the one CI branch,
# waits for .github/workflows/windows.yml to finish on it, downloads every artifact into
# build/windows-ci/<snapshot sha>/ (linked from build/windows-ci/latest), writes summary.json and
# prints each step's outcome.
#
# It exits 0 only when the run completed and the hard steps passed: restore, build, core-tests and
# app-tests-build in the windows job, build and core-tests in windows-arm64. Every other step is
# reported in summary.json for the phase that owns it to judge.
#
# The repository is public, so every push publishes. That is why the HEALTH_AND_SAFETY.md review
# gate runs first and why the branch is a constant: this script never pushes anywhere else.
#
# Usage: bash windows/scripts/ci-wait.sh [--dry-run] [--branch <name>] [--health-file <path>]
#   --dry-run        print the snapshot's tree hash and the push it would make, then stop
#   --branch         must name the CI branch; anything else is refused (guards against misuse)
#   --health-file    the notice to check for [REVIEW] tags instead of the real one; a dry-run-only
#                    test hook, refused without --dry-run so a real push is always gated on the
#                    real notice
set -uo pipefail

readonly CI_BRANCH="ci/port-movez-to-windows-with-identical-loo-3a6A1J"
readonly WORKFLOW="windows.yml"
readonly APPEAR_SECONDS=600
readonly WATCH_SECONDS=3600

die() {
  echo "ci-wait: $*" >&2
  exit 2
}

dry_run=0
branch="$CI_BRANCH"
health_file="HEALTH_AND_SAFETY.md"
health_file_given=0
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) dry_run=1; shift ;;
    --branch) [ $# -ge 2 ] || die "--branch needs a value"; branch="$2"; shift 2 ;;
    --health-file) [ $# -ge 2 ] || die "--health-file needs a value"; health_file="$2"; health_file_given=1; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done

# A substitute notice only ever stands in for the real one in a dry run: a real push publishes, so
# it must be gated on the HEALTH_AND_SAFETY.md the owner reviews, never on a file a caller chose.
if [ "$health_file_given" -eq 1 ] && [ "$dry_run" -ne 1 ]; then
  die "--health-file is a test hook and works only with --dry-run; nothing was pushed"
fi

# Relative paths below (the notice, build/) assume the repository root, and `git add -A` from a
# subfolder would still snapshot the whole tree but leave the results somewhere unexpected.
top="$(git rev-parse --show-toplevel 2>/dev/null)" || die "not inside a git repository"
[ "$(pwd -P)" = "$(cd "$top" && pwd -P)" ] || die "run this from the repository root ($top)"

[ "$branch" = "$CI_BRANCH" ] || die "refusing to push to '$branch'; the only CI branch is $CI_BRANCH"

[ -f "$health_file" ] || die "no $health_file to check"
if grep -n "\[REVIEW\]" "$health_file"; then
  die "$health_file still has [REVIEW] tags; nothing was pushed. Tell the owner."
fi

# The snapshot is built in a throwaway index, so the real index, HEAD and branches never change.
# Starting the index empty and adding everything means .gitignore (and .git/info/exclude) decide
# what goes in, exactly as a commit of the working tree would.
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
export GIT_INDEX_FILE="$scratch/index"
git add -A || die "could not stage the working tree into the scratch index"
tree="$(git write-tree)" || die "git write-tree failed"
unset GIT_INDEX_FILE

head_sha="$(git rev-parse HEAD)"
head_short="$(git rev-parse --short HEAD)"
snapshot="$(git commit-tree "$tree" -p "$head_sha" -m "ci snapshot of $head_short")" \
  || die "git commit-tree failed"

echo "tree: $tree"
echo "snapshot: $snapshot (parent $head_short)"
if [ "$dry_run" -eq 1 ]; then
  echo "would push: git push --force origin $snapshot:refs/heads/$CI_BRANCH"
  exit 0
fi

git push --force --quiet origin "$snapshot:refs/heads/$CI_BRANCH" || die "push failed"
echo "pushed $snapshot to $CI_BRANCH"

# The run appears a few seconds after the push; it is matched by its head sha, so a run from an
# earlier snapshot on the same branch is never mistaken for this one.
run_id=""
deadline=$((SECONDS + APPEAR_SECONDS))
while [ -z "$run_id" ]; do
  run_id="$(gh run list --branch "$CI_BRANCH" --workflow "$WORKFLOW" --limit 20 \
    --json databaseId,headSha --jq ".[] | select(.headSha == \"$snapshot\") | .databaseId" 2>/dev/null | head -1)"
  [ -n "$run_id" ] && break
  [ "$SECONDS" -lt "$deadline" ] || die "no workflow run appeared for $snapshot within $APPEAR_SECONDS s"
  sleep 10
done
url="$(gh run view "$run_id" --json url --jq .url)"
echo "run: $url"

out="build/windows-ci/$snapshot"
mkdir -p "$out"

# gh run watch has no timeout of its own, so it runs in the background under a deadline.
gh run watch "$run_id" --exit-status=false --interval 30 >"$out/watch.log" 2>&1 &
watcher=$!
deadline=$((SECONDS + WATCH_SECONDS))
while kill -0 "$watcher" 2>/dev/null; do
  if [ "$SECONDS" -ge "$deadline" ]; then
    kill "$watcher" 2>/dev/null
    echo "ci-wait: gave up watching after $WATCH_SECONDS s" >&2
    break
  fi
  sleep 15
done
wait "$watcher" 2>/dev/null

status="$(gh run view "$run_id" --json status --jq .status)"
conclusion="$(gh run view "$run_id" --json conclusion --jq .conclusion)"

gh run download "$run_id" --dir "$out" >"$out/download.log" 2>&1 \
  || echo "ci-wait: some artifacts could not be downloaded (see $out/download.log)" >&2
probe="$(find "$out" -name ci-probe.json -print -quit)"
[ -n "$probe" ] && cp "$probe" "$out/ci-probe.json"
ln -sfn "$snapshot" build/windows-ci/latest

python3 -I - "$out" "$snapshot" "$url" "$tree" "$status" "$conclusion" <<'PY'
import json
import os
import sys

out, sha, url, tree, status, conclusion = sys.argv[1:7]

# The windows job's steps keep their bare names (the names every phase refers to); the other jobs'
# steps are prefixed with the job, since several share names such as "build".
jobs = [("windows", ""), ("windows-arm64", "windows-arm64/"), ("mac-snapshots", "mac-snapshots/")]
steps = {}
rows = []
for job, prefix in jobs:
    path = os.path.join(out, "step-results-" + job, "step-results.json")
    try:
        with open(path) as handle:
            results = json.load(handle)
    except (OSError, ValueError):
        results = {}
        rows.append((job, "(step-results)", "missing"))
    for name, outcome in results.items():
        steps[prefix + name] = outcome
        rows.append((job, name, outcome))

summary = {
    "sha": sha,
    "url": url,
    "tree": tree,
    "status": status,
    "conclusion": conclusion,
    "steps": steps,
}
with open(os.path.join(out, "summary.json"), "w") as handle:
    json.dump(summary, handle, indent=2, sort_keys=True)
    handle.write("\n")

print(f"{'job':<15} {'step':<20} outcome")
for job, name, outcome in rows:
    print(f"{job:<15} {name:<20} {outcome}")
print(f"run {status}/{conclusion or '-'}: {url}")
PY

hard_ok=1
[ "$status" = "completed" ] || hard_ok=0
for step in restore build core-tests app-tests-build windows-arm64/build windows-arm64/core-tests; do
  outcome="$(python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1]))["steps"].get(sys.argv[2], "missing"))' \
    "$out/summary.json" "$step")"
  if [ "$outcome" != "success" ]; then
    echo "ci-wait: hard step $step: $outcome" >&2
    hard_ok=0
  fi
done

echo "results: $out (build/windows-ci/latest)"
[ "$hard_ok" -eq 1 ] || exit 1
echo "ci-wait: hard steps passed"
