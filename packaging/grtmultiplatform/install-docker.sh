#!/usr/bin/env bash
# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE.txt and NOTICE.txt.
#
# Runs GRTMultiPlatform in Docker, for Linux desktops that miss a library the app needs.
# In the unzipped GRTMultiPlatform folder:
#   ./install-docker.sh              install, or update after unzipping a newer version
#   ./install-docker.sh --uninstall  remove the menu entry, launcher and Docker image (keeps your files)
# It copies the app to ~/.local/share/GRTMultiPlatform, builds a small Docker image with the libraries,
# and adds "GRTMultiPlatform" to the applications menu and a grtmultiplatform command in ~/.local/bin.
set -euo pipefail

src=$(cd "$(dirname "$0")" && pwd)
dest="$HOME/.local/share/GRTMultiPlatform"
launcher="$HOME/.local/bin/grtmultiplatform"
menu="${XDG_DATA_HOME:-$HOME/.local/share}/applications/grtmultiplatform.desktop"
image=grtmultiplatform

say() { printf '%s\n' "$*"; }
die() { printf 'install-docker.sh: %s\n' "$*" >&2; exit 1; }
ask() { local a; read -r -p "$1 [y/N] " a; [[ $a == [yY]* ]]; }

uninstall() {
  rm -f "$launcher" "$menu"
  if command -v docker >/dev/null; then docker rmi "$image" >/dev/null 2>&1 || sudo docker rmi "$image" >/dev/null 2>&1 || true; fi
  say "Removed the menu entry, the grtmultiplatform command and the Docker image."
  say "The app and your loads are still in $dest, and your settings in ${XDG_CONFIG_HOME:-$HOME/.config}/GRTMultiPlatform."
  say "Delete those folders yourself if you don't need them."
}

install_docker() {
  say "Installing Docker (needs your password for sudo)..."
  if command -v apt-get >/dev/null; then sudo apt-get update && sudo apt-get install -y docker.io
  elif command -v dnf >/dev/null; then sudo dnf install -y moby-engine || sudo dnf install -y docker
  elif command -v pacman >/dev/null; then sudo pacman -S --needed --noconfirm docker
  elif command -v zypper >/dev/null; then sudo zypper install -y docker
  else die "don't know how to install Docker here. Install it (https://docs.docker.com/engine/install/), then run this again."
  fi
  if command -v systemctl >/dev/null; then sudo systemctl enable --now docker; fi
}

# The app folder is also where the app keeps your loads (Loads/), the database and the plugins you add
# (plugins/, where plugins write their own settings), so it can't simply be replaced.
# The previous install listed each file it copied in .install-manifest with its checksum. An update then:
#  - copies the new version over files you did not change;
#  - keeps a shipped file you changed since the last install (plugin settings, an updated
#    database) and puts the new version's copy next to it as <name>.new;
#  - backs up a different file under Loads/ or plugins/ that the manifest does not list (an install made by an
#    older install-docker.sh, or your own file where the new version ships one) as <name>.bak, then replaces it;
#  - deletes only files the previous install copied that the new version no longer has and that are unchanged.
# Anything else stays. An install without a manifest deletes nothing.
manifest=.install-manifest
if command -v sha256sum >/dev/null; then sha256=(sha256sum); else sha256=(shasum -a 256); fi

# "<sha256>  ./path" for each file under $1 (paths with a newline or backslash are left out: never deleted).
hash_tree() { (cd "$1" && find . -type f ! -name "$manifest" -exec "${sha256[@]}" {} + | grep -v '^\\' || true); }

# The checksum of ./path $1 in manifest $2, or nothing.
manifest_hash() { awk -v p="$1" 'substr($0, 67) == p { print substr($0, 1, 64); exit }' "$2"; }

