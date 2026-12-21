# GRTMultiPlatform packaging

Builds the zips users download, one per computer type.

    packaging/grtmultiplatform/package.sh               # all four: win-x64 osx-arm64 osx-x64 linux-x64
    packaging/grtmultiplatform/package.sh osx-arm64     # just one

Run it on the Mac, because the `.app` needs `codesign` and `ditto`. The file of Gordon's Reloading Tool, `GordonsReloadingTool.db`, is not
shipped: Charlie's database ships as the `Database` folder beside the program (`bundled-database/`, `fetch-database.sh`). The zips land in `dist/grtmultiplatform/<version>/`.
The version is `<Version>` in `src/Grt.App/Grt.App.csproj`.

Each zip contains one `GRTMultiPlatform/` folder:
- the app: `GRTMultiPlatform.exe` (Windows), `GRTMultiPlatform` (Linux), or `GRTMultiPlatform.app` (macOS,
  ad-hoc signed);
- `README.txt` (from `README.txt` here);
- `LICENSE.txt` and `NOTICE.txt` (the repo's `LICENSE` and `NOTICE`: GPL-3.0 for our code and
  what it does not cover);
- `plugins/README.txt` (from `plugins-README.txt`);
- `plugins/LICENSES.txt` (from `plugins-LICENSES.txt`): the plugins' MIT licence and the licences of the
  Python, Tcl/Tk, Pillow, .NET and system libraries their folders carry.

`check_zip.py` runs on every zip. It checks the layout and the execute bits, and checks that no
`GordonsReloadingTool.db`, plain SQLite file, `*.priv`, `plain.db`, `.pdb` or Gordon's Reloading Tool exe got in. Its
tests run with `python3 -I packaging/grtmultiplatform/test_check_zip.py`.

Smoke-run a build without a window:

    GRTMultiPlatform --selftest [file.grtload]      # prints pmax/v0 and the DB status ("none yet" is fine), exits 0 when ok

Icon: our own design (a cartridge in front of a pressure curve, "GMP" underneath), drawn by
`make_app_icon.py` (Pillow). Edit it and run `python3 -I packaging/grtmultiplatform/make_app_icon.py preview.png`
to rewrite `src/Grt.App/Assets/GRTMultiPlatform.ico` and `GRTMultiPlatform.icns` (both committed). Sizes up to
32 px use a plainer version without the text and grid.

Out of scope for v1:
- notarisation and Developer ID signing (not done; README.txt has the first-start steps);
- installers (MSIX, .dmg);
- `.grtload` file associations, and opening a `.grtload` by double-click on macOS
  (that needs an Apple-event handler).
