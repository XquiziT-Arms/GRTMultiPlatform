#!/usr/bin/env bash
# Build the GRTMultiPlatform test zips. Run on macOS (the .app needs codesign/ditto).
# Usage: packaging/grtmultiplatform/package.sh [rid...]   default: win-x64 osx-arm64 osx-x64 linux-x64
# Output: dist/grtmultiplatform/<version>/GRTMultiPlatform-<version>-build<n>-<rid>.zip (dist/ is gitignored); <n> is the git
# commit count, the same build number the app shows in its title bar
set -euo pipefail
# Physical paths (pwd -P): ~/Projects is a symlink, and MSBuild deletes ref assemblies when paths alias.
here="$(cd "$(dirname "$0")" && pwd -P)"
root="$(cd "$here/../.." && pwd -P)"
. "$root/tools/dotnet-env.sh"
# GRT's own database is not shipped; a tester's ships as Database/ beside the program (bundled-database/,
# fetch-database.sh).
[ -s "$root/bundled-database/propellant.xml" ] ||
  { echo "missing bundled-database: run packaging/grtmultiplatform/fetch-database.sh <Charlie's database folder>" >&2; exit 1; }
# GRT's DB passphrase (git-ignored, compiled in by src/Grt.DbCodec/GrtSecret.targets); without it the app can't open the DB
secret="${GrtDbSecretFile:-$root/grt-db.secret}"
[ -s "$secret" ] || { echo "missing $secret (the database passphrase file)" >&2; exit 1; }
ver="$(dotnet msbuild "$root/src/Grt.App/Grt.App.csproj" -getProperty:Version)"
[ -n "$ver" ] || { echo "no <Version> in Grt.App.csproj" >&2; exit 1; }
build="$(git -C "$root" rev-list --count HEAD)"
out="$root/dist/grtmultiplatform/$ver"
mkdir -p "$out"
if [ $# -gt 0 ]; then rids=("$@"); else rids=(win-x64 osx-arm64 osx-x64 linux-x64); fi
# The .NET runtime bundled into each zip: the newest 10.0 patch on NuGet, not the one the SDK knows (it lags behind).
# Its runtime packs come from NuGet like any package. Raise it with each .NET 10 patch.
net_runtime="${NET_RUNTIME:-10.0.16}"

for rid in "${rids[@]}"; do
  case "$rid" in win-x64|osx-arm64|osx-x64|linux-x64) ;; *) echo "unknown rid $rid" >&2; exit 1 ;; esac
  pub="$out/publish-$rid"
  stage="$out/stage-$rid"
  rm -rf "${pub:?}" "${stage:?}"
  dotnet publish "$root/src/Grt.App/Grt.App.csproj" -c Release -r "$rid" --self-contained \
    -p:RuntimeFrameworkVersion="$net_runtime" -p:DebugType=none -o "$pub" >"$out/publish-$rid.log" || { tail -20 "$out/publish-$rid.log" >&2; exit 1; }
  cp -R "$root/bundled-database" "$pub/Database"   # beside the program; inside the .app on macOS (signed with it)
  app="$stage/GRTMultiPlatform"
  mkdir -p "$app/plugins" "$app/Loads"   # Loads: where the Open/Save dialogs start (#8)
  case "$rid" in
    osx-*)
      contents="$app/GRTMultiPlatform.app/Contents"
      mkdir -p "$contents/MacOS" "$contents/Resources"
      cp -R "$pub/." "$contents/MacOS/"
      sed "s/@VERSION@/$ver/g" "$here/Info.plist" >"$contents/Info.plist"
      cp "$here/GRTMultiPlatform.icns" "$contents/Resources/"
      codesign --force --deep --sign - "$app/GRTMultiPlatform.app"
      codesign --verify --deep --strict "$app/GRTMultiPlatform.app"
      cp "$here/Unblock GRTMultiPlatform.command" "$app/"   # clears the download block (README.txt, macOS)
      chmod +x "$app/Unblock GRTMultiPlatform.command"
      ;;
    *)
      cp -R "$pub/." "$app/"
      ;;
  esac
  if [ "$rid" = linux-x64 ]; then   # install.sh: menu entry + desktop icon; install-docker.sh: runs it in Docker
    cp "$here/install.sh" "$here/install-docker.sh" "$here/GRTMultiPlatform.png" "$app/"
    chmod +x "$app/install.sh" "$app/install-docker.sh"
  fi
  cp "$here/README.txt" "$app/README.txt"
  cp "$root/LICENSE" "$app/LICENSE.txt"   # GPL-3.0: our licence and NOTICE travel with every copy
  cp "$root/NOTICE" "$app/NOTICE.txt"
  cp "$here/plugins-README.txt" "$app/plugins/README.txt"
  cp "$here/plugins-LICENSES.txt" "$app/plugins/LICENSES.txt"   # the plugins' MIT notices and their bundled libraries'
  if [ -d "$root/bundled-plugins/$rid" ]; then cp -R "$root/bundled-plugins/$rid/." "$app/plugins/"   # fetch-plugins.sh
  elif [ "$rid" = win-x64 ]; then echo "missing bundled-plugins/win-x64: run packaging/grtmultiplatform/fetch-plugins.sh" >&2; exit 1
  else echo "missing bundled-plugins/$rid: run packaging/grtmultiplatform/fetch-local-plugins.sh" >&2; exit 1; fi
  zip_path="$out/GRTMultiPlatform-$ver-build$build-$rid.zip"
  rm -f "$zip_path"
  case "$rid" in
    osx-*) ditto -c -k --norsrc --noextattr --noqtn --keepParent "$app" "$zip_path" ;;  # no __MACOSX/._ entries
    *) (cd "$stage" && zip -qry "$zip_path" GRTMultiPlatform) ;;
  esac
  python3 -I "$here/check_zip.py" "$zip_path" "$rid"
  rm -rf "${pub:?}" "${stage:?}" "$out/publish-$rid.log"
done