copy_app() {   # copy_app <src> <dest>
  local from=$1 to=$2 tmp keep line hash path now old
  tmp=$(mktemp -d)
  hash_tree "$from" >"$tmp/new"
  cut -c67- "$tmp/new" >"$tmp/paths"
  mkdir -p "$to"
  # An update that stopped half way (a full disk) left your changed files set aside: put them back first, so the
  # steps below keep them again (the manifest is still the previous install's).
  for keep in "$to"/.install-kept.*; do
    [ -d "$keep" ] || continue
    (cd "$keep" && find . -type f) >"$tmp/left"
    while IFS= read -r path; do
      mkdir -p "$to/$(dirname "$path")"; mv -f "$keep/$path" "$to/$path"
      say "Put back your changed ${path#./} from an interrupted update"
    done <"$tmp/left"
    find "$keep" -depth -type d -empty -delete
  done
  keep=$(mktemp -d "$to/.install-kept.XXXXXX")   # in the app folder, so a failed copy can't lose your files
  : >"$tmp/kept"
  # Before copying: set aside the shipped files you changed, back up unlisted ones that differ.
  while IFS= read -r line; do
    hash=${line%%  *} path=${line#*  }
    [ -f "$to/$path" ] && [ ! -L "$to/$path" ] || continue
    now=$("${sha256[@]}" "$to/$path" | cut -c1-64)
    [ "$now" != "$hash" ] || continue                                       # already the new version's
    old=; [ ! -f "$to/$manifest" ] || old=$(manifest_hash "$path" "$to/$manifest")
    if [ -n "$old" ]; then
      [ "$now" != "$old" ] || continue                                      # unchanged since install: update it
      mkdir -p "$keep/$(dirname "$path")"; mv "$to/$path" "$keep/$path"; printf '%s\n' "$path" >>"$tmp/kept"
    else
      case $path in ./Loads/*|./plugins/*) cp -p "$to/$path" "$to/$path.bak"; say "Backed up ${path#./} as ${path#./}.bak" ;; esac
    fi
  done <"$tmp/new"
  cp -R "$from/." "$to/"
  while IFS= read -r path; do                                               # yours back, the new one as .new
    mv -f "$to/$path" "$to/$path.new"; mv "$keep/$path" "$to/$path"
    say "Kept your changed ${path#./}; the new version's copy is ${path#./}.new"
  done <"$tmp/kept"
  if [ -f "$to/$manifest" ]; then
    while IFS= read -r line; do
      hash=${line%%  *} path=${line#*  }
      case $path in ./*) ;; *) continue ;; esac
      case "$path/" in */../*) continue ;; esac
      [ "$path" != ./GordonsReloadingTool.db ] || continue                  # GRT's DB: yours (older zips shipped it)
      ! grep -Fxq -- "$path" "$tmp/paths" || continue                      # still shipped: just overwritten
      [ -f "$to/$path" ] && [ ! -L "$to/$path" ] || continue
      [ "$("${sha256[@]}" "$to/$path" | cut -c1-64)" = "$hash" ] || continue   # changed since install: yours, keep it
      rm -f "$to/$path"
      path=$(dirname "$path")
      while [ "$path" != . ] && rmdir "$to/$path" 2>/dev/null; do path=$(dirname "$path"); done   # only empty folders
    done <"$to/$manifest"
  fi
  cp "$tmp/new" "$to/$manifest"
  find "$keep" -depth -type d -empty -delete
  rm -rf "$tmp"
}

# A tester's database ships in the zip (Database/ in the app folder). Without it (an older zip) the user gets the zip
# again, or copies GordonsReloadingTool.db into the app folder; a Database folder in the user folder (UserData next to
# the app when portable) is a tester's Edit database copy.
db_hint() {   # db_hint <app folder>
  [ ! -f "$1/Database/propellant.xml" ] || return 0
  [ ! -f "$1/GordonsReloadingTool.db" ] || return 0
  [ ! -f "$1/UserData/Database/propellant.xml" ] || return 0
  [ ! -f "${XDG_CONFIG_HOME:-$HOME/.config}/GRTMultiPlatform/Database/propellant.xml" ] || return 0
  say ""
  say "One more step: the Database folder is missing. Download the GRTMultiPlatform zip again and keep"
  say "its Database folder with the app, or copy GordonsReloadingTool.db from your Gordon's Reloading Tool"
  say "folder (where GordonsReloadingTool.exe is) into $1."
  say "Without it the powder, bullet, caliber and gun lists stay empty."
}

# Started from the file manager ("Run in Terminal"), the window closes the moment this ends, before you can read it.
# So when no shell of yours started it, wait for Enter at the end, whether it worked or not.
pause_at_exit() {
  local parent
  [ -t 0 ] && [ -t 1 ] || return 0
  parent=$(ps -o comm= -p "$PPID" 2>/dev/null) || parent=
  case ${parent##*/} in bash|sh|dash|zsh|fish|ksh|mksh|tcsh|csh|sudo|su) return 0 ;; esac
  trap 'printf "\nPress Enter to close. "; read -r _ || true' EXIT
}

