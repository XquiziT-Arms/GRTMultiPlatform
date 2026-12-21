#!/usr/bin/env python3
"""Checks a chunk of machine translations of GMP texts against the English.

python3 -I tools/translate/check.py chunk-N.json chunk-N.out.json [code ...]
chunk-N.json = {id: English}; chunk-N.out.json = {id: {code: text}}; codes default to es-419 es.
ERROR = would fail GMP's tests or break a text; WARN = probably wrong. Exit 1 on any ERROR."""
import json, re, sys

src = json.load(open(sys.argv[1], encoding="utf-8"))
try:
    out = json.load(open(sys.argv[2], encoding="utf-8"))
except Exception as e:
    print("ERROR output is not valid JSON:", e)
    sys.exit(1)

CODES = sys.argv[3:] or ["es-419", "es"]
errors = warns = 0
def err(i, v, m):
    global errors; errors += 1; print(f"ERROR {i} [{v}]: {m}")
def warn(i, v, m):
    global warns; warns += 1; print(f"WARN  {i} [{v}]: {m}")

PH = re.compile(r"{[^{}]*}")
MARKS = ["{", "}", ";", "|", "\n", "[", "]"]
MARKUP = ["**", "//", "__", "!!", "{{", "}}", "[[", "]]", "----", "=="]

for i in sorted(set(out) - set(src)):
    err(i, "-", "not an id of this chunk")
for i, en in src.items():
    o = out.get(i)
    if not isinstance(o, dict):
        err(i, "-", "missing"); continue
    for v in CODES:
        t = o.get(v)
        if not isinstance(t, str) or not t.strip():
            err(i, v, "missing or empty"); continue
        for m in MARKS:
            if en.count(m) != t.count(m):
                err(i, v, f"{m!r} count {t.count(m)} != English {en.count(m)}")
        if sorted(PH.findall(en)) != sorted(PH.findall(t)):
            err(i, v, f"placeholders {sorted(PH.findall(t))} != English {sorted(PH.findall(en))}")
        if en.count("&") != t.count("&"):
            warn(i, v, f"'&' count {t.count('&')} != English {en.count('&')}")
        for m in MARKUP:
            if en.count(m) != t.count(m):
                warn(i, v, f"{m!r} count {t.count(m)} != English {en.count(m)}")
        if re.search(r"\d:icn_", en) and en.count(":") != t.count(":"):
            err(i, v, f"':' count {t.count(':')} != English {en.count(':')} (structured list)")
        if (en[:1].isspace(), en[-1:].isspace()) != (t[:1].isspace(), t[-1:].isspace()):
            warn(i, v, "leading/trailing space differs from English")
        for end in ("..", "…", ":"):
            if en.rstrip().endswith(end) != t.rstrip().endswith(end):
                warn(i, v, f"ends with {end!r} differs from English")
        if t == en and len(en) > 25 and re.search(r"[a-z]{4} [a-z]{4}", en):
            warn(i, v, "same as the English")
print(f"{len(src)} ids, {errors} errors, {warns} warnings")
sys.exit(1 if errors else 0)
