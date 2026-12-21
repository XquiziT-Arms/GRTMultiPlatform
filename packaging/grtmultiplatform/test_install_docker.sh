#!/usr/bin/env bash
# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
#
# Tests for install-docker.sh's copy_app (the update step). Runs anywhere bash 3.2+ runs (no Docker needed):
#   packaging/grtmultiplatform/test_install_docker.sh
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
# shellcheck source=install-docker.sh
. "$here/install-docker.sh"   # sourced: defines the functions only
set +e

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failed=0 passed=0
check() {   # check <description> <command...>
  local what=$1; shift
  if "$@"; then passed=$((passed + 1)); else echo "FAIL: $what" >&2; failed=$((failed + 1)); fi
}
content() { [ "$(cat "$1" 2>/dev/null)" = "$2" ]; }

# A shipped version: <dir> <readme text> <cfg text> [extra file]
ship() {
  rm -rf "$1"; mkdir -p "$1/Loads" "$1/plugins/Chrono"
  printf 'app %s\n' "$2" >"$1/GRTMultiPlatform"; chmod +x "$1/GRTMultiPlatform"
  printf '%s' "$2" >"$1/plugins/README.txt"
  printf '%s' "$3" >"$1/plugins/Chrono/settings.cfg"
  if [ -n "${4:-}" ]; then mkdir -p "$1/$(dirname "$4")"; printf 'old' >"$1/$4"; fi
}

# 1. First install copies everything and writes the manifest.
t="$work/1"; ship "$t/v1" readme1 cfg1
copy_app "$t/v1" "$t/app" >/dev/null
check "fresh install copies the app" content "$t/app/plugins/README.txt" readme1
check "fresh install keeps the execute bit" test -x "$t/app/GRTMultiPlatform"
check "fresh install writes the manifest" test -s "$t/app/.install-manifest"

# 2. An update replaces files the user did not change.
t="$work/2"; ship "$t/v1" readme1 cfg1; ship "$t/v2" readme2 cfg2
copy_app "$t/v1" "$t/app" >/dev/null; copy_app "$t/v2" "$t/app" >/dev/null
check "update replaces an unchanged readme" content "$t/app/plugins/README.txt" readme2
check "update replaces the program" content "$t/app/GRTMultiPlatform" "app readme2"
check "no .new for an unchanged file" test ! -e "$t/app/plugins/README.txt.new"

# 3. An update keeps a shipped file the user changed (an edited readme, plugin settings); the new one is .new.
t="$work/3"; ship "$t/v1" readme1 cfg1; ship "$t/v2" readme2 cfg2
copy_app "$t/v1" "$t/app" >/dev/null
printf 'my load' >"$t/app/plugins/README.txt"
printf 'my cfg' >"$t/app/plugins/Chrono/settings.cfg"
out=$(copy_app "$t/v2" "$t/app")
check "update keeps the user's edited readme" content "$t/app/plugins/README.txt" 'my load'
check "the new readme is next to it as .new" content "$t/app/plugins/README.txt.new" readme2
check "update keeps the user's plugin settings" content "$t/app/plugins/Chrono/settings.cfg" 'my cfg'
check "update says what it kept" grep -q 'plugins/README.txt' <<<"$out"
check "other files still update" content "$t/app/GRTMultiPlatform" "app readme2"
check "no set-aside folder left" test -z "$(find "$t/app" -name '.install-kept.*')"
# ... and the next update still treats it as the user's (the manifest holds the shipped hash, not theirs).
ship "$t/v3" readme3 cfg3
copy_app "$t/v3" "$t/app" >/dev/null
check "a later update still keeps it" content "$t/app/plugins/README.txt" 'my load'
check "a later update refreshes the .new" content "$t/app/plugins/README.txt.new" readme3

# 4. Files only the old version had: removed when unchanged, kept when changed; empty folders go.
t="$work/4"; ship "$t/v1" readme1 cfg1 plugins/Old/old.dll; ship "$t/v2" readme2 cfg2
mkdir -p "$t/v1/plugins/Mine"; printf 'x' >"$t/v1/plugins/Mine/changed.cfg"
copy_app "$t/v1" "$t/app" >/dev/null
printf 'mine' >"$t/app/plugins/Mine/changed.cfg"
copy_app "$t/v2" "$t/app" >/dev/null
check "unchanged stale file removed" test ! -e "$t/app/plugins/Old/old.dll"
check "its empty folder removed" test ! -e "$t/app/plugins/Old"
check "changed stale file kept" content "$t/app/plugins/Mine/changed.cfg" mine

# 5. Files the user added stay.
t="$work/5"; ship "$t/v1" readme1 cfg1; ship "$t/v2" readme2 cfg2
copy_app "$t/v1" "$t/app" >/dev/null
printf 'load' >"$t/app/Loads/my rifle.grtload"
copy_app "$t/v2" "$t/app" >/dev/null
check "a load the user added stays" content "$t/app/Loads/my rifle.grtload" load

# 6. An install made before the manifest: a different readme or plugin file is backed up as .bak, then updated.
t="$work/6"; ship "$t/v2" readme2 cfg2
mkdir -p "$t/app/Loads" "$t/app/plugins/Chrono"
printf 'my load' >"$t/app/plugins/README.txt"
printf 'my cfg' >"$t/app/plugins/Chrono/settings.cfg"
printf 'old app' >"$t/app/GRTMultiPlatform"
copy_app "$t/v2" "$t/app" >/dev/null
check "no manifest: readme backed up" content "$t/app/plugins/README.txt.bak" 'my load'
check "no manifest: plugin settings backed up" content "$t/app/plugins/Chrono/settings.cfg.bak" 'my cfg'
check "no manifest: readme updated" content "$t/app/plugins/README.txt" readme2
check "no manifest: program updated, no backup" test ! -e "$t/app/GRTMultiPlatform.bak"

