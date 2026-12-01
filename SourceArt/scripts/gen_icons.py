"""Item icons: engraved-gold glyphs on transparent ground, matching the HUD's line style."""
import os, math
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = "/Users/admin/Downloads/elden_fable/elden_fable/Assets/Resources/Icons"
os.makedirs(OUT, exist_ok=True)
S = 1024
GOLD, BONE, STEEL = (214, 176, 104), (232, 224, 208), (176, 184, 196)
EMBER, GREEN, RED, DARK = (240, 130, 50), (128, 168, 84), (170, 52, 40), (38, 32, 26)


def P(*pts):
    return [(x * S, y * S) for x, y in pts]


class Icon:
    def __init__(self):
        self.img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.img)

    def poly(self, pts, fill, outline=GOLD, w=10):
        self.d.polygon(P(*pts), fill=fill + (255,))
        self.d.line(P(*pts, pts[0]), fill=outline + (255,), width=w, joint="curve")

    def line(self, pts, col=GOLD, w=12):
        self.d.line(P(*pts), fill=col + (255,), width=w, joint="curve")

    def circle(self, c, r, fill=None, outline=GOLD, w=10):
        box = [(c[0] - r) * S, (c[1] - r) * S, (c[0] + r) * S, (c[1] + r) * S]
        self.d.ellipse(box, fill=(fill + (255,)) if fill else None, outline=outline + (255,), width=w)

    def save(self, name, glow=None):
        img = self.img
        if glow:
            a = img.split()[3].filter(ImageFilter.GaussianBlur(S * 0.03))
            g = Image.new("RGBA", (S, S), glow + (0,))
            g.putalpha(a.point(lambda v: int(v * 0.55)))
            img = Image.alpha_composite(g, img)
        shade = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        sa = img.split()[3].filter(ImageFilter.GaussianBlur(S * 0.012))
        shade.putalpha(sa.point(lambda v: int(v * 0.6)))
        out = Image.alpha_composite(ImageChops.offset(shade, int(S * 0.012), int(S * 0.016)), img)
        out.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))


def sword(name, width, length, guard, steel=STEEL):
    i = Icon()
    a = (0.22, 0.80)
    dx, dy = 0.60 * length, -0.62 * length
    n = (dy, -dx)
    l = math.hypot(*n)
    n = (n[0] / l * width, n[1] / l * width)
    g = (a[0] + 0.12, a[1] - 0.124)
    tip = (g[0] + dx, g[1] + dy)
    i.poly([(g[0] + n[0], g[1] + n[1]), (tip[0] + n[0] * 0.5 - 0.03, tip[1] + n[1] * 0.5 + 0.031), tip,
            (tip[0] - n[0] * 0.5 - 0.03, tip[1] - n[1] * 0.5 + 0.031), (g[0] - n[0], g[1] - n[1])], steel, BONE, 8)
    i.line([g, (tip[0] - 0.05, tip[1] + 0.05)], (120, 126, 136), 6)
    gn = (n[0] / width * guard, n[1] / width * guard)
    i.line([(g[0] + gn[0], g[1] + gn[1]), (g[0] - gn[0], g[1] - gn[1])], GOLD, 26)
    i.line([g, a], (92, 62, 40), 30)
    i.line([g, a], GOLD, 6)
    i.circle((a[0] - 0.02, a[1] + 0.02), 0.045, GOLD, GOLD, 6)
    i.save(name)


