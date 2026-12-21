"""Excel sheet made by xml2xlsx.py (and edited) -> Gordon's Reloading Tool database XML in the same layout.

Usage: python -I xlsx2xml.py <edited.xlsx> <original table.xml> <out.xml>
The original is read for its field list, layout and to report what changed (removed, added, changed entries by id).
Helper columns are ignored; a row with every field empty is skipped. Ids are kept as they are.
"""
import sys, datetime, xml.etree.ElementTree as ET
from openpyxl import load_workbook

xlsx, orig, out = sys.argv[1], sys.argv[2], sys.argv[3]
root = ET.parse(orig).getroot()
table = root[0].tag
names = [v.get('name') for v in root[0]]
before = {e[0].get('value'): [v.get('value') for v in e] for e in root}

def text(v):
    if v is None: return ''
    if isinstance(v, bool): return 'true' if v else 'false'
    if isinstance(v, int): return str(v)
    if isinstance(v, float): return str(int(v)) if v.is_integer() else repr(v)
    if isinstance(v, datetime.datetime): return v.date().isoformat() if v.time() == datetime.time() else v.isoformat()
    if isinstance(v, datetime.date): return v.isoformat()
    return str(v)

ws = load_workbook(xlsx, read_only=True, data_only=True).worksheets[0]
it = ws.iter_rows(values_only=True)
header = [text(h).strip() for h in next(it)]
missing = [n for n in names if n not in header]
if missing: sys.exit('sheet is missing columns: ' + ', '.join(missing))
col = [header.index(n) for n in names]
rows = []
for r in it:
    vals = [text(r[i]) if i < len(r) else '' for i in col]
    if any(v.strip() for v in vals): rows.append(vals)

esc = lambda s: s.replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;').replace('"', '&quot;')
lines = ['<?xml version="1.0" encoding="UTF-8" standalone="yes" ?>', '<GordonsReloadingTool>']
for vals in rows:
    lines.append(f'  <{table}>')
    lines += [f'    <var name="{n}" value="{esc(v)}" />' for n, v in zip(names, vals)]
    lines.append(f'  </{table}>')
lines.append('</GordonsReloadingTool>')
with open(out, 'w', encoding='utf-8', newline='') as f: f.write('\r\n'.join(lines))

ids = [v[0] for v in rows]
dups = sorted({i for i in ids if ids.count(i) > 1})
after = {v[0]: v for v in rows}
removed = [i for i in before if i not in after]
added = [i for i in after if i not in before]
changed = [(i, [n for n, a, b in zip(names, before[i], after[i]) if a != b]) for i in after if i in before and before[i] != after[i]]
print(f'{len(rows)} entries written ({len(before)} before): {len(removed)} removed, {len(added)} added, {len(changed)} changed')
if dups: print('WARNING: ids used more than once:', ', '.join(dups))
if removed: print('removed ids:', ', '.join(removed))
if added: print('added ids:', ', '.join(added))
for i, f in changed: print(f'changed id {i}:', ', '.join(f))
