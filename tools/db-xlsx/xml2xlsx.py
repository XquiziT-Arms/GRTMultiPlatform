"""Gordon's Reloading Tool database XML (one table, e.g. projectile.xml) -> Excel sheet for hand editing.

Usage: python -I xml2xlsx.py <table.xml> <out.xlsx>
Every value is written as text, so nothing changes on the way back (xlsx2xml.py). Three helper columns at the
right (ignored on the way back) mark possible duplicates: same maker, name, caliber and weight (projectiles) or
same maker and name (other tables), and whether all their data (not id, dates or who) is the same too, and which fields differ within the group.
"""
import sys, collections, xml.etree.ElementTree as ET
from openpyxl import Workbook
from openpyxl.styles import Font, PatternFill
from openpyxl.utils import get_column_letter

src, out = sys.argv[1], sys.argv[2]
root = ET.parse(src).getroot()
rows = list(root)
names = [v.get('name') for v in rows[0]]
table = rows[0].tag
data = [[v.get('value') for v in e] for e in rows]
for e in rows:
    if [v.get('name') for v in e] != names: sys.exit('entries do not all have the same fields')

KEY = [n for n in ('mname', 'pname', 'caliber', 'gmass') if n in names] if table == 'projectilefile' else \
      [n for n in ('mname', 'pname') if n in names]
SKIP = {'id', 'cdate', 'cby', 'mdate', 'mby'}
ki = [names.index(n) for n in KEY]
di = [i for i, n in enumerate(names) if n not in SKIP]
norm = lambda s: ' '.join(s.lower().split())
groups = collections.defaultdict(list)
for r, row in enumerate(data): groups[tuple(norm(row[i]) for i in ki)].append(r)
dupno, same, differ = {}, {}, {}
n = 0
for key, members in sorted(groups.items()):
    if len(members) < 2: continue
    n += 1
    datasets = collections.Counter(tuple(norm(data[r][i]) for i in di) for r in members)
    diff = ', '.join(names[i] for i in di if len({norm(data[r][i]) for r in members}) > 1)
    for r in members:
        differ[r] = diff
        dupno[r] = n
        same[r] = 'yes' if datasets[tuple(norm(data[r][i]) for i in di)] > 1 else 'no'

wb = Workbook(); ws = wb.active; ws.title = table
helper = ['Duplicate group (helper, ignored)', 'All data same (helper, ignored)', 'Fields that differ in group (helper, ignored)']
ws.append(names + helper)
for r, row in enumerate(data):
    ws.append(row + [str(dupno[r]) if r in dupno else '', same.get(r, ''), differ.get(r, '')])
bold = Font(bold=True); grey = PatternFill('solid', fgColor='DDDDDD'); yellow = PatternFill('solid', fgColor='FFF2CC')
for c in ws[1]: c.font = bold; c.fill = grey
for c in ws[1][len(names):]: c.fill = yellow
for col in ws.iter_cols(min_row=2):
    for c in col: c.number_format = '@'
for i, h in enumerate(names + helper, 1):
    w = max([len(h)] + [len(str(ws.cell(row=r, column=i).value or '')) for r in range(2, min(ws.max_row, 400) + 1)])
    ws.column_dimensions[get_column_letter(i)].width = min(max(w + 2, 8), 40)
ws.freeze_panes = 'C2'
ws.auto_filter.ref = ws.dimensions
wb.save(out)
print(f'{len(data)} entries, {len(names)} fields, {n} possible duplicate groups ({len(dupno)} entries, '
      f'{sum(1 for v in same.values() if v == "yes")} with all data the same)')
