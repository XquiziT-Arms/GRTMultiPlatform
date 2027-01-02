"""Run: python3 -I packaging/grtmultiplatform/test_check_zip.py"""
import os
import re
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I drops the script dir
import check_zip  # noqa: E402

ENC_DB = b'\xba\x37\xf9\xe4' + b'\0' * 60
EXEC, PLAIN, DIR = 0o100755 << 16, 0o100644 << 16, (0o40755 << 16) | 0x10


def make(entries):
    """entries: {name: (bytes, external_attr)} → path of a new zip."""
    fd, path = tempfile.mkstemp(suffix='.zip')
    os.close(fd)
    with zipfile.ZipFile(path, 'w') as z:
        for name, (data, attr) in entries.items():
            info = zipfile.ZipInfo(name)
            info.external_attr = attr
            z.writestr(info, data)
    return path


def common():
    return {'GRTMultiPlatform/README.txt': (b'x', PLAIN),
            'GRTMultiPlatform/LICENSE.txt': (b'x', PLAIN),
            'GRTMultiPlatform/NOTICE.txt': (b'x', PLAIN),
            'GRTMultiPlatform/plugins/README.txt': (b'x', PLAIN),
            'GRTMultiPlatform/plugins/LICENSES.txt': (b'x', PLAIN),
            'GRTMultiPlatform/Loads/': (b'', DIR)}


def locales(base):
    return {base + 'locales/gmp.%s.locale' % c: (b'x', PLAIN) for c in check_zip.LANGUAGES}


def database(base):
    e = {base + 'Database/' + f: (b'<x/>', PLAIN) for f in check_zip.DATABASE}
    e[base + 'Database/pictures/0a.jpg'] = (b'\xff\xd8', PLAIN)
    return e


def linux(**extra):
    e = common()
    e['GRTMultiPlatform/GRTMultiPlatform'] = (b'\x7fELF', EXEC)
    e['GRTMultiPlatform/doku/en/report/default-full.txt'] = (b'x', PLAIN)
    e['GRTMultiPlatform/help/en/doku/start.txt'] = (b'x', PLAIN)
    e.update(locales('GRTMultiPlatform/'))
    e.update(database('GRTMultiPlatform/'))
    e['GRTMultiPlatform/install.sh'] = (b'#!/bin/sh', EXEC)
    e['GRTMultiPlatform/install-docker.sh'] = (b'#!/bin/sh', EXEC)
    e['GRTMultiPlatform/GRTMultiPlatform.png'] = (b'x', PLAIN)
    e.update(native_plugins(LINUX_PLUGINS))
    e.update(extra)
    return e


def mac():
    e = common()
    c = 'GRTMultiPlatform/GRTMultiPlatform.app/Contents/'
    e[c + 'Info.plist'] = (b'x', PLAIN)
    e[c + 'MacOS/GRTMultiPlatform'] = (b'x', EXEC)
    e[c + 'Resources/GRTMultiPlatform.icns'] = (b'x', PLAIN)
    e[c + 'MacOS/doku/en/report/default-full.txt'] = (b'x', PLAIN)
    e[c + 'MacOS/help/en/doku/start.txt'] = (b'x', PLAIN)
    e['GRTMultiPlatform/Unblock GRTMultiPlatform.command'] = (b'x', EXEC)
    e.update(locales(c + 'MacOS/'))
    e.update(database(c + 'MacOS/'))
    e.update(native_plugins(MAC_PLUGINS))
    return e


def manifest(**launch):
    """A plugin manifest with the given launch keys (launch_windows='x.exe' → launch-windows="x.exe")."""
    attrs = ' '.join('%s="%s"' % (k.replace('_', '-'), v) for k, v in launch.items())
    return ('<?xml version="1.0" encoding="UTF-8"?>\n<GordonsReloadingTool><!-- launch-windows="old.exe" -->'
            '<plugin name="p" %s launch-type="ondemand"/></GordonsReloadingTool>' % attrs).encode()


WIN_EXES = {'GRTChronoImporter': 'GRTChronoImporter.exe', 'MillerStabilityPy': 'MillerStabilityPy.exe',
            'ReloadingToolkit': 'GRT_Reloading_Toolkit.exe', 'SeatingDepth': 'SeatingDepth.exe',
            'ShotMarker': 'GRT_ShotMarker.exe'}


