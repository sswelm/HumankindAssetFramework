#!/usr/bin/env bash
# ONE Unity window drill at a time on this machine. Sourced by the drills that SHOW editor windows in a temporary
# Unity project (tools/tech_requires_all_unity_drill.sh, tools/vehiclelab_verify_place_unity_drill.sh).
#
# Unity keeps a floating window's place in preferences every project on the machine shares, by the window's type
# name. Each of those drills notes the places before it starts and puts them back when it ends. Two that overlap
# take each other's drill window for "the place before" and put THAT back afterwards: in the review of PR #396 a
# drill started while another's window was up, and the user's own Tech Tree window place ended as a drill window's.
# So a drill takes this lock before it starts Unity and frees it when it has put the places back.
#
#   . "$ROOT/tools/unity_window_lock.sh"
#   winlock_take || exit 1        # waits for a drill that holds it, up to 15 minutes
#   ...                           # start Unity, put the places back
#   winlock_free                  # also safe when the lock was never taken (call it from the EXIT trap)
#
# The lock is a directory (mkdir is atomic). A holder that was killed leaves it behind: one older than 20 minutes is
# nobody's (a drill is bounded at 4 to 10 minutes) and is taken over. It does not cover the user's own editor, nor a
# harness that does not source this file.
WINLOCK_DIR="${TMPDIR:-${TEMP:-/tmp}}/haf-unity-windows.lock"
WINLOCK_HELD=0

winlock_take() {
  local waited=0
  until mkdir "$WINLOCK_DIR" 2>/dev/null; do
    if [ -n "$(find "$WINLOCK_DIR" -maxdepth 0 -mmin +20 2>/dev/null)" ]; then
      echo "NOTE — a Unity window drill left its lock behind ($(cat "$WINLOCK_DIR/holder" 2>/dev/null || echo 'no holder noted')): taken over"
      rm -f "$WINLOCK_DIR/holder" 2>/dev/null; rmdir "$WINLOCK_DIR" 2>/dev/null
      continue
    fi
    if [ "$waited" -eq 0 ]; then echo "waiting — another Unity window drill is running ($(cat "$WINLOCK_DIR/holder" 2>/dev/null || echo 'holder not noted yet'))"; fi
    if [ "$waited" -ge 900 ]; then echo "FAIL — another Unity window drill has held $WINLOCK_DIR for 15 minutes"; return 1; fi
    sleep 5; waited=$((waited + 5))
  done
  WINLOCK_HELD=1
  echo "$(date +%H:%M) pid $$ ${0##*/}" > "$WINLOCK_DIR/holder"
}

winlock_free() {
  [ "$WINLOCK_HELD" = 1 ] || return 0
  rm -f "$WINLOCK_DIR/holder" 2>/dev/null; rmdir "$WINLOCK_DIR" 2>/dev/null
  WINLOCK_HELD=0
}
