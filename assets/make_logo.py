"""Draws the Lumen logo: a glowing glass orb on a dark rounded tile (only Pillow needed).
Writes assets/lumen-logo-1024.png, -512, -256, assets/lumen-orb-1024.png (orb only, transparent)
and src/Lumen.App/Lumen.ico (16 to 256 px).   Run:  python assets/make_logo.py"""
import os
from PIL import Image, ImageDraw, ImageFilter, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
S = 2048                      # drawn at 2x, scaled down at the end for smooth edges
CYAN, VIOLET, PINK = (0x5E, 0xE7, 0xFF), (0x8B, 0x7B, 0xFF), (0xC9, 0x7B, 0xFF)
WHITE = (255, 255, 255)

def solid(color, a=255):
    return Image.new("RGBA", (S, S), color + (a,))

def paint(base, color, mask):
    """Lay a color over base, through an L mask."""
    layer = solid(color); layer.putalpha(mask)
    return Image.alpha_composite(base, layer)

def scale(mask, k):
    return mask.point(lambda v: int(v * k))

def mul(a, b):
    return ImageChops.multiply(a, b)

def radial(cx, cy, r, power=1.0, k=1.0, sx=1.0):
    """Soft light: 1 at (cx,cy), 0 at radius r (fractions of S)."""
    # radial_gradient holds the distance from the middle (128 = edge of the circle)
    g = Image.radial_gradient("L").point(lambda d: int(255 * k * max(0.0, 1 - d / 128) ** power))
    w, h = max(2, int(2 * r * S * sx)), max(2, int(2 * r * S))
    m = Image.new("L", (S, S), 0)
    m.paste(g.resize((w, h), Image.BICUBIC), (int(cx * S - w / 2), int(cy * S - h / 2)))
    return m

def disc(cx, cy, r, blur=0):
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).ellipse([(cx - r) * S, (cy - r) * S, (cx + r) * S, (cy + r) * S], fill=255)
    return m.filter(ImageFilter.GaussianBlur(blur)) if blur else m

def vertical(top, bottom):
    g = Image.linear_gradient("L").resize((S, S))
    return Image.composite(solid(bottom), solid(top), g)

