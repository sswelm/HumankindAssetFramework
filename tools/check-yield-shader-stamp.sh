#!/usr/bin/env bash
# check-yield-shader-stamp.sh — the bundle the plugin carries is the shader source as it is now (2026-12-10).
#
# HAF's yield icon shader (shaders/HafYieldIcons.shader, .hlsl) reaches the game as a compiled asset bundle,
# Patches/Resources/haf_yield_icons.bundle, built by a Unity editor (tools/yield_shader_build.sh --write). The push
# has no Unity step for it, so nothing would notice a source edit that was never built: the plugin would go on
# shipping the old programs with the new source beside them. tools/yield-shader-stamp.txt holds what the last build
# was made from and what it made; this compares both with the files as they are.
#
#   bash tools/check-yield-shader-stamp.sh               0 current, 1 the source or the bundle differs from the stamp
#   bash tools/check-yield-shader-stamp.sh --digest      "source <digest>" and "bundle <digest>" of the files as they are
#   bash tools/check-yield-shader-stamp.sh --source-digest   the source's digest alone (the build takes it before and after)
#   bash tools/check-yield-shader-stamp.sh --self-test   on a copy: current passes; a changed source, a changed bundle and a
#                                                        missing stamp are each refused
#
# The source digest is taken with carriage returns removed, so a checkout with CRLF and one with LF agree.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)" || exit 2
SOURCES="shaders/HafYieldIcons.shader shaders/HafYieldIcons.hlsl"
BUNDLE="Patches/Resources/haf_yield_icons.bundle"
STAMP="tools/yield-shader-stamp.txt"

digests() {   # <root>: the two lines of the files under it; exit 2 when one is missing
  local root="$1" f
  for f in $SOURCES $BUNDLE; do [ -f "$root/$f" ] || { echo "missing $f"; return 2; }; done
  printf 'source %s\n' "$(for f in $SOURCES; do tr -d '\r' < "$root/$f"; done | sha256sum | cut -d' ' -f1)"
  printf 'bundle %s\n' "$(sha256sum < "$root/$BUNDLE" | cut -d' ' -f1)"
}

check() {   # <root>
  local root="$1" now held
  now="$(digests "$root")" || { echo "FAIL — yield shader stamp: $now"; return 1; }
  [ -f "$root/$STAMP" ] || { echo "FAIL — yield shader stamp: $STAMP is missing (bash tools/yield_shader_build.sh --write builds the bundle and writes it)"; return 1; }
  held="$(tr -d '\r' < "$root/$STAMP" | grep -E '^(source|bundle) [0-9a-f]{64}$')"
  if [ "$now" != "$held" ]; then
    [ "$(printf '%s\n' "$now" | head -1)" = "$(printf '%s\n' "$held" | head -1)" ] || echo "the shader's source changed since the bundle was built"
    [ "$(printf '%s\n' "$now" | tail -1)" = "$(printf '%s\n' "$held" | tail -1)" ] || echo "the bundle is not the one the stamp names"
    echo "FAIL — yield shader stamp: the plugin would ship programs that are not this source. Run: bash tools/yield_shader_build.sh --write (a Unity 2021.3 editor is needed), then commit the bundle and the stamp"
    return 1
  fi
  echo "PASS — yield shader stamp: the bundle is built from the shader source as it is"
}

case "${1:-check}" in
  check) check "$ROOT";;
  --digest) digests "$ROOT";;
  --source-digest)
    for f in $SOURCES; do [ -f "$ROOT/$f" ] || { echo "missing $f"; exit 2; }; done
    for f in $SOURCES; do tr -d '\r' < "$ROOT/$f"; done | sha256sum | cut -d' ' -f1;;
  --self-test)
    TMPD="$(mktemp -d "${TMPDIR:-${TEMP:-/tmp}}/haf-yieldshader.XXXXXXXXXX")" || { echo "FAIL — no temp directory"; exit 1; }
    trap 'rm -rf "${TMPD:?}"' EXIT
    mkdir -p "$TMPD/shaders" "$TMPD/Patches/Resources" "$TMPD/tools"
    for f in $SOURCES $BUNDLE $STAMP; do cp "$ROOT/$f" "$TMPD/$f" || { echo "FAIL — yield shader stamp self-test: no $f"; exit 1; }; done
    bad=0
    expect() {   # <what> <wanted rc>
      check "$TMPD" > "$TMPD/out.txt" 2>&1; local rc=$?
      if [ "$rc" -eq "$2" ]; then echo "  ok   $1"; else echo "  WRONG $1 (rc $rc, wanted $2)"; cat "$TMPD/out.txt"; bad=1; fi
    }
    expect "the files as they are: current" 0
    printf '\n// edited\n' >> "$TMPD/shaders/HafYieldIcons.hlsl";      expect "a changed source is refused" 1
    sed 's/$/\r/' "$ROOT/shaders/HafYieldIcons.hlsl" > "$TMPD/shaders/HafYieldIcons.hlsl"; expect "the same source with CRLF line ends: current" 0
    cp "$ROOT/shaders/HafYieldIcons.hlsl" "$TMPD/shaders/HafYieldIcons.hlsl"
    printf 'x' >> "$TMPD/$BUNDLE";                                    expect "a changed bundle is refused" 1
    cp "$ROOT/$BUNDLE" "$TMPD/$BUNDLE"
    : > "$TMPD/$STAMP";                                               expect "an empty stamp is refused" 1
    mv "$TMPD/$STAMP" "$TMPD/$STAMP.gone";                            expect "a missing stamp is refused" 1
    [ "$bad" -eq 0 ] || { echo "FAIL — yield shader stamp self-test"; exit 1; }
    echo "PASS — yield shader stamp self-test (6 cases)";;
  *) echo "usage: $0 [--digest|--source-digest|--self-test]"; exit 2;;
esac
