"""Writes GMP's parity manifest: everything a user can reach in GMP that GMP Web has to answer for.

Run from anywhere:  python3 -I tools/parity/parity-manifest.py [ROOT] [-o OUT.json]
  ROOT  a GMP tree with src/Grt.App (a checkout or a `git archive` extract); default: this script's repo.
  OUT   where to write the JSON; default: stdout.

Entries (sorted by id, no dates, so two manifests diff cleanly):
  command:<Class>.<Name>Command    every [RelayCommand] (CommunityToolkit's name: an "On" prefix and an "Async" suffix
                                   dropped) and every hand-made public ...Command property in ViewModels/
  menu:<Menu_X>/<Cmd_Y>[/...]      every main window menu item (ViewModels/MenuModel.cs), by the string keys
                                   of its path; gesture = the one shown; at = its place among its menu's items (menu,
                                   toolbar and tab entries: from 0); desktopOnly = no such item in a browser
  toolbar:<Cmd_X | Name>           every main toolbar button (the plugin buttons are one entry, toolbar:PluginButtons)
  key:<gesture>                    every key binding a menu entry makes (Binds; Default gesture, macOS beside it),
                                   KeysOnly's too
  tab:<Cmd_X> / tab:button/<Cmd_X> the tab strip's context menu (MenuModel.Tab) and its close button (MainWindow.axaml)
  string:<Cmd_X | Menu_X>          every Cmd_* / Menu_* key of Strings.resx
  window:<Name>                    every *Window.axaml (and a Window subclass made in code alone, axaml=false)

Static parsing only (no build), so it runs on the sync's extract. Grt.App.Tests' ParityManifestTests checks it
against reflection and the window built from MenuModel, so a parser miss fails GMP's tests, not the web sync.
Tests: dotnet test tests/Grt.App.Tests --filter ParityManifest
"""
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

SCHEMA = 1
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
STR = re.compile(r'^\{l:Str\s+(\w+)\}$')
BIND = re.compile(r'\{Binding\s+(?:\$parent\[Window\]\.\(\([\w:.]+\)DataContext\)\.)?([\w.]+?)(?:[,}])')
PLATFORM = re.compile(r'^\{OnPlatform\s+(.*)\}$')


def gesture(text):
    """{OnPlatform Default=Ctrl+N, macOS=Cmd+N} -> {'default': 'Ctrl+N', 'macOS': 'Cmd+N'}; 'F5' -> {'default': 'F5'}."""
    if not text:
        return None
    m = PLATFORM.match(text.strip())
    if not m:
        return {'default': text.strip()}
    out = {}
    for part in m.group(1).split(','):
        k, _, v = part.strip().partition('=')
        out['default' if k == 'Default' else k] = v.strip()
    return out


def key_of(text):
    m = STR.match((text or '').strip())
    return m.group(1) if m else None


def command_of(el):
    c = el.get('Command')
    if not c:
        return None
    m = BIND.search(c)
    return m.group(1) if m else c


def strip_code(line):
    """A C# line without its // comment, strings and char literals, so the braces left are the code's."""
    line = re.sub(r'@"(?:""|[^"])*"', '""', line)
    line = re.sub(r'"(?:\\.|[^"\\])*"', '""', line)
    line = re.sub(r"'(?:\\.|[^'\\])'", "''", line)
    i = line.find('//')
    return line if i < 0 else line[:i]


def command_name(method):
    if method.startswith('On') and len(method) > 2 and method[2].isupper():
        method = method[2:]
    if method.endswith('Async'):
        method = method[:-5]
    return method + 'Command'


METHOD = re.compile(r'^\s*(?:(?:public|private|protected|internal|static|async|partial|virtual|override)\s+)*'
                    r'[\w<>\[\],.?\s]+?\s(\w+)\s*(?:<[^>]*>)?\s*\(')
HAND = re.compile(r'^\s*public\s+(?:I?Async)?I?RelayCommand(?:<[^>]*>)?\??\s+(\w+Command)\s*\{')
CLASS = re.compile(r'\b(?:class|record|struct)\s+(\w+)')


