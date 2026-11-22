"""Find bind/registration sites in compiled (non-editor) Godot code that sit inside preprocessor
conditionals on macros our template config changes vs. the official template.

Usage: python audit_binds.py <godot-src> <kept modules comma-separated> <changed macros comma-separated>
"""
import os
import re
import sys

root, kept, changed = sys.argv[1], sys.argv[2].split(","), sys.argv[3].split(",")
changed_re = re.compile(r"\b(" + "|".join(re.escape(m) for m in changed) + r")\b")
bind_re = re.compile(
    r"bind_method|bind_static_method|bind_vararg_method|bind_compatibility_method|bind_integer_constant|"
    r"ADD_PROPERTY|ADD_SIGNAL|GDREGISTER_|register_class|register_abstract_class|register_virtual_class|"
    r"register_internal_class|register_runtime_class|add_singleton|GD_IS_CLASS_ENABLED|MAKE_RESOURCE_TYPE_HINT"
)

dirs = ["core", "scene", "servers", "main", "drivers", "platform/android"] + ["modules/" + m for m in kept]
skip_parts = ("/editor/", "/tests/", "\\editor\\", "\\tests\\")

hits = []
for d in dirs:
    for r, _, files in os.walk(os.path.join(root, d)):
        rr = r.replace("\\", "/") + "/"
        if any(p in rr for p in ("/editor/", "/tests/", "/doc_classes/")):
            continue
        for f in files:
            if not f.endswith((".cpp", ".h", ".inc")):
                continue
            p = os.path.join(r, f)
            stack = []  # list of condition strings
            try:
                lines = open(p, encoding="utf-8", errors="ignore").read().split("\n")
            except OSError:
                continue
            for i, line in enumerate(lines, 1):
                s = line.strip()
                m = re.match(r"#\s*(if|ifdef|ifndef|elif|else|endif)\b(.*)", s)
                if m:
                    kw, cond = m.group(1), m.group(2).strip()
                    if kw in ("if", "ifdef", "ifndef"):
                        stack.append(f"{kw} {cond}")
                    elif kw in ("elif", "else"):
                        if stack:
                            stack[-1] = stack[-1] + f" | {kw} {cond}"
                    elif kw == "endif":
                        if stack:
                            stack.pop()
                    continue
                if bind_re.search(s):
                    conds = [c for c in stack if changed_re.search(c)]
                    if conds or (changed_re.search(s)):
                        hits.append((os.path.relpath(p, root).replace("\\", "/"), i, s[:110], conds))

for h in hits:
    print(f"{h[0]}:{h[1]}: {h[2]}\n    under: {h[3]}")
print("TOTAL", len(hits))