def shield(name, kind, colour):
    i = Icon()
    if kind == "round":
        i.circle((0.5, 0.5), 0.36, (104, 70, 44), GOLD, 14)
        for k in range(5):
            x = 0.5 - 0.36 + 0.72 * (k + 0.5) / 5
            h = math.sqrt(max(0, 0.36 ** 2 - (x - 0.5) ** 2))
            i.line([(x, 0.5 - h), (x, 0.5 + h)], (70, 46, 28), 6)
        i.circle((0.5, 0.5), 0.36, None, STEEL, 20)
        i.circle((0.5, 0.5), 0.10, STEEL, BONE, 8)
    else:
        top, bot, hw = (0.18, 0.92, 0.30) if kind == "heater" else (0.10, 0.95, 0.24)
        pts = [(0.5 - hw, top), (0.5 + hw, top), (0.5 + hw, top + 0.26), (0.5 + hw * 0.62, top + 0.52), (0.5, bot),
               (0.5 - hw * 0.62, top + 0.52), (0.5 - hw, top + 0.26)]
        i.poly(pts, colour, GOLD, 16)
        if kind == "heater":
            i.circle((0.5, 0.44), 0.07, STEEL, BONE, 8)
            i.line([(0.5, top + 0.02), (0.5, bot - 0.06)], GOLD, 6)
        else:
            i.line([(0.5 - hw, top + 0.16), (0.5 + hw, top + 0.16)], STEEL, 14)
            i.line([(0.5, top), (0.5, bot - 0.04)], STEEL, 14)
    i.save(name)


def flask(name, liquid, tall=False):
    i = Icon()
    if tall:
        i.poly([(0.42, 0.26), (0.58, 0.26), (0.60, 0.84), (0.50, 0.90), (0.40, 0.84)], DARK, BONE, 10)
        i.poly([(0.425, 0.48), (0.575, 0.48), (0.59, 0.83), (0.50, 0.885), (0.41, 0.83)], liquid, liquid, 2)
        i.poly([(0.44, 0.14), (0.56, 0.14), (0.57, 0.26), (0.43, 0.26)], (120, 86, 54), GOLD, 8)
    else:
        i.circle((0.5, 0.62), 0.27, DARK, BONE, 12)
        i.d.pieslice([0.24 * S, 0.36 * S, 0.76 * S, 0.88 * S], 0, 180, fill=liquid + (255,))
        i.circle((0.5, 0.62), 0.27, None, BONE, 12)
        i.poly([(0.43, 0.20), (0.57, 0.20), (0.57, 0.38), (0.43, 0.38)], DARK, BONE, 10)
        i.poly([(0.41, 0.11), (0.59, 0.11), (0.58, 0.21), (0.42, 0.21)], (120, 86, 54), GOLD, 8)
        i.line([(0.36, 0.38), (0.64, 0.38)], GOLD, 14)
    i.save(name, liquid)


def herb():
    i = Icon()
    i.line([(0.5, 0.92), (0.5, 0.55), (0.46, 0.30)], (92, 110, 60), 14)
    for cx, cy, a in ((0.46, 0.26, -100), (0.66, 0.50, -30), (0.32, 0.55, -150), (0.68, 0.74, 10), (0.30, 0.78, 170)):
        r = math.radians(a)
        tip = (cx + math.cos(r) * 0.2, cy + math.sin(r) * 0.2)
        side = (-math.sin(r) * 0.07, math.cos(r) * 0.07)
        mid = ((cx + tip[0]) / 2, (cy + tip[1]) / 2)
        base = (cx - math.cos(r) * 0.04, cy - math.sin(r) * 0.04)
        i.poly([base, (mid[0] + side[0], mid[1] + side[1]), tip, (mid[0] - side[0], mid[1] - side[1])], GREEN, BONE, 6)
    i.save("herb_moorwort")


def shard():
    i = Icon()
    i.poly([(0.50, 0.10), (0.68, 0.40), (0.62, 0.82), (0.44, 0.92), (0.32, 0.58), (0.38, 0.28)], (120, 50, 20), EMBER, 12)
    i.poly([(0.50, 0.10), (0.56, 0.48), (0.44, 0.92), (0.38, 0.28)], EMBER, (255, 200, 120), 6)
    i.save("ember_shard", EMBER)


