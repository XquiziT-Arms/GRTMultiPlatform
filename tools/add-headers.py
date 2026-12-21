"""Adds our copyright header to every .cs and .axaml file under src/ and tests/ that lacks it.

Run from anywhere:  python3 -I tools/add-headers.py          (adds headers, lists the files it changed)
                    python3 -I tools/add-headers.py --check  (changes nothing; exit 1 if a file lacks the header)
Re-running is safe: a file that has the header is left as it is. Skipped: obj/, bin/, TestResults/, generated
files (*.Designer.cs, *.g.cs, *.g.i.cs) and the files in SKIP (GRT's own material, none so far; see NOTICE).
Tests: python3 -I tools/test_add_headers.py
"""
import os
import sys

NOTE = 'Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.'
ROOTS = ('src', 'tests')
SKIP_DIRS = {'obj', 'bin', 'TestResults'}
GENERATED = ('.Designer.cs', '.g.cs', '.g.i.cs')
SKIP = set()  # repo-relative paths of GRT-derived .cs/.axaml files
BOM = '﻿'


def header(path):
    return f'// {NOTE}' if path.endswith('.cs') else f'<!-- {NOTE} -->'


def wanted(rel):
    name = os.path.basename(rel)
    return (name.endswith(('.cs', '.axaml')) and not name.endswith(GENERATED)
            and rel.replace(os.sep, '/') not in SKIP)


def files(repo):
    for root in ROOTS:
        for d, dirs, names in os.walk(os.path.join(repo, root)):
            dirs[:] = sorted(x for x in dirs if x not in SKIP_DIRS)
            for n in sorted(names):
                rel = os.path.relpath(os.path.join(d, n), repo)
                if wanted(rel):
                    yield rel


def with_header(path, text):
    """The text with the header added, or None if it has it already. Keeps a BOM, the line ending and an XML
    declaration (the header goes after it)."""
    if NOTE in text:
        return None
    bom = BOM if text.startswith(BOM) else ''
    body = text[len(bom):]
    nl = '\r\n' if '\r\n' in body else '\n'
    line = header(path)
    if path.endswith('.axaml') and body.startswith('<?xml'):
        end = body.find('?>') + 2
        rest = body[end:]
        if rest.startswith(nl):
            rest = rest[len(nl):]
        return bom + body[:end] + nl + line + nl + rest
    return bom + line + nl + (nl if path.endswith('.cs') else '') + body


def run(repo, check=False):
    """Returns the repo-relative paths that lacked the header (and now have it, unless check)."""
    changed = []
    for rel in files(repo):
        full = os.path.join(repo, rel)
        with open(full, encoding='utf-8', newline='') as f:
            new = with_header(rel, f.read())
        if new is None:
            continue
        changed.append(rel)
        if not check:
            with open(full, 'w', encoding='utf-8', newline='') as f:
                f.write(new)
    return changed


def main(argv):
    check = '--check' in argv
    repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    changed = run(repo, check)
    for rel in changed:
        print(('missing: ' if check else 'added: ') + rel)
    print(f'{len(changed)} file(s) {"lack the header" if check else "changed"}')
    return 1 if check and changed else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