[ "${BASH_SOURCE[0]}" = "$0" ] || return 0   # sourced (by a test): define the functions only
pause_at_exit

[ "${1:-}" = --uninstall ] && { uninstall; exit 0; }
[ $# -eq 0 ] || die "usage: ./install-docker.sh [--uninstall]"
[ "$(uname -s)" = Linux ] || die "this is for Linux."
[ "$(uname -m)" = x86_64 ] || die "this GRTMultiPlatform is for 64-bit Intel/AMD PCs (x86_64); this one is $(uname -m)."
[ -x "$src/GRTMultiPlatform" ] || die "run it from the unzipped GRTMultiPlatform folder (GRTMultiPlatform not found next to it)."

# 1. Docker: install it if missing, start it, and let this user use it.
if ! command -v docker >/dev/null; then
  ask "Docker is not installed. Install it now?" || die "Docker is needed. Install it, then run this again."
  install_docker
fi
docker=(docker)
relogin=
if ! docker info >/dev/null 2>&1; then
  if command -v systemctl >/dev/null && ! systemctl is-active --quiet docker; then sudo systemctl start docker || true; fi
  if ! docker info >/dev/null 2>&1; then
    sudo docker info >/dev/null 2>&1 || die "Docker is installed but not running. Start it (sudo systemctl start docker) and run this again."
    if ! id -nG "${USER:-$(id -un)}" | grep -qw docker; then
      say "To start GRTMultiPlatform without a password, you need to be in the docker group."
      say "Note: anyone in the docker group can control Docker, which is the same as having root (admin) rights on"
      say "this computer. Only say yes if you're the only person who uses this account, or you trust everyone who does."
      ask "Add ${USER:-$(id -un)} to the docker group now?" || die "Without it the launcher can't start Docker. Run this again when you're ready."
      sudo usermod -aG docker "${USER:-$(id -un)}"
    fi
    relogin=1        # the new group only counts after logging in again; use sudo for the rest of this run
    docker=(sudo docker)
  fi
fi

# 2. The image: Ubuntu 24.04 (where the app is tested) with the libraries it needs. The app itself stays on the host.
say "Building the Docker image (the first time downloads about 50 MB)..."
"${docker[@]}" build -t "$image" - <<'DOCKERFILE'
FROM ubuntu:24.04
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      libx11-6 libice6 libsm6 libxext6 libxrender1 libxi6 libxrandr2 libxcursor1 \
      libfontconfig1 fonts-dejavu-core fonts-liberation2 libssl3 libicu74 ca-certificates cups-client \
    && rm -rf /var/lib/apt/lists/*
DOCKERFILE

# 3. The app: copied over any older copy, and files only the older version had are removed (see copy_app);
#    loads, plugins you added and anything you changed stay (a changed shipped file gets the new copy as .new).
if [ "$src" != "$dest" ]; then copy_app "$src" "$dest"; fi

# 4. The launcher: runs the app as you, on your screen (X11 or XWayland), with your home folder, printers and clock.
mkdir -p "$(dirname "$launcher")" "$(dirname "$menu")"
{ printf '#!/usr/bin/env bash\n# Starts GRTMultiPlatform in Docker; made by install-docker.sh. Arguments go to the app.\n'
  printf 'app=%q\n' "$dest"; } >"$launcher"
cat >>"$launcher" <<'LAUNCHER'
tell() { printf 'grtmultiplatform: %s\n' "$*" >&2; command -v notify-send >/dev/null && notify-send GRTMultiPlatform "$*"; true; }
if ! docker info >/dev/null 2>&1; then
  tell "Docker isn't running, or you can't use it yet. If install-docker.sh just added you to the docker group, log out and back in."
  exit 1
fi
if [ -z "${DISPLAY:-}" ] && [ "${1:-}" != --selftest ]; then
  tell "No X11 display (DISPLAY is empty). On Wayland the desktop needs XWayland, which most have."
  exit 1
fi
# label=disable: SELinux (Fedora) would otherwise block the home folder mount
args=(run --rm --init --network=host --ipc=host --security-opt label=disable --user "$(id -u):$(id -g)" -e HOME="$HOME" -e USER="${USER:-}"
      -e DISPLAY="${DISPLAY:-}" -e LANG="${LANG:-C.UTF-8}" -v "$HOME:$HOME" -w "$HOME")
# One /tmp and the host's process ids for all your copies: .NET keeps the "already running" lock and the pipe a
# second start hands its files over in /tmp, and checks the lock's owner by process id
tmp=${XDG_RUNTIME_DIR:-}; { [ -d "$tmp" ] && [ -w "$tmp" ]; } || tmp=$HOME/.cache; tmp=$tmp/grtmultiplatform
mkdir -p -m 700 "$tmp" && args+=(-v "$tmp:/tmp" --pid=host)
args+=(-v /tmp/.X11-unix:/tmp/.X11-unix:ro)   # after the /tmp mount, which it sits in
[ -n "${XAUTHORITY:-}" ] && [ -e "$XAUTHORITY" ] && args+=(-e XAUTHORITY="$XAUTHORITY" -v "$XAUTHORITY:$XAUTHORITY:ro")
[ -n "${XDG_CONFIG_HOME:-}" ] && args+=(-e XDG_CONFIG_HOME="$XDG_CONFIG_HOME" -v "$XDG_CONFIG_HOME:$XDG_CONFIG_HOME")
[ -n "${TZ:-}" ] && args+=(-e TZ="$TZ")
[ -e /etc/localtime ] && args+=(-v /etc/localtime:/etc/localtime:ro)
[ -S /run/cups/cups.sock ] && args+=(-v /run/cups/cups.sock:/run/cups/cups.sock)
docker --version 2>/dev/null | grep -qi podman && args+=(--userns=keep-id)   # podman's docker: keep your own user id
exec docker "${args[@]}" grtmultiplatform "$app/GRTMultiPlatform" "$@"
LAUNCHER
chmod +x "$launcher"

cat >"$menu" <<MENU
[Desktop Entry]
Type=Application
Name=GRTMultiPlatform
Comment=Reloading tool (runs in Docker)
Exec="$launcher"
Icon=$dest/GRTMultiPlatform.png
Terminal=false
Categories=Utility;
MENU
command -v update-desktop-database >/dev/null && update-desktop-database "$(dirname "$menu")" >/dev/null 2>&1 || true

say ""
say "Done. Start GRTMultiPlatform from your applications menu."
case ":$PATH:" in *":$HOME/.local/bin:"*) say "In a terminal: grtmultiplatform" ;; *) say "In a terminal: $launcher" ;; esac
[ -n "$relogin" ] && say "You were just added to the docker group: log out and back in once before starting it."
say "To update: unzip the new version and run its install-docker.sh. To remove: ./install-docker.sh --uninstall"
db_hint "$dest"