def commands(app):
    """[RelayCommand] methods and hand-made command properties, with the class that holds each (brace-tracked)."""
    out = []
    for d, dirs, names in os.walk(app):
        dirs[:] = sorted(x for x in dirs if x not in ('obj', 'bin'))
        for n in sorted(names):
            if not n.endswith('.cs') or n.endswith(('.g.cs', '.Designer.cs')):
                continue
            path = os.path.join(d, n)
            rel = os.path.relpath(path, app).replace(os.sep, '/')
            stack, depth, pending, attr = [], 0, None, False
            with open(path, encoding='utf-8-sig') as f:
                for raw in f:
                    line = strip_code(raw)
                    m = CLASS.search(line)
                    if m and not line.lstrip().startswith(('[', 'new ')) and ' new ' not in line:
                        pending = m.group(1)
                    if '[RelayCommand' in line:
                        attr = True
                        rest = line[line.index('[RelayCommand'):]
                        close = rest.find(']')
                        line_after = rest[close + 1:] if close >= 0 else ''
                        if line_after.strip():
                            mm = METHOD.match(line_after)
                            if mm and stack:
                                out.append((stack[-1][0], command_name(mm.group(1)), rel, 'attribute'))
                                attr = False
                    elif attr and line.strip() and not line.strip().startswith('['):
                        mm = METHOD.match(line)
                        if mm and stack:
                            out.append((stack[-1][0], command_name(mm.group(1)), rel, 'attribute'))
                        attr = False
                    h = HAND.match(line)
                    if h and stack and rel.startswith('ViewModels/'):
                        out.append((stack[-1][0], h.group(1), rel, 'hand'))
                    for ch in line:
                        if ch == '{':
                            depth += 1
                            if pending:
                                stack.append((pending, depth))
                                pending = None
                        elif ch == '}':
                            if stack and stack[-1][1] == depth:
                                stack.pop()
                            depth -= 1
                    if pending and line.rstrip().endswith(';'):
                        pending = None  # a record without a body
    return out


# ViewModels/MenuModel.cs: the main window's menu bar, toolbar and tab menu as C# object initializers of
# literals: new("Key") { Field = value, Items = [ ... ] }, Sep, new { Kind = MenuKind.Separator, ... }
TOKEN = re.compile(r'\s+|//[^\n]*|"(?:\\.|[^"\\])*"|[A-Za-z_][\w.]*|[\[\](){},=;]|\S')


def tokens(text):
    for m in TOKEN.finditer(text):
        t = m.group(0)
        if not t.isspace() and not t.startswith('//'):
            yield t


class ModelParser:
    """The three lists of MenuModel.cs, each entry a dict of its set fields (strings unquoted, identifiers as written,
    'Items' a list); a separator is {'Kind': 'MenuKind.Separator', ...}."""

    def __init__(self, text):
        self.t = list(tokens(text))
        self.i = 0

    def peek(self):
        return self.t[self.i] if self.i < len(self.t) else None

    def take(self, want=None):
        t = self.peek()
        if want is not None and t != want:
            raise SystemExit(f'parity-manifest: MenuModel.cs: {want!r} expected, {t!r} found (token {self.i})')
        self.i += 1
        return t

    def lists(self):
        out = {}
        while self.i < len(self.t):
            if self.t[self.i] == 'IReadOnlyList' and self.t[self.i + 1:self.i + 4] == ['<', 'MenuEntry', '>']:
                name = self.t[self.i + 4]
                self.i += 5
                if self.peek() == '=':
                    self.take('=')
                    out[name] = self.list()
                    continue
            self.i += 1
        return out

    def list(self):
        self.take('[')
        items = []
        while self.peek() != ']':
            items.append(self.entry())
            if self.peek() == ',':
                self.take(',')
        self.take(']')
        return items

    def entry(self):
        if self.peek() == 'Sep':
            self.take()
            return {'Kind': 'MenuKind.Separator'}
        self.take('new')
        self.take('(')
        e = {}
        if self.peek() != ')':
            e['Key'] = self.value()
        self.take(')')
        if self.peek() == '{':
            self.take('{')
            while self.peek() != '}':
                field = self.take()
                self.take('=')
                e[field] = self.list() if self.peek() == '[' else self.value()
                if self.peek() == ',':
                    self.take(',')
            self.take('}')
        return e

    def value(self):
        t = self.take()
        if t.startswith('"'):
            return json.loads(t)
        if t in ('true', 'false'):
            return t == 'true'
        if re.match(r'^[A-Za-z_][\w.]*$', t):
            return {'ident': t}
        raise SystemExit(f'parity-manifest: MenuModel.cs: a literal expected, {t!r} found')


