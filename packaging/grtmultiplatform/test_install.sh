#!/usr/bin/env bash
# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
#
# Tests for install.sh's menu entry and desktop icon. Runs anywhere bash 3.2+ runs:
#   packaging/grtmultiplatform/test_install.sh
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export HOME="$work/home"
unset XDG_DATA_HOME
mkdir -p "$HOME"
# shellcheck source=install.sh
. "$here/install.sh"   # sourced: defines the functions only
set +e
failed=0 passed=0
check() { local what=$1; shift; if "$@"; then passed=$((passed + 1)); else echo "FAIL: $what" >&2; failed=$((failed + 1)); fi; }

app="$HOME/.local/share/GRTMultiPlatform"
check "the app folder is the one install-docker.sh uses" test "$dest" = "$app"

# 1. No desktop folder: the menu entry only.
write_launchers "$app"
menu_file="$HOME/.local/share/applications/grtmultiplatform.desktop"
check "writes the menu entry" test -s "$menu_file"
check "the menu entry starts the program itself" grep -qx "Exec=\"$app/GRTMultiPlatform\" %F" "$menu_file"
check "the menu entry has the icon" grep -qx "Icon=$app/GRTMultiPlatform.png" "$menu_file"
check "it starts in the app folder" grep -qx "Path=$app" "$menu_file"
check "no desktop folder made" test ! -e "$HOME/Desktop"

# 2. With a desktop folder: the icon too, executable so the desktop starts it.
mkdir -p "$HOME/Desktop"
write_launchers "$app"
icon="$HOME/Desktop/GRTMultiPlatform.desktop"
check "writes the desktop icon" cmp -s "$menu_file" "$icon"
check "the desktop icon is executable" test -x "$icon"

# 3. Uninstall removes both, keeps the rest.
mkdir -p "$app"; : >"$app/GRTMultiPlatform"
remove_launchers
check "uninstall removes the menu entry" test ! -e "$menu_file"
check "uninstall removes the desktop icon" test ! -e "$icon"
check "uninstall keeps the app" test -e "$app/GRTMultiPlatform"

echo "$passed passed, $failed failed"
[ "$failed" -eq 0 ]
