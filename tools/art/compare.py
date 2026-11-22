"""Пари «згенерована картинка | референс з Commons» в аркуші по кілька рядів — звірка генерацій.

python -E -P tools/art/compare.py build/refs/cmp <шлях.png>=<File title> ...   -> build/refs/cmp_0.jpg, ...
"""
import io
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

from PIL import Image, ImageDraw

UA = {"User-Agent": "kingdom_of_cossacks-refs/1.0 (game art references; Bohdan Khmelnytsky)"}
SIZE = 360
PER_SHEET = 5


def thumb(title):
    for attempt in range(5):
        try:
            return _thumb(title)
        except urllib.error.HTTPError as e:
            if e.code != 429:
                raise
            time.sleep(10 * (attempt + 1))
    return _thumb(title)


def _thumb(title):
    time.sleep(1.5)
    q ={"action": "query", "prop": "imageinfo", "iiprop": "url", "iiurlwidth": SIZE * 2,
         "titles": "File:" + title, "format": "json"}
    url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode(q)
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
        page = next(iter(json.load(r)["query"]["pages"].values()))
    src = page["imageinfo"][0]["thumburl"]
    with urllib.request.urlopen(urllib.request.Request(src, headers=UA), timeout=30) as r:
        return Image.open(io.BytesIO(r.read())).convert("RGB")


def fit(img):
    img = img.copy()
    img.thumbnail((SIZE, SIZE))
    tile = Image.new("RGB", (SIZE, SIZE), "white")
    tile.paste(img, ((SIZE - img.width) // 2, (SIZE - img.height) // 2))
    return tile


def main():
    out = Path(sys.argv[1])
    out.parent.mkdir(parents=True, exist_ok=True)
    pairs = [a.split("=", 1) for a in sys.argv[2:]]
    for start in range(0, len(pairs), PER_SHEET):
        chunk = pairs[start:start + PER_SHEET]
        sheet = Image.new("RGB", (SIZE * 2 + 10, len(chunk) * (SIZE + 24)), "white")
        draw = ImageDraw.Draw(sheet)
        for i, (png, title) in enumerate(chunk):
            y = i * (SIZE + 24)
            draw.text((4, y + 4), Path(png).stem, fill="black")
            sheet.paste(fit(Image.open(png).convert("RGB")), (0, y + 20))
            sheet.paste(fit(thumb(title)), (SIZE + 10, y + 20))
        path = out.with_name(f"{out.name}_{start // PER_SHEET}.jpg")
        sheet.save(path, quality=82)
        print(path)


if __name__ == "__main__":
    main()