# Plugins with their own macOS / Linux builds (folder → program)
LINUX_PLUGINS = {'MillerStabilityPy': 'MillerStabilityPy'}
MAC_PLUGINS = dict(LINUX_PLUGINS)


def native_plugins(plugins):
    e = {}
    for name, exe in plugins.items():
        p = 'GRTMultiPlatform/plugins/%s/' % name
        keys = {'launch_windows': WIN_EXES[name], 'launch_macos': exe}
        if name in LINUX_PLUGINS:
            keys['launch_linux'] = exe
        e[p + 'com.grt.plugin.xml'] = (manifest(**keys), PLAIN)
        e[p + exe] = (b'x', EXEC)
    return e


def windows():
    e = common()
    e['GRTMultiPlatform/GRTMultiPlatform.exe'] = (b'MZ', PLAIN)
    e['GRTMultiPlatform/doku/en/report/default-full.txt'] = (b'x', PLAIN)
    e['GRTMultiPlatform/help/en/doku/start.txt'] = (b'x', PLAIN)
    e.update(locales('GRTMultiPlatform/'))
    e.update(database('GRTMultiPlatform/'))
    for name in check_zip.WIN_PLUGINS:
        e['GRTMultiPlatform/plugins/%s/com.grt.plugin.xml' % name] = (manifest(launch_windows=WIN_EXES[name]), PLAIN)
        e['GRTMultiPlatform/plugins/%s/%s' % (name, WIN_EXES[name])] = (b'MZ', PLAIN)
    return e