def diagonal(box_r, cx, cy):
    """0 at the top-left of the orb box, 255 at the bottom-right."""
    big = Image.new("L", (512, 512))
    px = big.load()
    for yy in range(512):
        for xx in range(512):
            px[xx, yy] = min(255, (xx + yy) * 255 // 1022)
    w = int(2 * box_r * S)
    m = Image.new("L", (S, S), 0)
    m.paste(big.resize((w, w), Image.BICUBIC), (int((cx - box_r) * S), int((cy - box_r) * S)))
    return m

def orb(img, cx, cy, R):
    # light spilling around the orb
    img = paint(img, VIOLET, scale(disc(cx + 0.05 * R, cy + 0.08 * R, 1.05 * R, blur=S * 0.05), 0.75))
    img = paint(img, CYAN, scale(disc(cx - 0.08 * R, cy - 0.08 * R, 0.95 * R, blur=S * 0.035), 0.45))
    body_mask = disc(cx, cy, R)
    d = diagonal(R, cx, cy)
    body = Image.composite(solid(VIOLET), solid(CYAN), d)
    body = Image.composite(solid(PINK), body, d.point(lambda v: int(255 * 0.45 * (v / 255) ** 3)))
    # depth: darker toward the lower right
    shade = ImageChops.invert(radial(cx - 0.25 * R, cy - 0.3 * R, 1.15 * R, power=1.4))
    body = Image.composite(solid((20, 10, 70)), body, scale(shade, 0.18))
    body.putalpha(body_mask)
    img = Image.alpha_composite(img, body)
    # bounce light on the lower rim
    rim = ImageChops.subtract(body_mask, disc(cx - 0.02 * R, cy - 0.06 * R, 0.93 * R, blur=S * 0.004))
    rim = mul(rim, radial(cx, cy + 0.9 * R, 0.9 * R, power=0.8))
    img = paint(img, (175, 240, 255), scale(rim.filter(ImageFilter.GaussianBlur(S * 0.002)), 0.8))
    # glass highlight and a small sharp glint
    img = paint(img, WHITE, mul(body_mask, radial(cx - 0.30 * R, cy - 0.36 * R, 0.55 * R, power=2.2, k=0.55)))
    glint = Image.new("L", (S, S), 0)
    gx, gy, gw, gh = cx - 0.36 * R, cy - 0.47 * R, 0.17 * R, 0.10 * R
    ImageDraw.Draw(glint).ellipse([(gx - gw) * S, (gy - gh) * S, (gx + gw) * S, (gy + gh) * S], fill=235)
    img = paint(img, WHITE, glint.filter(ImageFilter.GaussianBlur(S * 0.004)))
    return img

def logo_tile():
    m = 0.045
    tile = Image.new("L", (S, S), 0)
    ImageDraw.Draw(tile).rounded_rectangle([m * S, m * S, (1 - m) * S, (1 - m) * S], radius=0.215 * S, fill=255)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    bg = vertical((0x1E, 0x22, 0x42), (0x09, 0x0B, 0x16)); bg.putalpha(tile)
    img = Image.alpha_composite(img, bg)
    img = paint(img, VIOLET, mul(tile, radial(0.5, 0.54, 0.46, power=1.8, k=0.62)))
    img = paint(img, CYAN, mul(tile, radial(0.40, 0.42, 0.30, power=2.0, k=0.28)))
    # thin light on the tile's top edge
    inner = Image.new("L", (S, S), 0)
    ImageDraw.Draw(inner).rounded_rectangle([m * S + 6, m * S + 7, (1 - m) * S - 6, (1 - m) * S - 4], radius=0.215 * S - 6, fill=255)
    edge = ImageChops.subtract(tile, inner)
    img = paint(img, WHITE, mul(edge, Image.linear_gradient("L").resize((S, S)).transpose(Image.FLIP_TOP_BOTTOM).point(lambda v: int(v * 0.4))))
    return orb(img, 0.5, 0.52, 0.27)

def orb_only():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img = paint(img, VIOLET, radial(0.5, 0.5, 0.5, power=2.2, k=0.55))
    return orb(img, 0.5, 0.5, 0.36)

tile = logo_tile().resize((1024, 1024), Image.LANCZOS)
tile.save(os.path.join(HERE, "lumen-logo-1024.png"))
tile.resize((512, 512), Image.LANCZOS).save(os.path.join(HERE, "lumen-logo-512.png"))
tile.resize((256, 256), Image.LANCZOS).save(os.path.join(HERE, "lumen-logo-256.png"))
orb_only().resize((1024, 1024), Image.LANCZOS).save(os.path.join(HERE, "lumen-orb-1024.png"))
tile.save(os.path.join(HERE, "..", "src", "Lumen.App", "Lumen.ico"),
          sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (96, 96), (128, 128), (256, 256)])
# Store package images (packaging/Images): square tiles use the full logo, wide/splash center it.
img_dir = os.path.join(HERE, "..", "packaging", "Images")
os.makedirs(img_dir, exist_ok=True)
for name, size in [("StoreLogo", 50), ("Square44x44Logo", 44), ("Square150x150Logo", 150), ("Square310x310Logo", 310)]:
    tile.resize((size, size), Image.LANCZOS).save(os.path.join(img_dir, name + ".png"))
for name, (w, h) in [("Wide310x150Logo", (310, 150)), ("SplashScreen", (620, 300))]:
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    s = int(h * 0.8)
    canvas.alpha_composite(tile.resize((s, s), Image.LANCZOS), ((w - s) // 2, (h - s) // 2))
    canvas.save(os.path.join(img_dir, name + ".png"))
print("ok")
