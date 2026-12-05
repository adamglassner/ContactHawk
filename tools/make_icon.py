"""Generates the ContactHawk icon: src/ContactHawk.Desktop/Assets/contacthawk.ico + .png and assets/contacthawk-256.png.
Run: python tools/make_icon.py   (needs Pillow)

An indigo tile holding a white contact card. The card has a coral avatar circle with a person in it, two lines of
"details" beside it, and three small link dots along the bottom (ContactHawk links up with the other Hawk apps).
"""
from PIL import Image, ImageDraw, ImageFilter
import os

S = 1024
BIG = 4
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.dirname(here)


def lerp(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def grad(box, c0, c1, vertical=0.65):
    x0, y0, x1, y1 = box
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    px = g.load()
    for y in range(max(0, int(y0)), min(S, int(y1))):
        for x in range(max(0, int(x0)), min(S, int(x1))):
            t = (x - x0) / (x1 - x0) * (1 - vertical) + (y - y0) / (y1 - y0) * vertical
            px[x, y] = lerp(c0, c1, t)
    return g


def mask_of(draw_fn, scale=BIG):
    m = Image.new("L", (S * scale, S * scale), 0)
    draw_fn(ImageDraw.Draw(m), scale)
    return m.resize((S, S), Image.LANCZOS) if scale > 1 else m


def shadow(m, color, blur, offset):
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sh.paste(color, (0, 0), m)
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(blur)), offset)


def sc(box, k):
    return [v * k for v in box]


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

# Tile
tile = [96, 96, 928, 928]
tile_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(tile, k), radius=196 * k, fill=255))
shadow(mask_of(lambda d, k: d.rounded_rectangle(sc([110, 130, 914, 934], k), radius=190 * k, fill=255), 1), (20, 14, 70, 130), 34, (0, 0))
img.paste(grad(tile, (124, 104, 255, 255), (36, 28, 112, 255)), (0, 0), tile_mask)
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(hl).ellipse([60, -260, 964, 360], fill=(255, 255, 255, 46))
hl = hl.filter(ImageFilter.GaussianBlur(40))
img.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (S, S), 0), tile_mask))

# A second card peeking out behind (the "address book" stack)
back = [250, 238, 806, 690]
back_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(back, k), radius=64 * k, fill=255))
img.paste((176, 164, 255, 255), (0, 0), back_mask)

# Contact card
card = [196, 300, 828, 790]
card_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(card, k), radius=72 * k, fill=255))
shadow(card_mask, (16, 10, 60, 150), 26, (0, 18))
img.paste(grad(card, (255, 255, 255, 255), (230, 228, 250, 255), vertical=1.0), (0, 0), card_mask)

# Coral avatar with a person
acx, acy, ar = 362, 500, 108
avatar = mask_of(lambda d, k: d.ellipse(sc([acx - ar, acy - ar, acx + ar, acy + ar], k), fill=255))
img.paste(grad([acx - ar, acy - ar, acx + ar, acy + ar], (255, 168, 128, 255), (238, 92, 72, 255), vertical=0.9), (0, 0), avatar)


def person(d, k):
    d.ellipse(sc([acx - 38, acy - 70, acx + 38, acy + 6], k), fill=255)
    d.pieslice(sc([acx - 74, acy + 14, acx + 74, acy + 150], k), 180, 360, fill=255)


person_mask = Image.composite(mask_of(person), Image.new("L", (S, S), 0), avatar)
img.paste((255, 255, 255, 255), (0, 0), person_mask)

# Detail lines
lines = mask_of(lambda d, k: [d.rounded_rectangle(sc(b, k), radius=18 * k, fill=255) for b in
                              ([506, 432, 742, 468], [506, 500, 690, 532], [506, 562, 718, 594])])
img.paste((74, 62, 170, 255), (0, 0), lines)

# Link dots along the bottom of the card
dots = mask_of(lambda d, k: [d.ellipse(sc([x - 22, 690, x + 22, 734], k), fill=255) for x in (402, 512, 622)] +
               [d.rounded_rectangle(sc([402, 704, 622, 720], k), radius=8 * k, fill=255)])
img.paste((246, 190, 80, 255), (0, 0), dots)

out_dir = os.path.join(root, "src", "ContactHawk.Desktop", "Assets")
os.makedirs(out_dir, exist_ok=True)
os.makedirs(os.path.join(root, "assets"), exist_ok=True)
small = img.resize((256, 256), Image.LANCZOS)
small.save(os.path.join(out_dir, "contacthawk.png"))
small.save(os.path.join(root, "assets", "contacthawk-256.png"))
img.save(os.path.join(out_dir, "contacthawk.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("icon written")
