"""Generates the AssetHawk icon: src/AssetHawk/Assets/assethawk.ico + .png and assets/assethawk-256.png.
Run: python tools/make_icon.py   (needs Pillow)

A deep teal tile holding a white laptop. An amber asset tag with a little barcode hangs off the laptop's corner
(AssetHawk keeps track of who has which device).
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


def sc(box, k):
    return [v * k for v in box]


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))


def shadow(m, color, blur, offset):
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sh.paste(color, (0, 0), m)
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(blur)), offset)


# Tile
tile = [96, 96, 928, 928]
tile_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(tile, k), radius=196 * k, fill=255))
shadow(mask_of(lambda d, k: d.rounded_rectangle(sc([110, 130, 914, 934], k), radius=190 * k, fill=255), 1), (6, 30, 36, 130), 34, (0, 0))
img.paste(grad(tile, (30, 170, 182, 255), (10, 48, 60, 255)), (0, 0), tile_mask)
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(hl).ellipse([60, -260, 964, 360], fill=(255, 255, 255, 46))
hl = hl.filter(ImageFilter.GaussianBlur(40))
img.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (S, S), 0), tile_mask))

# Laptop lid (screen) and base
lid = [250, 270, 774, 620]
lid_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(lid, k), radius=40 * k, fill=255))
shadow(lid_mask, (4, 26, 32, 150), 24, (0, 16))
img.paste(grad(lid, (255, 255, 255, 255), (222, 238, 241, 255), vertical=1.0), (0, 0), lid_mask)
screen = [286, 304, 738, 588]
screen_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(screen, k), radius=18 * k, fill=255))
img.paste(grad(screen, (22, 110, 124, 255), (12, 56, 68, 255), vertical=0.8), (0, 0), screen_mask)
# A few "list rows" on the screen
rows = mask_of(lambda d, k: [d.rounded_rectangle(sc(b, k), radius=12 * k, fill=255) for b in
                             ([330, 350, 560, 376], [330, 410, 640, 436], [330, 470, 520, 496], [330, 530, 600, 556])])
img.paste((140, 214, 222, 255), (0, 0), rows)

base = [190, 628, 834, 690]
base_mask = mask_of(lambda d, k: d.rounded_rectangle(sc(base, k), radius=30 * k, fill=255))
shadow(base_mask, (4, 26, 32, 140), 18, (0, 12))
img.paste(grad(base, (240, 248, 250, 255), (196, 220, 226, 255), vertical=1.0), (0, 0), base_mask)
notch = mask_of(lambda d, k: d.rounded_rectangle(sc([452, 628, 572, 648], k), radius=10 * k, fill=255))
img.paste((160, 190, 198, 255), (0, 0), notch)

# Amber asset tag (rotated) with a barcode, hanging off the lower right
tag = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tm = mask_of(lambda d, k: d.rounded_rectangle(sc([560, 600, 860, 790], k), radius=34 * k, fill=255))
tag.paste((246, 184, 64, 255), (0, 0), tm)
hole = mask_of(lambda d, k: d.ellipse(sc([588, 676, 624, 712], k), fill=255))
tag.paste((0, 0, 0, 0), (0, 0), hole)
bars = [(646, 10), (664, 6), (678, 14), (700, 6), (714, 10), (732, 6), (746, 14), (768, 8), (784, 6), (798, 12), (818, 6)]
bm = mask_of(lambda d, k: [d.rectangle(sc([x, 640, x + w, 750], k), fill=255) for x, w in bars])
tag.paste((70, 44, 6, 255), (0, 0), bm)
tag = tag.rotate(-14, resample=Image.BICUBIC, center=(710, 695))
tshadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tshadow.paste((4, 26, 32, 160), (0, 0), tag.split()[3])
img.alpha_composite(tshadow.filter(ImageFilter.GaussianBlur(16)), (0, 12))
img.alpha_composite(tag)

out_dir = os.path.join(root, "src", "AssetHawk", "Assets")
os.makedirs(out_dir, exist_ok=True)
os.makedirs(os.path.join(root, "assets"), exist_ok=True)
small = img.resize((256, 256), Image.LANCZOS)
small.save(os.path.join(out_dir, "assethawk.png"))
small.save(os.path.join(root, "assets", "assethawk-256.png"))
img.save(os.path.join(out_dir, "assethawk.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("icon written")