# 7. A file at a newly shipped path that the user already had (not in the old manifest): backed up, then updated.
t="$work/7"; ship "$t/v1" readme1 cfg1; ship "$t/v2" readme2 cfg2 Loads/NEW.grtload
copy_app "$t/v1" "$t/app" >/dev/null
printf 'mine' >"$t/app/Loads/NEW.grtload"
copy_app "$t/v2" "$t/app" >/dev/null
check "user's file at a new shipped path backed up" content "$t/app/Loads/NEW.grtload.bak" mine
check "new shipped file installed" content "$t/app/Loads/NEW.grtload" old

# 8. An update stopped by a failed copy (a full disk): the next run puts the user's changed file back first.
t="$work/8"; ship "$t/v1" readme1 cfg1; ship "$t/v2" readme2 cfg2
copy_app "$t/v1" "$t/app" >/dev/null
printf 'my load' >"$t/app/plugins/README.txt"
( set -e; cp() { if [ "$1" = -R ]; then echo "No space left on device" >&2; return 1; fi; command cp "$@"; }
  copy_app "$t/v2" "$t/app" ) >/dev/null 2>&1; status=$?
check "the failed copy stops the update" test "$status" != 0
check "the set-aside file keeps its name" \
  test -n "$(find "$t/app" -path '*/.install-kept.*/plugins/README.txt')"
out=$(copy_app "$t/v2" "$t/app")
check "the rerun keeps the user's changed file" content "$t/app/plugins/README.txt" 'my load'
check "the rerun puts the new copy next to it as .new" \
  content "$t/app/plugins/README.txt.new" readme2
check "the rerun says it put the file back" grep -q 'interrupted update' <<<"$out"
check "no set-aside folder left after the rerun" test -z "$(find "$t/app" -name '.install-kept.*')"

# 9. The launcher gives every copy the same /tmp and the host's process ids, so a second start finds the first one
#    (.NET's lock and pipe live in /tmp; the lock's owner is checked by process id). A stand-in docker records its arguments.
t="$work/9"; mkdir -p "$t/bin" "$t/run"; chmod 700 "$t/run"
sed -n "/^cat >>\"\$launcher\" <<'LAUNCHER'\$/,/^LAUNCHER\$/p" "$here/install-docker.sh" | sed '1d;$d' >"$t/launcher"
printf '#!/usr/bin/env bash\n[ "$1" = run ] && printf "%%s\\n" "$@" >"%s/args"; exit 0\n' "$t" >"$t/bin/docker"; chmod +x "$t/bin/docker"
PATH="$t/bin:$PATH" HOME="$t/home" XDG_RUNTIME_DIR="$t/run" DISPLAY=:9 app=/opt/gmp bash "$t/launcher" some.grtload
args=$(cat "$t/args" 2>/dev/null)
check "the launcher mounts one /tmp for all copies" grep -qx "$t/run/grtmultiplatform:/tmp" <<<"$args"
check "the shared /tmp is private to the user" test "$(stat -c %a "$t/run/grtmultiplatform" 2>/dev/null || stat -f %Lp "$t/run/grtmultiplatform")" = 700
check "the launcher uses the host's process ids" grep -qx -- --pid=host <<<"$args"
check "the X11 socket is mounted after /tmp" test "$(grep -n -x "$t/run/grtmultiplatform:/tmp" <<<"$args" | cut -d: -f1)" \
  -lt "$(grep -n -x /tmp/.X11-unix:/tmp/.X11-unix:ro <<<"$args" | cut -d: -f1)"
check "the files still go to the app" test "$(tail -1 <<<"$args")" = some.grtload
PATH="$t/bin:$PATH" HOME="$t/home" XDG_RUNTIME_DIR= DISPLAY=:9 app=/opt/gmp bash "$t/launcher"
check "without a runtime folder /tmp is under ~/.cache" grep -qx "$t/home/.cache/grtmultiplatform:/tmp" <"$t/args"

# 10. GRT's DB: older zips shipped it, new ones don't; an update keeps the one the user has, and without it or a
# Database folder the hint points to the zip's Database folder.
t="$work/10"; ship "$t/v1" readme1 cfg1 GordonsReloadingTool.db; ship "$t/v2" readme2 cfg2
copy_app "$t/v1" "$t/app" >/dev/null
copy_app "$t/v2" "$t/app" >/dev/null
check "an update keeps the DB an older zip shipped" content "$t/app/GordonsReloadingTool.db" old
check "no hint when the DB is there" test -z "$(db_hint "$t/app")"
rm "$t/app/GordonsReloadingTool.db"
hint=$(XDG_CONFIG_HOME="$t/config" db_hint "$t/app")
check "the hint names the Database folder" grep -qF "the Database folder is missing" <<<"$hint"
check "the hint names the file" grep -qF "GordonsReloadingTool.db" <<<"$hint"
mkdir -p "$t/config/GRTMultiPlatform/Database"; : >"$t/config/GRTMultiPlatform/Database/propellant.xml"
check "no hint with an Edit database copy" test -z "$(XDG_CONFIG_HOME="$t/config" db_hint "$t/app")"
mkdir -p "$t/app/UserData/Database"; : >"$t/app/UserData/Database/propellant.xml"
check "no hint with a portable Edit database copy" test -z "$(XDG_CONFIG_HOME="$t/none" db_hint "$t/app")"
rm -r "$t/app/UserData/Database"
mkdir -p "$t/app/Database"; : >"$t/app/Database/propellant.xml"
check "no hint with the shipped database" test -z "$(XDG_CONFIG_HOME="$t/none" db_hint "$t/app")"

echo "$passed passed, $failed failed"
[ "$failed" = 0 ]