def model(app):
    with open(os.path.join(app, 'ViewModels', 'MenuModel.cs'), encoding='utf-8-sig') as f:
        lists = ModelParser(f.read()).lists()
    lists.setdefault('KeysOnly', [])
    for name in ('Main', 'Toolbar', 'Tab'):
        if name not in lists:
            raise SystemExit(f'parity-manifest: MenuModel.cs has no {name} list')
    return lists


def is_sep(e):
    return e.get('Kind') == {'ident': 'MenuKind.Separator'} or e.get('Kind') == 'MenuKind.Separator'


def kind(e):
    k = e.get('Kind')
    return k['ident'].split('.')[-1] if isinstance(k, dict) else ('Separator' if k else 'Item')


def model_gesture(e):
    """As the .axaml wrote it: an OnPlatform pair for a Ctrl+ gesture or one with its own macOS gesture."""
    g = e.get('Gesture')
    if not g:
        return None
    if e.get('Mac'):
        return {'default': g, 'macOS': e['Mac']}
    if g.startswith('Ctrl+'):
        return {'default': g, 'macOS': 'Cmd+' + g[5:]}
    return {'default': g}


def parameter(e):
    """The parameter in the text the .axaml had: {Binding Path}, {x:Static vm:Class.Member} or a literal."""
    if e.get('ParameterPath'):
        return '{Binding}' if e['ParameterPath'] == '.' else '{Binding ' + e['ParameterPath'] + '}'
    v = e.get('Parameter')
    if isinstance(v, dict):
        return '{x:Static vm:' + v['ident'] + '}'
    return v


def flatten(items):
    for e in items:
        yield e
        yield from flatten(e.get('Items', []))


def main_window(app):
    lists = model(app)
    entries = []

    for e in list(flatten(lists['Main'])) + lists['KeysOnly']:
        if e.get('Binds'):
            entries.append({'id': 'key:' + e['Gesture'], 'kind': 'key', 'gesture': model_gesture(e), 'command': e.get('Command'),
                            'parameter': '{Binding ' + e['ParameterPath'] + '}' if e.get('ParameterPath') else None})
            if e.get('DesktopOnly'):
                entries[-1]['desktopOnly'] = True

    def walk(items, path):
        for at, child in enumerate(c for c in items if not is_sep(c)):
            k = child.get('Key') or child.get('Name')
            p = path + [k]
            e = {'id': 'menu:' + '/'.join(p), 'kind': 'menu', 'key': k, 'path': p, 'at': at}
            for field, out in (('Name', 'name'), ('Command', 'command'), ('Click', 'click')):
                if child.get(field):
                    e[out] = child[field]
            if parameter(child) is not None:
                e['parameter'] = parameter(child)
            if model_gesture(child):
                e['gesture'] = model_gesture(child)
            if child.get('List'):
                e['items'] = '{Binding ' + child['List'] + '}'
            if child.get('Toggle'):
                e['toggle'] = child['Toggle']['ident'].split('.')[-1]
            if child.get('DesktopOnly'):
                e['desktopOnly'] = True
            entries.append(e)
            walk(child.get('Items', []), p)

    walk(lists['Main'], [])

    for at, child in enumerate(c for c in lists['Toolbar'] if not is_sep(c)):
        if kind(child) == 'PluginButtons':
            e = {'id': 'toolbar:PluginButtons', 'kind': 'toolbar', 'key': None, 'items': '{Binding ' + child['List'] + '}', 'at': at}
        else:
            k, name = child.get('Key'), child.get('Name')
            e = {'id': 'toolbar:' + (k or name), 'kind': 'toolbar', 'key': k, 'at': at}
            for field, out in (('Name', 'name'), ('Command', 'command'), ('Click', 'click')):
                if child.get(field):
                    e[out] = child[field]
            if model_gesture(child):
                e['gesture'] = model_gesture(child)
            if child.get('TipPath'):
                e['tipPath'] = child['TipPath']
            if kind(child) == 'ModelPanel':   # A button that opens the Model panel (the two models, Kolbe's options)
                e['panel'] = True
        if child.get('DesktopOnly'):
            e['desktopOnly'] = True
        entries.append(e)

    for at, mi in enumerate(c for c in lists['Tab'] if not is_sep(c)):
        entries.append({'id': 'tab:' + mi['Key'], 'kind': 'tab', 'key': mi['Key'], 'command': mi.get('Command'), 'at': at})

    # the tab's close button stays in MainWindow.axaml
    root = ET.parse(os.path.join(app, 'Views', 'MainWindow.axaml')).getroot()
    tabs = next(t for t in root.iter('{https://github.com/avaloniaui}TabControl') if t.get(X + 'Name') == 'Tabs')
    for b in tabs.iter('{https://github.com/avaloniaui}Button'):
        k = key_of(b.get('ToolTip.Tip'))
        entries.append({'id': 'tab:button/' + k, 'kind': 'tab', 'key': k, 'command': command_of(b)})
    return entries


