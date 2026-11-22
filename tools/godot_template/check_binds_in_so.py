"""Check GodotSharp method binds against a libgodot_android.so.

binds.tsv rows: <C# type> <native class> <method> <hash>   or   CTOR <C# type> <native class>
gone_classes.json: native classes NOT registered in the custom build (dropped modules + build profile).
For every bind of a class that stays registered, the method-name literal must be present in the
custom .so (it is a D_METHOD("name") string). Names present in the official .so but missing in the
custom one are reported.

Usage: python check_binds_in_so.py binds.tsv gone_classes.json official.so custom.so [cs_class_closure.json]
"""
import json
import sys

binds_path, gone_path, off_path, cus_path = sys.argv[1:5]
closure = set(json.load(open(sys.argv[5]))) if len(sys.argv) > 5 else None
gone = json.load(open(gone_path))
off = open(off_path, "rb").read()
cus = open(cus_path, "rb").read()


def has(blob, name):
    return (name.encode() + b"\0") in blob


rows = [l.rstrip("\n").split("\t") for l in open(binds_path, encoding="utf-8") if l.strip()]
binds = [r for r in rows if r[0] != "CTOR"]
ctors = [r for r in rows if r[0] == "CTOR"]
kept = [r for r in binds if r[1] not in gone]
print(f"binds total {len(binds)}, in classes kept registered {len(kept)}, in removed classes {len(binds) - len(kept)}")

missing_custom = sorted({(r[1], r[2]) for r in kept if not has(cus, r[2])})
missing_both = [m for m in missing_custom if not has(off, m[1])]
regress = [m for m in missing_custom if has(off, m[1])]
print(f"method names missing in custom .so: {len(missing_custom)} (also missing in official: {len(missing_both)})")
print("REGRESSIONS (present in official, missing in custom, class still registered):")
for m in regress:
    print("   ", m)
if missing_both:
    print("missing in both (not template binds, e.g. editor/debug-only):", missing_both[:20])

ck = [r for r in ctors if r[2] not in gone]
miss_ctor = [r[2] for r in ck if not has(cus, r[2])]
print(f"constructors of kept classes: {len(ck)}, class-name literal missing in custom: {miss_ctor[:20]}")

if closure is not None:
    gb = [r for r in kept if r[1] in closure]
    miss = sorted({(r[1], r[2]) for r in gb if not has(cus, r[2])})
    print(f"binds of the game's classes + ancestors: {len(gb)}; missing in custom: {miss}")
