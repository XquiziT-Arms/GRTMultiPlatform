"""Check a GRTMultiPlatform release zip: layout, execute bits, the shipped database (Charlie's plain files), no GRT .db,
no private files.

Usage: python3 -I check_zip.py <zip> <rid>     exit 0 = ok, 1 = problems (one FAIL line each)
"""
import fnmatch
import posixpath
import sys
import xml.etree.ElementTree as ET
import zipfile

TOP = 'GRTMultiPlatform/'
COMMON = ['README.txt', 'LICENSE.txt', 'NOTICE.txt', 'plugins/README.txt',
          'plugins/LICENSES.txt', 'Loads/']  # LICENSES.txt: the plugins' and their bundled libraries' notices
REPORT = 'doku/en/report/default-full.txt'  # GMP's report pages (reports/ in the repo) ship next to the exe
APP = {
    'win-x64': (['GRTMultiPlatform.exe', REPORT], []),
    'linux-x64': (['GRTMultiPlatform', REPORT, 'install.sh', 'install-docker.sh', 'GRTMultiPlatform.png'],
                  ['GRTMultiPlatform', 'install.sh', 'install-docker.sh']),  # install.sh: menu entry + desktop icon;
                  # install-docker.sh: runs the app in Docker on any distro
    'osx-arm64': (['GRTMultiPlatform.app/Contents/Info.plist', 'GRTMultiPlatform.app/Contents/MacOS/GRTMultiPlatform',
                   'GRTMultiPlatform.app/Contents/Resources/GRTMultiPlatform.icns', 'GRTMultiPlatform.app/Contents/MacOS/' + REPORT,
                   'Unblock GRTMultiPlatform.command'],   # clears the download block (README.txt)
                  ['GRTMultiPlatform.app/Contents/MacOS/GRTMultiPlatform', 'Unblock GRTMultiPlatform.command']),
}
APP['osx-x64'] = tuple(list(x) for x in APP['osx-arm64'])  # own lists, extended below
# Plugins with their own macOS (arm64, x64) and Linux builds (bundled-plugins/<rid>, fetch-local-plugins.sh).
# Every plugin's program is checked from its manifest (see plugin_errors).
_NATIVE = ['MillerStabilityPy']
NATIVE_PLUGINS = {'osx-arm64': _NATIVE, 'osx-x64': _NATIVE, 'linux-x64': _NATIVE}
for _rid, _names in NATIVE_PLUGINS.items():
    APP[_rid][0].extend('plugins/%s/com.grt.plugin.xml' % n for n in _names)
# Plugins the Windows zip ships (bundled-plugins/win-x64: from the Windows PC, fetch-plugins.sh)
WIN_PLUGINS = ['MillerStabilityPy']
APP['win-x64'][0].extend('plugins/%s/com.grt.plugin.xml' % n for n in WIN_PLUGINS)
# Plugins no zip may carry any more (a stale bundled-plugins folder would bring them back).
# SeatingDepth: GMP sets seating depth from CBTO + BBTO itself.
# GRTChronoImporter: GMP has the chronograph imports and Chrono vs Sim itself.
# ReloadingToolkit (FREESHOTER): held out from 1.0.0 until its open bugs are fixed (user).
# ShotMarker: GMP imports ShotMarker .csv/.tar exports itself since 1.1.87.
# The shipped first translations of our texts (locales/gmp.<code>.locale, from src/Grt.App/Translations)
LANGUAGES = ['af', 'cs', 'da', 'de', 'el', 'es', 'es-419', 'fi', 'fr', 'hr', 'hu', 'it', 'ja', 'ko', 'nb', 'nl',
             'pl', 'pt', 'pt-br', 'ro', 'ru', 'sk', 'sl', 'sv', 'uk', 'zh']
RETIRED_PLUGINS = ['SeatingDepth', 'GRTChronoImporter', 'ReloadingToolkit', 'ShotMarker']
# The database that ships with GMP (a tester's): plain files in Database/ beside the program
# (bundled-database/, fetch-database.sh); the app opens it when the user has none of their own (AppArgs.DatabasePath)
DATABASE = ['caliber.xml', 'projectile.xml', 'propellant.xml', 'image.xml']
# GordonsReloadingTool.db: GRT's database is not ours to ship; users copy their own next to the app (README.txt)
FORBIDDEN = ['GordonsReloadingTool.db', '*.priv', 'plain.db', '*.pdb', 'GordonsReloadingTool.exe', 'GRT_DB_KEY.png', '*.db-journal', '*~',
             '.DS_Store', '__pycache__', '*.pyc', 'grt-db.secret', '*.secret', '*.pfx', 'GrtSecret.g.cs',
             '*.pem', '*.key', '*.p12', '*.env', 'env', '.env', '*.log',  # keys, settings files, logs (local paths)
             '.install-manifest']  # install-docker.sh's list in an installed copy, not in a fresh build