def charms():
    i = Icon()
    i.circle((0.5, 0.56), 0.28, (86, 78, 70), BONE, 12)
    pts = [(0.5 + math.cos(t * 0.5) * 0.02 * t, 0.56 + math.sin(t * 0.5) * 0.02 * t) for t in range(1, 22)]
    i.line(pts, EMBER, 10)
    i.line([(0.5, 0.28), (0.5, 0.10)], (92, 62, 40), 10)
    i.circle((0.5, 0.10), 0.04, None, GOLD, 8)
    i.save("charm_vigor", EMBER)
    i = Icon()
    spine = [(0.28, 0.88), (0.42, 0.62), (0.58, 0.36), (0.74, 0.14)]
    i.poly([(0.30, 0.84), (0.34, 0.52), (0.56, 0.22), (0.76, 0.12), (0.72, 0.36), (0.56, 0.62)], BONE, GOLD, 8)
    i.line(spine, (120, 100, 80), 8)
    for k in range(6):
        t = 0.2 + k * 0.13
        x, y = 0.28 + (0.74 - 0.28) * t, 0.88 + (0.14 - 0.88) * t
        i.line([(x - 0.10, y - 0.02), (x, y)], (150, 140, 124), 5)
        i.line([(x + 0.07, y + 0.08), (x, y)], (150, 140, 124), 5)
    i.line([(0.28, 0.88), (0.20, 0.97)], RED, 12)
    i.save("charm_wind")


def key():
    i = Icon()
    i.circle((0.32, 0.30), 0.16, None, GOLD, 26)
    for k in range(6):
        a = math.radians(k * 60)
        i.line([(0.32 + math.cos(a) * 0.16, 0.30 + math.sin(a) * 0.16), (0.32 + math.cos(a) * 0.24, 0.30 + math.sin(a) * 0.24)], GOLD, 12)
    i.line([(0.44, 0.42), (0.82, 0.80)], GOLD, 26)
    i.line([(0.70, 0.68), (0.62, 0.76)], GOLD, 22)
    i.line([(0.79, 0.77), (0.69, 0.87)], GOLD, 22)
    i.save("key_gate")


def misc():
    i = Icon()
    i.poly([(0.20, 0.62), (0.44, 0.40), (0.56, 0.52), (0.36, 0.78)], (92, 96, 104), STEEL, 8)
    i.poly([(0.50, 0.28), (0.80, 0.34), (0.74, 0.50), (0.56, 0.44)], (110, 114, 122), STEEL, 8)
    i.circle((0.64, 0.70), 0.12, None, STEEL, 18)
    i.circle((0.46, 0.66), 0.08, None, (140, 96, 60), 14)
    i.save("mat_iron")
    i = Icon()
    i.circle((0.5, 0.5), 0.32, (150, 118, 62), GOLD, 14)
    i.circle((0.5, 0.5), 0.25, None, (120, 92, 46), 6)
    i.line([(0.36, 0.60), (0.36, 0.42), (0.44, 0.52), (0.50, 0.38), (0.56, 0.52), (0.64, 0.42), (0.64, 0.60), (0.36, 0.60)], BONE, 10)
    i.save("mat_coin")
    i = Icon()
    hexa = [(0.5 + math.cos(math.radians(a)) * 0.36, 0.5 + math.sin(math.radians(a)) * 0.36) for a in range(30, 390, 60)]
    i.poly(hexa, (70, 20, 16), GOLD, 14)
    i.circle((0.5, 0.5), 0.22, None, GOLD, 8)
    i.line([(0.38, 0.60), (0.38, 0.44), (0.45, 0.53), (0.50, 0.40), (0.55, 0.53), (0.62, 0.44), (0.62, 0.60), (0.38, 0.60)], EMBER, 12)
    i.save("boss_sigil", EMBER)


sword("sword_long", 0.030, 1.0, 0.10)
sword("sword_wayfarer", 0.042, 0.82, 0.08)
sword("sword_estoc", 0.016, 1.06, 0.07, (150, 156, 166))
shield("shield_heater", "heater", (52, 92, 70))
shield("shield_round", "round", (0, 0, 0))
shield("shield_kite", "kite", (96, 32, 28))
flask("flask_ember", EMBER)
flask("tonic_gale", GREEN, True)
herb(); shard(); charms(); key(); misc()
print(sorted(os.listdir(OUT)))
