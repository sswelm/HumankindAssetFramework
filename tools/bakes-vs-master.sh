#!/usr/bin/env bash
# bakes-vs-master.sh — which baked models were made on code that never reached master (2026-12-26, review 9).
#
#   bash tools/bakes-vs-master.sh <pack.json> [<ref>, default origin/master] [--all]
#   bash tools/bakes-vs-master.sh C:/Repo/ENCReload/Assets/Pack/ENCReload/pack.json
#
# One row per model of the registry, worst first: NEVER LANDED (the bake's revision holds a commit <ref> does not, and
# its editor/, Patches/ and shaders/ are those of no commit on <ref>'s own line), UNKNOWN REV (not a commit of this
# repository), LANDED, BAKED EARLIER (everything landed, but those three folders differ from the merged state and from
# every other commit of that line), NO REV (baked before the registry kept `bakedRev`, or a bake whose commit could
# not be named: a count and the newest few; --all lists them), OK (the three folders are the merged state's, or those
# of a commit on <ref>'s line, which is named). It reads the registry and this clone's history only: nothing is fetched, so
# `git fetch` first when the answer matters. A report, not a gate: exit 0 whenever its inputs could be read, 2 otherwise.
# The rules, what it cannot see and why it calls git a fixed number of times are in tools/bakes_vs_master.py, which
# this runs; Tests/test_bakes_vs_master.py holds each verdict on a small repository it builds.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)" || exit 2
exec python "$ROOT/tools/bakes_vs_master.py" "$@"
