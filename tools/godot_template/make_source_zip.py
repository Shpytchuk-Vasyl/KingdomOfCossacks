"""Build out/android_source.zip for kingdom_of_cossacks.

Takes the android_source.zip that `gradlew generateGodotMonoTemplates` produced from the custom
release library (only libs/release/ inside) and adds the official debug AAR from the installed
4.7.2 mono export templates (trimmed to arm64-v8a), so `--export-debug` still works
(debug = official engine, full module set).

Usage: python make_source_zip.py <generated android_source.zip> <official android_source.zip> <out zip>
<out zip> for the Android preset is build/godot_template/android_source.zip in the project
(export_presets.cfg reads it as res://build/godot_template/android_source.zip).
"""
import io
import sys
import zipfile

gen_path, official_path, out_path = sys.argv[1:4]
DEBUG_AAR = "libs/debug/godot-lib.template_debug.aar"

with zipfile.ZipFile(gen_path) as gen, zipfile.ZipFile(official_path) as off, \
        zipfile.ZipFile(out_path, "w", zipfile.ZIP_DEFLATED) as out:
    gen_names = set(gen.namelist())
    off_names = set(off.namelist())
    # Sanity: the Java/Gradle sources must match the official ones (same tag), only AARs differ.
    only_gen = sorted(n for n in gen_names - off_names if not n.endswith("/"))
    only_off = sorted(n for n in off_names - gen_names if not n.endswith("/"))
    print("only in generated:", only_gen)
    print("only in official:", only_off)
    differing = []
    for n in sorted(gen_names & off_names):
        if n.endswith("/") or n.endswith(".aar"):
            continue
        if gen.read(n) != off.read(n):
            differing.append(n)
    print("differing non-AAR files:", differing)
    for info in gen.infolist():
        out.writestr(info, gen.read(info.filename))
    if DEBUG_AAR not in gen_names:
        # Official debug AAR, trimmed to arm64-v8a (the preset exports arm64 only).
        src = zipfile.ZipFile(io.BytesIO(off.read(DEBUG_AAR)))
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as dst:
            for i in src.infolist():
                if i.filename.startswith("jni/") and not i.filename.startswith("jni/arm64-v8a/"):
                    continue
                dst.writestr(i, src.read(i.filename))
        out.writestr(off.getinfo(DEBUG_AAR), buf.getvalue())
        print("added official", DEBUG_AAR, "(arm64-v8a only)", len(buf.getvalue()), "bytes")
print("wrote", out_path)