SQLITE_MAGIC = b'SQLite format 3\0'


def launch_key(plugin, rid):
    """The manifest key the host starts on this OS (PluginManifest.Executable: macOS falls back to Linux)."""
    if rid == 'win-x64':
        return 'launch-windows'
    if rid.startswith('osx-') and plugin.get('launch-macos', '').strip():
        return 'launch-macos'
    return 'launch-linux'


def plugin_errors(z, infos, rid):
    """Each plugins/<dir>/com.grt.plugin.xml must name a program that is in the zip (and executable off Windows)."""
    errors = []
    for name in sorted(infos):
        parts = name.split('/')
        if len(parts) != 4 or parts[1] != 'plugins' or parts[3] != 'com.grt.plugin.xml':
            continue
        try:
            plugin = ET.fromstring(z.read(name)).find('plugin')
        except ET.ParseError:
            plugin = None
        if plugin is None:
            errors.append('bad manifest %s' % name)
            continue
        key = launch_key(plugin, rid)
        rel = plugin.get(key, '').strip().replace('\\', '/')
        if not rel:
            errors.append('no %s in %s' % (key, name))
            continue
        exe = posixpath.normpath('/'.join(parts[:3] + [rel]))
        info = infos.get(exe)
        if info is None:
            errors.append('missing %s' % exe)
        elif rid != 'win-x64' and not (info.external_attr >> 16) & 0o111:
            errors.append('not executable: %s' % exe)
    return errors


def check(path, rid):
    if rid not in APP:
        return ['unknown rid %s' % rid]
    required, executable = APP[rid]
    errors = []
    with zipfile.ZipFile(path) as z:
        infos = {i.filename: i for i in z.infolist()}
        for name in infos:
            if not name.startswith(TOP):
                errors.append('outside GRTMultiPlatform/: %s' % name)
            base = posixpath.basename(name.rstrip('/'))
            if any(fnmatch.fnmatch(base, p) for p in FORBIDDEN):
                errors.append('forbidden file: %s' % name)
        for rel in COMMON + required:
            if TOP + rel not in infos:
                errors.append('missing %s' % (TOP + rel))
        for rel in executable:
            info = infos.get(TOP + rel)
            if info is not None and not (info.external_attr >> 16) & 0o111:
                errors.append('not executable: %s' % (TOP + rel))
        errors.extend(plugin_errors(z, infos, rid))
        for n in RETIRED_PLUGINS:
            d = TOP + 'plugins/%s/' % n
            if any(name.startswith(d) for name in infos):
                errors.append('retired plugin in zip: ' + d)
        # the csproj globs are silently empty without their files
        app_dir = TOP + ('GRTMultiPlatform.app/Contents/MacOS/' if rid.startswith('osx-') else '')
        missing = [c for c in LANGUAGES if app_dir + 'locales/gmp.%s.locale' % c not in infos]
        if missing:
            errors.append('no locales/gmp.%s.locale under %s' % (','.join(missing), app_dir))
        if app_dir + 'help/en/doku/start.txt' not in infos:
            errors.append('no help pages (help/en/) under %s' % app_dir)
        db = app_dir + 'Database/'
        missing = [f for f in DATABASE if db + f not in infos]
        if missing:
            errors.append('no Database/%s under %s' % (','.join(missing), app_dir))
        if not any(n.startswith(db + 'pictures/') and n.endswith('.jpg') for n in infos):
            errors.append('no Database/pictures/*.jpg under %s' % app_dir)
        for name, info in infos.items():
            if info.is_dir():
                continue
            with z.open(info) as f:
                if f.read(len(SQLITE_MAGIC)) == SQLITE_MAGIC:
                    errors.append('not encrypted (plain SQLite): %s' % name)
    return errors


if __name__ == '__main__':
    zpath, rid = sys.argv[1], sys.argv[2]
    errs = check(zpath, rid)
    for e in errs:
        print('FAIL: %s' % e)
    if not errs:
        with zipfile.ZipFile(zpath) as z:
            print('ok %s (%d entries)' % (zpath, len(z.infolist())))
    sys.exit(1 if errs else 0)
