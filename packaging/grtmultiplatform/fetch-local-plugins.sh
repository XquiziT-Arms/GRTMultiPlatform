#!/usr/bin/env bash
# Copy the plugins built in their own repos into bundled-plugins/<rid> (git-ignored); package.sh picks them up.
#   Miller Stability: macOS (Apple silicon, Intel) and Linux
# Build it first, in its repo:  ./build-mac.sh  ./build-mac.sh x86_64  ./build-linux.sh   (→ dist/<rid>/<name>)
# The Windows plugins come from the Windows PC (fetch-plugins.sh).
# Usage: packaging/grtmultiplatform/fetch-local-plugins.sh
#   MILLER=<repo> overrides ~/Projects/GRT-Miller-Stability
# GRT Seating Depth is no longer bundled (GMP sets seating depth from CBTO + BBTO); its old folders are removed.
# GRT Chrono Importer neither (GMP has its imports and Chrono vs Sim); the same.
# ShotMarker Import neither (1.1.87: GMP imports ShotMarker .csv/.tar exports itself); the same, Windows too.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
root="$(cd "$here/../.." && pwd -P)"
miller="${MILLER:-$HOME/Projects/GRT-Miller-Stability}"
MAC_MIN=12.0   # LSMinimumSystemVersion in Info.plist: no Mach-O file may need a newer macOS
newest_minos() {   # highest minimum macOS of any Mach-O file under $1
  find "$1" -type f -print0 | while IFS= read -r -d '' f; do
    file -b "$f" | grep -q '^Mach-O' || continue
    otool -l "$f" | awk '/LC_BUILD_VERSION/{b=1} b&&$1=="minos"{print $2; b=0} /LC_VERSION_MIN_MACOSX/{v=1} v&&$1=="version"{print $2; v=0}'
  done | sort -t. -k1,1n -k2,2n | tail -1
}
KIND_osx_arm64='Mach-O 64-bit executable arm64'
KIND_osx_x64='Mach-O 64-bit executable x86_64'
KIND_linux_x64='ELF 64-bit LSB (pie )?executable, x86-64'   # .NET builds are pie, PyInstaller ones not
copy() {   # rid, plugin folder (dist/<rid>/<folder> in the repo), program, repo
  local rid="$1" name="$2" exe="$3" src="$4/dist/$1/$2" dest="$root/bundled-plugins/$1" kind
  kind="KIND_${rid//-/_}"; kind="${!kind}"
  file "$src/$exe" 2>/dev/null | grep -Eq "$kind" || { echo "no $kind build at $src/$exe: build it first" >&2; exit 1; }
  if [ "${rid%%-*}" = osx ]; then
    local m; m=$(newest_minos "$src")
    [ "$(printf '%s\n%s\n' "$m" "$MAC_MIN" | sort -t. -k1,1n -k2,2n | tail -1)" = "$MAC_MIN" ] ||
      { echo "$src needs macOS $m (must run on $MAC_MIN): build it with build-mac.sh, not Homebrew Python" >&2; exit 1; }
  fi
  rm -rf "${dest:?}/$name"
  mkdir -p "$dest"
  cp -R "$src" "$dest/"
  du -sh "$dest/$name"
}
for rid in osx-arm64 osx-x64 linux-x64; do   # check_zip.py NATIVE_PLUGINS
  copy "$rid" MillerStabilityPy MillerStabilityPy "$miller"
  rm -rf "${root:?}/bundled-plugins/$rid/SeatingDepth" "${root:?}/bundled-plugins/$rid/GRTChronoImporter"
done
for rid in osx-arm64 osx-x64 linux-x64 win-x64; do rm -rf "${root:?}/bundled-plugins/$rid/ShotMarker"; done
# The Windows builds come from the Windows PC (fetch-plugins.sh): say when one is an older version
ver() { sed -n 's/^ *version *= *"\([^"]*\)".*/\1/p' "$1" 2>/dev/null | head -1; }
for name in MillerStabilityPy; do
  mine=$(ver "$root/bundled-plugins/osx-arm64/$name/com.grt.plugin.xml") win=$(ver "$root/bundled-plugins/win-x64/$name/com.grt.plugin.xml")
  [ "$mine" = "$win" ] || echo "note: Windows $name is ${win:-missing}, the Mac/Linux builds are $mine (rebuild it on the Windows PC, then fetch-plugins.sh)" >&2
done