def strings(app):
    root = ET.parse(os.path.join(app, 'Strings.resx')).getroot()
    keys = sorted(d.get('name') for d in root.iter('data') if re.match(r'^(Cmd|Menu)_', d.get('name') or ''))
    return [{'id': 'string:' + k, 'kind': 'string', 'key': k} for k in keys]


WINDOW_CLASS = re.compile(r'\bclass\s+(\w+)\s*:\s*Window\b')


def windows(app):
    out, seen = [], set()
    for d, dirs, names in os.walk(app):
        dirs[:] = sorted(x for x in dirs if x not in ('obj', 'bin'))
        for n in sorted(names):
            rel = os.path.relpath(os.path.join(d, n), app).replace(os.sep, '/')
            if n.endswith('Window.axaml'):
                name = n[:-len('.axaml')]
                seen.add(name)
                out.append({'id': 'window:' + name, 'kind': 'window', 'file': rel, 'axaml': True})
    for d, dirs, names in os.walk(app):
        dirs[:] = sorted(x for x in dirs if x not in ('obj', 'bin'))
        for n in sorted(names):
            if n.endswith('.cs') and not n.endswith('.axaml.cs'):
                with open(os.path.join(d, n), encoding='utf-8-sig') as f:
                    for m in WINDOW_CLASS.finditer(f.read()):
                        if m.group(1) not in seen:
                            seen.add(m.group(1))
                            rel = os.path.relpath(os.path.join(d, n), app).replace(os.sep, '/')
                            out.append({'id': 'window:' + m.group(1), 'kind': 'window', 'file': rel, 'axaml': False})
    return out


def manifest(root):
    app = os.path.join(root, 'src', 'Grt.App')
    entries = []
    seen = set()
    for cls, name, rel, made in commands(app):
        e = {'id': f'command:{cls}.{name}', 'kind': 'command', 'class': cls, 'command': name, 'file': rel, 'made': made}
        if e['id'] not in seen:
            seen.add(e['id'])
            entries.append(e)
    entries += main_window(app) + strings(app) + windows(app)
    ids = [e['id'] for e in entries]
    dupes = sorted({i for i in ids if ids.count(i) > 1})
    if dupes:
        raise SystemExit('parity-manifest: duplicate ids: ' + ', '.join(dupes))
    return {'schema': SCHEMA, 'entries': sorted(entries, key=lambda e: e['id'])}


def main(argv):
    args, out = [], None
    it = iter(argv)
    for a in it:
        if a in ('-o', '--out'):
            out = next(it)
        elif a in ('-h', '--help'):
            print(__doc__)
            return 0
        else:
            args.append(a)
    root = args[0] if args else os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    if not os.path.isfile(os.path.join(root, 'src', 'Grt.App', 'Views', 'MainWindow.axaml')):
        print(f'parity-manifest: {root} is not a GMP tree (no src/Grt.App/Views/MainWindow.axaml)', file=sys.stderr)
        return 2
    text = json.dumps(manifest(root), indent=1, ensure_ascii=False, sort_keys=True) + '\n'
    if out:
        os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
        with open(out, 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
    else:
        sys.stdout.write(text)
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
