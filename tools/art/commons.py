"""Пошук референсів на Wikimedia Commons і аркуш мініатюр для швидкого перегляду.

Потрібен Pillow (pip install --user pillow); запуск з -E -P, щоб бачити user site-packages:
python -E -P tools/art/commons.py search "<запит>" [кількість]   -> build/refs/<slug>/sheet.jpg
python -E -P tools/art/commons.py category "<Category name>" [кількість]
python -E -P tools/art/commons.py files "<File title>|<File title>..."   (перевірка, що файли існують)
Друкує: номер, назва файлу, сторінка файлу, ліцензія, розмір.
"""
import io
import json
import re
import sys
import urllib.parse
import urllib.request
from pathlib import Path

from PIL import Image, ImageDraw

API = "https://commons.wikimedia.org/w/api.php"
UA = {"User-Agent": "kingdom_of_cossacks-refs/1.0 (game art references; Bohdan Khmelnytsky)"}
OUT = Path(__file__).resolve().parents[2] / "build" / "refs"
THUMB = 260


def get(params):
    url = API + "?" + urllib.parse.urlencode({**params, "format": "json"})
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
        return json.load(r)


def fetch(kind, query, limit):
    common = {"action": "query", "prop": "imageinfo", "iiprop": "url|extmetadata|size",
              "iiurlwidth": THUMB, "iiextmetadatafilter": "LicenseShortName"}
    if kind == "files":
        titles = [t if t.startswith("File:") else "File:" + t for t in query.split("|")]
        data = get({**common, "titles": "|".join(titles)})
        order = {t.replace("_", " "): i for i, t in enumerate(titles)}
        pages = list(data.get("query", {}).get("pages", {}).values())
        for p in pages:
            if "missing" in p:
                print("MISSING", p["title"])
        return sorted([p for p in pages if p.get("imageinfo")], key=lambda p: order.get(p["title"], 99))
    if kind == "search":
        data = get({**common, "generator": "search", "gsrsearch": query, "gsrnamespace": 6, "gsrlimit": limit})
    else:
        data = get({**common, "generator": "categorymembers", "gcmtitle": "Category:" + query,
                    "gcmtype": "file", "gcmlimit": limit})
    pages = sorted(data.get("query", {}).get("pages", {}).values(), key=lambda p: p.get("index", 0))
    return [p for p in pages if p.get("imageinfo")]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    kind, query = sys.argv[1], sys.argv[2]
    limit = int(sys.argv[3]) if len(sys.argv) > 3 else 12
    pages = fetch(kind, query, limit)
    slug = re.sub(r"[^\w]+", "_", query)[:40]
    folder = OUT / slug
    folder.mkdir(parents=True, exist_ok=True)
    cols = 4
    rows = max(1, (len(pages) + cols - 1) // cols)
    sheet = Image.new("RGB", (cols * THUMB, rows * (THUMB + 4)), "white")
    draw = ImageDraw.Draw(sheet)
    for i, p in enumerate(pages):
        info = p["imageinfo"][0]
        lic = info.get("extmetadata", {}).get("LicenseShortName", {}).get("value", "?")
        print(f"{i}\t{p['title']}\t{info['descriptionurl']}\t{lic}\t{info.get('width')}x{info.get('height')}")
        try:
            req = urllib.request.Request(info["thumburl"], headers=UA)
            with urllib.request.urlopen(req, timeout=30) as r:
                img = Image.open(io.BytesIO(r.read())).convert("RGB")
            img.thumbnail((THUMB, THUMB))
            x, y = (i % cols) * THUMB, (i // cols) * (THUMB + 4)
            sheet.paste(img, (x, y))
            draw.rectangle([x, y, x + 26, y + 20], fill="black")
            draw.text((x + 4, y + 4), str(i), fill="yellow")
        except Exception as e:  # noqa: BLE001
            print(f"  ! {e}")
    path = folder / "sheet.jpg"
    sheet.save(path, quality=80)
    print("SHEET", path)


if __name__ == "__main__":
    main()
