#!/usr/bin/env bash
# Copy the database that ships with GMP into bundled-database/ (git-ignored); package.sh puts it in every zip as
# Database/ beside the program. It is a tester's: caliber.xml, projectile.xml, propellant.xml, image.xml and
# pictures/*.jpg (the plain database files, as Extras > Edit database writes them). Only those files are copied.
# Usage: packaging/grtmultiplatform/fetch-database.sh <folder with a tester's files>
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
root="$(cd "$here/../.." && pwd -P)"
src="${1:?usage: fetch-database.sh <folder with caliber.xml, projectile.xml, propellant.xml, image.xml, pictures/>}"
dest="$root/bundled-database"
for f in caliber.xml projectile.xml propellant.xml image.xml; do
  [ -s "$src/$f" ] || { echo "no $f in $src" >&2; exit 1; }
done
[ -d "$src/pictures" ] || { echo "no pictures folder in $src" >&2; exit 1; }
new="$dest.new"
rm -rf "${new:?}"
mkdir -p "$new/pictures"
cp "$src/caliber.xml" "$src/projectile.xml" "$src/propellant.xml" "$src/image.xml" "$new/"
find "$src/pictures" -maxdepth 1 -type f -name '*.jpg' -exec cp {} "$new/pictures/" \;
[ -n "$(ls "$new/pictures")" ] || { echo "no pictures/*.jpg in $src" >&2; rm -rf "${new:?}"; exit 1; }
rm -rf "${dest:?}"
mv "$new" "$dest"
echo "bundled-database: $(ls "$dest/pictures" | wc -l | tr -d ' ') pictures, $(du -sh "$dest" | cut -f1)"
