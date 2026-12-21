#!/usr/bin/env bash
# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE.txt and NOTICE.txt.
#
# Installs GRTMultiPlatform on Linux, so it starts from the applications menu and a desktop icon.
# In the unzipped GRTMultiPlatform folder:
#   ./install.sh              install, or update after unzipping a newer version
#   ./install.sh --uninstall  remove the menu entry and the desktop icon (keeps your files)
# It checks the app starts here, copies it to ~/.local/share/GRTMultiPlatform (the same place install-docker.sh
# uses, so the menu entry and icon keep working after every update) and adds the menu entry and icon.
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
# install-docker.sh holds the update step (copy_app) and the shared paths; sourced, it only defines them.
# shellcheck source=install-docker.sh
. "$here/install-docker.sh"
# Started from the file manager there is no terminal to read, so the outcome also goes to a desktop notice.
notice() { [ -t 2 ] || ! command -v notify-send >/dev/null || notify-send GRTMultiPlatform "$*" || true; }
die() { printf 'install.sh: %s\n' "$*" >&2; notice "$*"; exit 1; }

desktop_dir() { local d; d=$(xdg-user-dir DESKTOP 2>/dev/null) || d=; [ -n "$d" ] && [ "$d" != "$HOME" ] || d="$HOME/Desktop"; printf '%s\n' "$d"; }

# The .desktop entry for the app in $1 (no Docker: it runs straight from there).
desktop_entry() {
  cat <<ENTRY
[Desktop Entry]
Type=Application
Name=GRTMultiPlatform
Comment=Reloading tool
Exec="$1/GRTMultiPlatform" %F
Path=$1
Icon=$1/GRTMultiPlatform.png
Terminal=false
Categories=Utility;
ENTRY
}

# write_launchers <app folder>: the menu entry, and the desktop icon when there is a desktop folder.
write_launchers() {
  local icon
  mkdir -p "$(dirname "$menu")"
  desktop_entry "$1" >"$menu"
  command -v update-desktop-database >/dev/null && update-desktop-database "$(dirname "$menu")" >/dev/null 2>&1 || true
  icon="$(desktop_dir)/GRTMultiPlatform.desktop"
  if [ -d "$(dirname "$icon")" ]; then
    desktop_entry "$1" >"$icon"
    chmod +x "$icon"   # GNOME, Zorin and Ubuntu only start an icon that is executable and trusted
    command -v gio >/dev/null && gio set "$icon" metadata::trusted true 2>/dev/null || true
  fi
}

remove_launchers() { rm -f "$menu" "$(desktop_dir)/GRTMultiPlatform.desktop"; }

[ "${BASH_SOURCE[0]}" = "$0" ] || return 0   # sourced (by a test): define the functions only
pause_at_exit   # (from install-docker.sh)

if [ "${1:-}" = --uninstall ]; then
  remove_launchers
  say "Removed the menu entry and the desktop icon."
  say "The app and your loads are still in $dest, and your settings in ${XDG_CONFIG_HOME:-$HOME/.config}/GRTMultiPlatform."
  say "Delete those folders yourself if you don't need them."
  exit 0
fi
[ $# -eq 0 ] || die "usage: ./install.sh [--uninstall]"
[ "$(uname -s)" = Linux ] || die "this is for Linux."
[ "$(uname -m)" = x86_64 ] || die "this GRTMultiPlatform is for 64-bit Intel/AMD PCs (x86_64); this one is $(uname -m)."
[ -x "$here/GRTMultiPlatform" ] || die "run it from the unzipped GRTMultiPlatform folder (GRTMultiPlatform not found next to it)."

# 1. Can it start here? The selftest computes a new empty load without opening a window.
say "Checking GRTMultiPlatform starts on this PC..."
if ! check=$("$here/GRTMultiPlatform" --selftest 2>&1); then
  printf '%s\n' "$check" | tail -5 >&2
  die "GRTMultiPlatform can't start on this PC (a library is missing). Run ./install-docker.sh in this folder instead."
fi

# 2. The app: copied over any older copy; your loads, plugins and changed files stay (see copy_app).
if [ "$here" != "$dest" ]; then say "Copying the app to $dest..."; copy_app "$here" "$dest"; fi

# 3. The menu entry and desktop icon.
write_launchers "$dest"

say ""
say "Done. Start GRTMultiPlatform from your applications menu or the icon on your desktop."
say "To update: unzip the new version and run its install.sh. To remove: ./install.sh --uninstall"
db_hint "$dest"
notice "Installed. Start GRTMultiPlatform from the applications menu or the desktop icon."
