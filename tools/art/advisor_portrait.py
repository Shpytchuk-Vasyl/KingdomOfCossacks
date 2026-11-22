"""Круглий портрет порадниці для гри: assets/advisor/sotnychykha*.png, 256 × 256 із золотою рамкою.

З мальованої картинки вирізає квадрат довкола обличчя, зменшує його до 256 px, обрізає колом і обводить золотим
кільцем; поза колом — прозоро. Запуск з кореня проєкту (Pillow — у user site-packages, тому -E -P):
    python -E -P tools/art/advisor_portrait.py <вихідна.jpg> <вихід.png> [--center=x,y] [--size=s]
--center — середина квадрата, --size — його сторона, обидва в частках ширини вихідної картинки. Типові значення
підібрано під __art/generated/ui/advisor_hanna.jpg; портрети настроїв — перемальовки тієї самої картинки з обличчям на
тому самому місці, тож для них підходять ті самі.
"""
import argparse
import sys
from pathlib import Path

from PIL import Image, ImageDraw

SIZE = 256
RING_COLOR = (201, 162, 74)
OUTER_RADIUS = 127.5 
INNER_RADIUS = 114.0
SUPERSAMPLE = 8
DEFAULT_CENTER = (0.5, 0.366)
DEFAULT_SIZE = 0.54


def disk(radius):
    """Покриття кола радіуса radius (px) з центром у середині кадру: 0 — поза колом, 255 — всередині."""
    big = SIZE * SUPERSAMPLE
    mask = Image.new("L", (big, big), 0)
    c, r = big / 2, radius * SUPERSAMPLE
    ImageDraw.Draw(mask).ellipse([c - r, c - r, c + r - 1, c + r - 1], fill=255)
    return mask.resize((SIZE, SIZE), Image.BOX)


def crop_square(src, center, size):
    """Квадрат довкола обличчя, зменшений Lanczos одразу до SIZE (без проміжного вирізу в повному розмірі)."""
    side = size * src.width
    cx, cy = center[0] * src.width, center[1] * src.width
    box = (cx - side / 2, cy - side / 2, cx + side / 2, cy + side / 2)
    if box[0] < 0 or box[1] < 0 or box[2] > src.width or box[3] > src.height:
        raise SystemExit(f"квадрат {tuple(round(v) for v in box)} виходить за межі картинки {src.size}")
    return src.resize((SIZE, SIZE), Image.LANCZOS, box=box)


def portrait(src, center=DEFAULT_CENTER, size=DEFAULT_SIZE):
    face = crop_square(src.convert("RGB"), center, size)
    # Колір усюди поза внутрішнім колом — золото, навіть де альфа 0: при фільтрації текстури край не темніє.
    out = Image.new("RGBA", (SIZE, SIZE), RING_COLOR + (255,))
    out.paste(face, (0, 0), disk(INNER_RADIUS))
    out.putalpha(disk(OUTER_RADIUS))
    return out


def pair(text):
    x, y = (float(v) for v in text.split(","))
    return x, y


def main():
    # Консоль Windows — cp1251, а в довідці й помилках є «×» та кирилиця.
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("source", type=Path)
    ap.add_argument("output", type=Path)
    ap.add_argument("--center", type=pair, default=DEFAULT_CENTER, help="середина квадрата, частки ширини: x,y")
    ap.add_argument("--size", type=float, default=DEFAULT_SIZE, help="сторона квадрата, частка ширини")
    args = ap.parse_args()
    with Image.open(args.source) as src:
        img = portrait(src, args.center, args.size)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    img.save(args.output, optimize=True)
    print(args.output)


if __name__ == "__main__":
    main()
