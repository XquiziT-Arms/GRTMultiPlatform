#!/usr/bin/env python3
"""Splits the English texts into chunks for translating agents and merges their output back.

python3 -I tools/translate/chunks.py split <english.json> <n> <dir>
    dir/chunk-1.json .. chunk-n.json, {id: English}, about the same size, a group's texts kept together
python3 -I tools/translate/chunks.py merge <english.json> <dir> <code> <out.json>
    dir/chunk-*.out.json ({id: {code: text}}) → out.json {id: text} for one code; every id must be there
"""
import glob, itertools, json, os, sys


def split(english, n, folder):
    src = json.load(open(english, encoding="utf-8"))
    groups = [list(g) for _, g in itertools.groupby(sorted(src), key=lambda i: i.split(".")[0])]
    target = sum(len(v) for v in src.values()) / n
    chunks, size = [[]], 0
    for members in groups:
        if size >= target and len(chunks) < n:
            chunks.append([])
            size = 0
        chunks[-1] += members
        size += sum(len(src[i]) for i in members)
    os.makedirs(folder, exist_ok=True)
    for k, ids in enumerate(chunks, 1):
        path = os.path.join(folder, f"chunk-{k}.json")
        json.dump({i: src[i] for i in ids}, open(path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
        print(f"{path}: {len(ids)} texts, {sum(len(src[i]) for i in ids)} chars")


def merge(english, folder, code, out):
    src = json.load(open(english, encoding="utf-8"))
    texts = {}
    for path in sorted(glob.glob(os.path.join(folder, "chunk-*.out.json"))):
        for i, o in json.load(open(path, encoding="utf-8")).items():
            if i in texts:
                sys.exit(f"{i} is in two chunks")
            texts[i] = o[code]
    missing, extra = sorted(set(src) - set(texts)), sorted(set(texts) - set(src))
    if missing or extra:
        sys.exit(f"missing {missing[:5]} ({len(missing)}), not English ids {extra[:5]} ({len(extra)})")
    json.dump(texts, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1, sort_keys=True)
    print(f"{code}: {len(texts)} texts → {out}")


if len(sys.argv) == 5 and sys.argv[1] == "split":
    split(sys.argv[2], int(sys.argv[3]), sys.argv[4])
elif len(sys.argv) == 6 and sys.argv[1] == "merge":
    merge(*sys.argv[2:])
else:
    sys.exit(__doc__)