class CheckZip(unittest.TestCase):
    def errors(self, entries, rid):
        path = make(entries)
        try:
            return check_zip.check(path, rid)
        finally:
            os.remove(path)

    def test_a_zip_without_the_shipped_database_is_reported(self):
        for rid, entries, base in (('linux-x64', linux(), 'GRTMultiPlatform/'), ('win-x64', windows(), 'GRTMultiPlatform/'),
                                   ('osx-arm64', mac(), 'GRTMultiPlatform/GRTMultiPlatform.app/Contents/MacOS/')):
            with self.subTest(rid=rid):
                self.assertEqual([], self.errors(entries, rid))
                del entries[base + 'Database/projectile.xml']
                del entries[base + 'Database/pictures/0a.jpg']
                self.assertEqual(['no Database/projectile.xml under ' + base, 'no Database/pictures/*.jpg under ' + base],
                                 self.errors(entries, rid))

    def test_plugin_without_its_program_is_reported(self):
        exe = 'GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy'
        e = linux()
        del e[exe]
        self.assertIn('missing ' + exe, self.errors(e, 'linux-x64'))

    def test_plugin_without_execute_bit_is_reported(self):
        exe = 'GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy'
        for rid, entries in (('linux-x64', linux()), ('osx-arm64', mac())):
            with self.subTest(rid=rid):
                entries[exe] = (b'x', PLAIN)
                self.assertIn('not executable: ' + exe, self.errors(entries, rid))

    def test_mac_and_linux_zips_without_a_bundled_plugin_are_reported(self):
        for rid, make_entries, plugins in (('linux-x64', linux, LINUX_PLUGINS), ('osx-arm64', mac, MAC_PLUGINS),
                                           ('osx-x64', mac, MAC_PLUGINS)):
            for name in plugins:
                with self.subTest(rid=rid, plugin=name):
                    e = make_entries()
                    del e['GRTMultiPlatform/plugins/%s/com.grt.plugin.xml' % name]
                    self.assertEqual(['missing GRTMultiPlatform/plugins/%s/com.grt.plugin.xml' % name],
                                     self.errors(e, rid))

    def test_intel_mac_zip_without_miller_is_reported(self):   # Miller's Intel build (build-mac.sh x86_64)
        e = mac()
        del e['GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy']
        self.assertIn('missing GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy', self.errors(e, 'osx-x64'))

    def test_good_intel_mac_zip_passes(self):
        self.assertEqual([], self.errors(mac(), 'osx-x64'))

    def test_good_linux_zip_passes(self):
        self.assertEqual([], self.errors(linux(), 'linux-x64'))

    def test_good_mac_zip_passes(self):
        self.assertEqual([], self.errors(mac(), 'osx-arm64'))

    def test_good_windows_zip_passes(self):
        self.assertEqual([], self.errors(windows(), 'win-x64'))

    def test_windows_zip_without_a_bundled_plugin_is_reported(self):
        e = windows()
        del e['GRTMultiPlatform/plugins/MillerStabilityPy/com.grt.plugin.xml']
        self.assertEqual(['missing GRTMultiPlatform/plugins/MillerStabilityPy/com.grt.plugin.xml'], self.errors(e, 'win-x64'))

    def test_windows_plugin_without_its_program_is_reported(self):   # a half-copied plugin folder
        e = windows()
        del e['GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy.exe']
        self.assertEqual(['missing GRTMultiPlatform/plugins/MillerStabilityPy/MillerStabilityPy.exe'], self.errors(e, 'win-x64'))

    def test_extra_plugin_needs_the_program_its_manifest_names(self):   # misspelt launch key
        e = linux(**{'GRTMultiPlatform/plugins/Extra/com.grt.plugin.xml': (manifest(launch_linux='extra'), PLAIN),
                     'GRTMultiPlatform/plugins/Extra/Extra': (b'x', EXEC)})
        self.assertEqual(['missing GRTMultiPlatform/plugins/Extra/extra'], self.errors(e, 'linux-x64'))

    def test_retired_plugins_are_reported(self):
        # SeatingDepth: GMP sets seating depth from CBTO + BBTO itself.
        # GRTChronoImporter: GMP has its imports and Chrono vs Sim itself.
        # ReloadingToolkit: held out until its bugs are fixed.
        # ShotMarker: GMP imports ShotMarker exports itself (1.1.87).
        for name in ('SeatingDepth', 'GRTChronoImporter', 'ReloadingToolkit', 'ShotMarker'):
            old = {'GRTMultiPlatform/plugins/%s/com.grt.plugin.xml' % name: (
                       manifest(launch_windows=name + '.exe', launch_linux=name), PLAIN),
                   'GRTMultiPlatform/plugins/%s/%s' % (name, name): (b'x', EXEC),
                   'GRTMultiPlatform/plugins/%s/%s.exe' % (name, name): (b'MZ', PLAIN)}
            for rid, make_entries in (('linux-x64', linux), ('osx-arm64', mac), ('osx-x64', mac), ('win-x64', windows)):
                with self.subTest(plugin=name, rid=rid):
                    e = make_entries()
                    e.update(old)
                    self.assertEqual(['retired plugin in zip: GRTMultiPlatform/plugins/%s/' % name], self.errors(e, rid))

    def test_mac_falls_back_to_the_linux_launch_key(self):   # as PluginManifest.Executable does
        e = mac()
        e['GRTMultiPlatform/plugins/MillerStabilityPy/com.grt.plugin.xml'] = (
            manifest(launch_windows='MillerStabilityPy.exe', launch_linux='MillerStabilityPy'), PLAIN)
        self.assertEqual([], self.errors(e, 'osx-arm64'))

    def test_plugin_with_no_launch_key_for_the_os_is_reported(self):
        e = linux(**{'GRTMultiPlatform/plugins/Extra/com.grt.plugin.xml': (manifest(launch_windows='x.exe'), PLAIN)})
        self.assertEqual(['no launch-linux in GRTMultiPlatform/plugins/Extra/com.grt.plugin.xml'],
                         self.errors(e, 'linux-x64'))

    def test_unreadable_manifest_is_reported(self):
        e = linux(**{'GRTMultiPlatform/plugins/Extra/com.grt.plugin.xml': (b'<plugin', PLAIN)})
        self.assertEqual(['bad manifest GRTMultiPlatform/plugins/Extra/com.grt.plugin.xml'], self.errors(e, 'linux-x64'))

    def test_mac_and_python_leftovers_are_reported(self):
        for bad in ('plugins/MillerStabilityPy/.DS_Store', 'plugins/MillerStabilityPy/_internal/__pycache__/',
                    'plugins/MillerStabilityPy/_internal/x.pyc'):
            with self.subTest(bad=bad):
                errs = self.errors(linux(**{'GRTMultiPlatform/' + bad: (b'x', PLAIN)}), 'linux-x64')
                self.assertEqual(['forbidden file: GRTMultiPlatform/' + bad], errs)

    def test_plugin_editor_backups_are_reported(self):   # GRT's plugin folders carry *.cfg~ leftovers
        e = windows()
        e['GRTMultiPlatform/plugins/MillerStabilityPy/x.cfg~'] = (b'x', PLAIN)
        self.assertEqual(['forbidden file: GRTMultiPlatform/plugins/MillerStabilityPy/x.cfg~'], self.errors(e, 'win-x64'))

    def test_missing_exec_bit_is_reported(self):
        e = linux()
        e['GRTMultiPlatform/GRTMultiPlatform'] = (b'\x7fELF', PLAIN)
        self.assertTrue(any('not executable' in m for m in self.errors(e, 'linux-x64')))

    def test_mac_unblock_script_is_required_and_executable(self):
        name = 'GRTMultiPlatform/Unblock GRTMultiPlatform.command'
        for rid in ('osx-arm64', 'osx-x64'):
            with self.subTest(rid=rid):
                e = mac()
                e[name] = (b'x', PLAIN)
                self.assertIn('not executable: ' + name, self.errors(e, rid))
                del e[name]
                self.assertIn('missing ' + name, self.errors(e, rid))

    def test_missing_required_file_is_reported(self):
        e = mac()
        del e['GRTMultiPlatform/GRTMultiPlatform.app/Contents/Info.plist']
        self.assertTrue(any('missing' in m and 'Info.plist' in m for m in self.errors(e, 'osx-x64')))

    def test_linux_installers_and_their_icon_are_required(self):
        for name in ('install.sh', 'install-docker.sh', 'GRTMultiPlatform.png'):
            with self.subTest(name=name):
                e = linux()
                del e['GRTMultiPlatform/' + name]
                self.assertTrue(any('missing' in m and name in m for m in self.errors(e, 'linux-x64')))

    def test_linux_installers_must_be_executable(self):
        for name in ('install.sh', 'install-docker.sh'):
            with self.subTest(name=name):
                e = linux(**{'GRTMultiPlatform/' + name: (b'#!/bin/sh', PLAIN)})
                self.assertTrue(any('not executable' in m and name in m for m in self.errors(e, 'linux-x64')))

    def test_missing_loads_folder_is_reported(self):   # The zip comes with a Loads folder
        e = linux()
        del e['GRTMultiPlatform/Loads/']
        self.assertTrue(any('missing' in m and 'Loads/' in m for m in self.errors(e, 'linux-x64')))

    def test_missing_licence_or_notice_is_reported(self):   # GPL-3.0: every copy carries LICENSE and NOTICE
        for name in ('LICENSE.txt', 'NOTICE.txt'):
            with self.subTest(name=name):
                e = mac()
                del e['GRTMultiPlatform/' + name]
                self.assertTrue(any('missing' in m and name in m for m in self.errors(e, 'osx-arm64')))

    def test_missing_plugin_licences_are_reported(self):   # the plugins' MIT notices and their bundled runtimes'
        for rid, e in (('win-x64', windows()), ('osx-arm64', mac()), ('linux-x64', linux())):
            with self.subTest(rid=rid):
                del e['GRTMultiPlatform/plugins/LICENSES.txt']
                self.assertEqual(['missing GRTMultiPlatform/plugins/LICENSES.txt'], self.errors(e, rid))

    def test_missing_report_pages_are_reported(self):
        e = linux()
        del e['GRTMultiPlatform/doku/en/report/default-full.txt']
        self.assertTrue(any('missing' in m and 'default-full.txt' in m for m in self.errors(e, 'linux-x64')))
        e = mac()
        del e['GRTMultiPlatform/GRTMultiPlatform.app/Contents/MacOS/doku/en/report/default-full.txt']
        self.assertTrue(any('missing' in m and 'default-full.txt' in m for m in self.errors(e, 'osx-arm64')))

    def test_missing_locales_or_help_pages_are_reported(self):   # the csproj globs are silently empty without their files
        for rid, make_entries, base in (('linux-x64', linux, 'GRTMultiPlatform/'), ('win-x64', windows, 'GRTMultiPlatform/'),
                                        ('osx-arm64', mac, 'GRTMultiPlatform/GRTMultiPlatform.app/Contents/MacOS/')):
            for name, what in (('locales/gmp.de.locale', 'locales'), ('help/en/doku/start.txt', 'help pages')):
                with self.subTest(rid=rid, name=name):
                    e = make_entries()
                    del e[base + name]
                    self.assertEqual(1, len([m for m in self.errors(e, rid) if what in m]))

    def test_secrets_are_reported(self):
        for bad in ('grt-db.secret', 'x.secret', 'sign.pfx', 'GrtSecret.g.cs', 'id.pem', 'tls.key', 'sign.p12', 'release.env',
                    'env', '.env', 'run.log', '.install-manifest'):
            with self.subTest(bad=bad):
                errs = self.errors(linux(**{'GRTMultiPlatform/' + bad: (b'x', PLAIN)}), 'linux-x64')
                self.assertEqual(['forbidden file: GRTMultiPlatform/' + bad], errs)

    def test_forbidden_files_are_reported(self):
        for bad in ('GRTMultiPlatform/charlie.priv', 'GRTMultiPlatform/plain.db', 'GRTMultiPlatform/GRTMultiPlatform.pdb',
                    'GRTMultiPlatform/GordonsReloadingTool.exe'):
            with self.subTest(bad=bad):
                errs = self.errors(linux(**{bad: (b'x', PLAIN)}), 'linux-x64')
                self.assertTrue(any('forbidden' in m for m in errs), errs)

    def test_grt_database_is_forbidden(self):
        # GRT's DB is not ours to ship, encrypted or not; users copy their own (README.txt)
        for where in ('GRTMultiPlatform/', 'GRTMultiPlatform/GRTMultiPlatform.app/Contents/MacOS/'):
            with self.subTest(where=where):
                errs = self.errors(linux(**{where + 'GordonsReloadingTool.db': (ENC_DB, PLAIN)}), 'linux-x64')
                self.assertEqual(['forbidden file: %sGordonsReloadingTool.db' % where], errs)

    def test_plain_sqlite_db_is_reported(self):
        e = linux(**{'GRTMultiPlatform/plugins/x/data.db': (b'SQLite format 3\0' + b'\0' * 48, PLAIN)})
        self.assertTrue(any('not encrypted' in m for m in self.errors(e, 'linux-x64')))

    def test_plain_sqlite_under_any_name_is_reported(self):
        e = linux(**{'GRTMultiPlatform/plugins/x/cache.bin': (b'SQLite format 3\0' + b'\0' * 48, PLAIN)})
        errs = self.errors(e, 'linux-x64')
        self.assertTrue(any('not encrypted' in m and 'cache.bin' in m for m in errs), errs)

    def test_entry_outside_top_folder_is_reported(self):
        e = linux()
        e['stray.txt'] = (b'x', PLAIN)
        self.assertTrue(any('outside GRTMultiPlatform/' in m for m in self.errors(e, 'linux-x64')))

    def test_unknown_rid_is_reported(self):
        self.assertTrue(any('unknown rid' in m for m in self.errors(linux(), 'freebsd-x64')))


class Readme(unittest.TestCase):
    """README.txt's plugin counts match what the zips must carry."""
    WORDS = {'one': 1, 'two': 2, 'three': 3, 'four': 4, 'five': 5, 'six': 6}

    def test_plugin_counts_match_the_zips(self):
        here = os.path.dirname(os.path.abspath(__file__))
        with open(os.path.join(here, 'README.txt'), encoding='utf-8') as f:
            text = ' '.join(f.read().split())
        m = (re.search(r'The Windows zip comes with (\w+) plugins?, the macOS and Linux zips with (\w+)\.', text)
             or re.search(r'Every zip comes with (\w+)() plugins?\b', text))   # the same count everywhere
        self.assertIsNotNone(m, 'plugin count sentence not found in README.txt')
        self.assertEqual(len(check_zip.WIN_PLUGINS), self.WORDS[m.group(1)])
        for rid, names in check_zip.NATIVE_PLUGINS.items():
            with self.subTest(rid=rid):
                self.assertEqual(len(names), self.WORDS[m.group(2) or m.group(1)])


if __name__ == '__main__':
    unittest.main()
