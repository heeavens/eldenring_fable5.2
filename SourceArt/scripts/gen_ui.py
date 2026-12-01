#!/usr/bin/env python3
"""Procedurally draws the Ashfall Vigil UI sprite set into Assets/Resources/UI/.

Every texture is power-of-two so Unity's default texture import does not rescale it;
9-slice borders are applied at runtime by UiKit.GetSprite (Sprite.Create with a border).
Colour is kept in fully transparent texels so bilinear filtering never fringes dark.

Usage: python3 SourceArt/scripts/gen_ui.py
"""
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "Resources", "UI"))
SS = 4  # supersampling factor for anti-aliased masks

GOLD = (201, 164, 92)
GOLD_DIM = (140, 114, 66)
BONE = (230, 223, 208)
MUTED = (154, 145, 127)
PANEL = (10, 9, 8)
WHITE = (255, 255, 255)
EMBER = (226, 122, 44)
EMBER_HOT = (255, 206, 120)

rng = np.random.default_rng(1187)


# ----------------------------------------------------------------- helpers
def mask(w, h, draw_fn):
    """Runs draw_fn(draw, scale) on a supersampled L image and returns a float mask in 0..1."""
    img = Image.new("L", (w * SS, h * SS), 0)
    draw_fn(ImageDraw.Draw(img), SS)
    return np.asarray(img.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255.0


def blur(m, radius):
    img = Image.fromarray(np.clip(m * 255.0, 0, 255).astype(np.uint8), "L")
    return np.asarray(img.filter(ImageFilter.GaussianBlur(radius)), dtype=np.float32) / 255.0


def smooth(x):
    x = np.clip(x, 0.0, 1.0)
    return x * x * (3.0 - 2.0 * x)


def wear(w, h, low=0.62, cell=9):
    """Low-frequency noise in low..1 used to make gilded lines look rubbed and uneven."""
    gw, gh = max(2, w // cell + 2), max(2, h // cell + 2)
    grid = rng.random((gh, gw)).astype(np.float32)
    img = Image.fromarray((grid * 255).astype(np.uint8), "L").resize((w, h), Image.BICUBIC)
    n = np.asarray(img, dtype=np.float32) / 255.0
    return low + (1.0 - low) * smooth(n * 1.25)


def mirror4(quadrant):
    """Builds a symmetric mask from its top-left quadrant."""
    top = np.concatenate([quadrant, quadrant[:, ::-1]], axis=1)
    return np.concatenate([top, top[::-1, :]], axis=0)


class Canvas:
    def __init__(self, w, h, base=WHITE):
        self.w, self.h = w, h
        self.rgb = np.zeros((h, w, 3), dtype=np.float32)
        self.rgb[:, :] = np.array(base, dtype=np.float32)
        self.a = np.zeros((h, w), dtype=np.float32)

    def over(self, color, m, opacity=1.0):
        """Straight-alpha 'over' of a flat colour (or an h*w*3 colour map) through mask m."""
        src_a = np.clip(m * opacity, 0.0, 1.0)
        col = np.array(color, dtype=np.float32)
        if col.ndim == 1:
            col = np.broadcast_to(col, self.rgb.shape)
        out_a = src_a + self.a * (1.0 - src_a)
        num = col * src_a[..., None] + self.rgb * (self.a * (1.0 - src_a))[..., None]
        safe = np.maximum(out_a, 1e-5)[..., None]
        blended = num / safe
        # Where nothing has been drawn yet keep the incoming colour so edges never fringe.
        self.rgb = np.where((out_a > 1e-5)[..., None], blended, np.where((src_a > 0)[..., None], col, self.rgb))
        self.a = out_a
        return self

    def save(self, name):
        rgb = np.clip(self.rgb, 0, 255)
        visible = self.a > 0.02
        if visible.any() and not visible.all():
            # Flood the invisible texels with the average visible colour.
            mean = (rgb * self.a[..., None]).sum(axis=(0, 1)) / max(self.a.sum(), 1e-5)
            rgb = np.where((self.a > 0.004)[..., None], rgb, mean)
        data = np.dstack([rgb, np.clip(self.a, 0, 1) * 255.0]).astype(np.uint8)
        path = os.path.join(OUT, name + ".png")
        Image.fromarray(data, "RGBA").save(path)
        print("wrote %-18s %4dx%-4d" % (name + ".png", self.w, self.h))


def line(d, s, pts, width):
    d.line([(x * s, y * s) for x, y in pts], fill=255, width=max(1, int(round(width * s))), joint="curve")


def poly(d, s, pts):
    d.polygon([(x * s, y * s) for x, y in pts], fill=255)


def diamond_pts(cx, cy, rx, ry=None):
    ry = rx if ry is None else ry
    return [(cx, cy - ry), (cx + rx, cy), (cx, cy + ry), (cx - rx, cy)]


def ring(d, s, cx, cy, r, width):
    w = width * s
    box = [cx * s - r * s - w / 2, cy * s - r * s - w / 2, cx * s + r * s + w / 2, cy * s + r * s + w / 2]
    d.ellipse(box, outline=255, width=max(1, int(round(w))))


# ----------------------------------------------------------------- sprites
def panel_frame():
    """128x128, 9-slice border 40: notched dark panel, worn-gold double rule, corner flourishes."""
    q = 64
    notch = 12.0

    def body(d, s):
        poly(d, s, [(notch, 3.5), (q + 1, 3.5), (q + 1, q + 1), (3.5, q + 1), (3.5, notch), (notch, notch)])

    def outer(d, s):
        line(d, s, [(q + 1, 3.5), (notch, 3.5), (notch, notch), (3.5, notch), (3.5, q + 1)], 1.5)

    def inner(d, s):
        line(d, s, [(q + 1, 8.5), (17, 8.5), (17, 17), (8.5, 17), (8.5, q + 1)], 1.0)

    def flourish(d, s):
        poly(d, s, diamond_pts(6.6, 6.6, 3.6))
        line(d, s, [(22, 13.5), (38, 13.5)], 1.0)
        line(d, s, [(13.5, 22), (13.5, 38)], 1.0)
        poly(d, s, diamond_pts(40.5, 13.5, 1.6))
        poly(d, s, diamond_pts(13.5, 40.5, 1.6))

    c = Canvas(128, 128, PANEL)
    body_m = mirror4(mask(q, q, body))
    c.over(PANEL, body_m, 0.82)
    # A faint inner shade keeps the rim reading as depth without rounding anything.
    yy, xx = np.mgrid[0:128, 0:128].astype(np.float32)
    edge = np.minimum(np.minimum(xx, 127 - xx), np.minimum(yy, 127 - yy))
    c.over((0, 0, 0), body_m * (1.0 - smooth(edge / 30.0)), 0.35)
    w = wear(128, 128)
    c.over(GOLD, mirror4(mask(q, q, outer)) * w, 0.95)
    c.over(GOLD_DIM, mirror4(mask(q, q, inner)) * w, 0.55)
    c.over(GOLD, mirror4(mask(q, q, flourish)) * w, 0.9)
    c.save("panel_frame")


def slot(selected):
    """128x128 item slot (border 20) and its selection overlay (border 24)."""
    q = 64
    if not selected:
        def body(d, s):
            d.rectangle([2 * s, 2 * s, (q + 1) * s, (q + 1) * s], fill=255)

        def rim(d, s):
            line(d, s, [(q + 1, 2.5), (2.5, 2.5), (2.5, q + 1)], 1.3)

        def ticks(d, s):
            line(d, s, [(2.5, 12), (2.5, 2.5), (12, 2.5)], 1.6)

        c = Canvas(128, 128, (14, 13, 11))
        body_m = mirror4(mask(q, q, body))
        c.over((14, 13, 11), body_m, 0.74)
        yy, xx = np.mgrid[0:128, 0:128].astype(np.float32)
        edge = np.minimum(np.minimum(xx, 127 - xx), np.minimum(yy, 127 - yy))
        c.over((0, 0, 0), body_m * (1.0 - smooth(edge / 18.0)), 0.5)
        w = wear(128, 128, 0.7)
        c.over(GOLD_DIM, mirror4(mask(q, q, rim)) * w, 0.6)
        c.over(GOLD, mirror4(mask(q, q, ticks)) * w, 0.85)
        c.save("slot")
        return

    def rim(d, s):
        line(d, s, [(q + 1, 4.5), (4.5, 4.5), (4.5, q + 1)], 1.6)

    def brackets(d, s):
        line(d, s, [(4.5, 21), (4.5, 4.5), (21, 4.5)], 3.2)
        poly(d, s, diamond_pts(4.5, 4.5, 3.4))

    c = Canvas(128, 128, GOLD)
    rim_m = mirror4(mask(q, q, rim))
    br_m = mirror4(mask(q, q, brackets))
    glow = blur(np.maximum(rim_m, br_m), 3.0)
    c.over(GOLD, glow, 0.45)
    c.over(GOLD, rim_m, 0.95)
    c.over((238, 210, 150), br_m, 1.0)
    c.save("slot_selected")


def bars():
    # Frame: 32x16, border 4. A dark trough with a thin bronze rim.
    c = Canvas(32, 16, (6, 5, 5))
    full = np.ones((16, 32), dtype=np.float32)
    c.over((6, 5, 5), full, 0.8)
    rim = np.zeros((16, 32), dtype=np.float32)
    rim[0, :] = rim[-1, :] = 1.0
    rim[:, 0] = rim[:, -1] = 1.0
    c.over((104, 88, 58), rim, 0.9)
    inner = np.zeros((16, 32), dtype=np.float32)
    inner[1, 1:-1] = 1.0
    c.over((0, 0, 0), inner, 0.55)
    c.save("bar_frame")

    # Fill: white with a soft vertical bevel; tinted in code.
    yy = np.linspace(0.0, 1.0, 16, dtype=np.float32)
    shade = 255.0 * (0.80 + 0.20 * np.exp(-((yy - 0.22) / 0.22) ** 2) - 0.16 * smooth((yy - 0.55) / 0.45))
    col = np.repeat(np.repeat(shade[:, None, None], 32, axis=1), 3, axis=2)
    c = Canvas(32, 16)
    c.over(col, full, 1.0)
    c.save("bar_fill")

    c = Canvas(32, 16)
    c.over((236, 236, 236), full, 0.92)
    c.save("bar_ghost")


def divider():
    """512x32 ornamental rule: fading hairline, centre lozenge, two outriders."""
    w, h = 512, 32

    def rule(d, s):
        line(d, s, [(0, 16), (232, 16)], 1.2)
        line(d, s, [(280, 16), (512, 16)], 1.2)

    def lozenge(d, s):
        pts = diamond_pts(256, 16, 12, 9)
        line(d, s, pts + [pts[0]], 1.3)
        poly(d, s, diamond_pts(256, 16, 4.6, 3.6))
        poly(d, s, diamond_pts(226, 16, 3.2, 2.6))
        poly(d, s, diamond_pts(286, 16, 3.2, 2.6))

    xx = np.arange(w, dtype=np.float32)[None, :]
    fade = smooth(1.0 - np.abs(xx - 255.5) / 256.0) ** 1.4
    c = Canvas(w, h, GOLD)
    c.over(GOLD, mask(w, h, rule) * fade * wear(w, h, 0.7, 14), 0.9)
    c.over(GOLD, mask(w, h, lozenge), 0.95)
    c.save("divider")


def banner_bg():
    """256x128 soft black band: long plateau, feathered on every side."""
    w, h = 256, 128
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ax = smooth((1.0 - np.abs(xx - (w - 1) / 2.0) / (w / 2.0)) / 0.42)
    ay = smooth((1.0 - np.abs(yy - (h - 1) / 2.0) / (h / 2.0)) / 0.5)
    c = Canvas(w, h, (0, 0, 0))
    c.over((0, 0, 0), ax * ay, 0.8)
    c.save("banner_bg")


def vignette():
    """256x256 white radial falloff, clear in the centre; tinted red or black in code."""
    n = 256
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    u = (xx - (n - 1) / 2.0) / (n / 2.0)
    v = (yy - (n - 1) / 2.0) / (n / 2.0)
    r = np.sqrt(u * u + v * v)
    a = smooth((r - 0.52) / 0.82) ** 1.25
    c = Canvas(n, n)
    c.over(WHITE, a, 1.0)
    c.save("vignette")


def reticle():
    """64x64 lock-on marker: a thin ring with four outward ticks and a pin-point centre."""
    def draw(d, s):
        ring(d, s, 32, 32, 17.5, 1.4)
        for k in range(4):
            a = math.radians(90 * k)
            dx, dy = math.cos(a), math.sin(a)
            line(d, s, [(32 + dx * 21.5, 32 + dy * 21.5), (32 + dx * 29.5, 32 + dy * 29.5)], 1.6)
        poly(d, s, diamond_pts(32, 32, 2.1))

    m = mask(64, 64, draw)
    c = Canvas(64, 64)
    c.over(WHITE, blur(m, 1.6), 0.35)
    c.over(WHITE, m, 1.0)
    c.save("reticle")


def compass_strip():
    """1024x16 tileable tick strip spanning 360 degrees; a tick every 15, taller every 45."""
    w, h = 1024, 16

    def draw(d, s):
        for k in range(25):
            x = k * w / 24.0
            major = k % 3 == 0
            top = 4.0 if major else 9.0
            line(d, s, [(x, top), (x, h)], 1.5 if major else 1.1)

    m = mask(w, h, draw)
    # The 0-degree tick straddles the seam; fold the halves together so it tiles.
    m[:, 0] = np.maximum(m[:, 0], m[:, -1])
    m[:, -1] = m[:, 0]
    c = Canvas(w, h, BONE)
    c.over(BONE, m, 0.9)
    c.save("compass_strip")


def key_cap():
    """64x64 key hint box, border 14: chamfered, hairline rim, heavier foot."""
    q = 32
    ch = 5.0

    def body(d, s):
        poly(d, s, [(ch + 2, 2), (q + 1, 2), (q + 1, q + 1), (2, q + 1), (2, ch + 2)])

    def rim(d, s):
        line(d, s, [(q + 1, 2.5), (ch + 2.5, 2.5), (2.5, ch + 2.5), (2.5, q + 1)], 1.4)

    c = Canvas(64, 64, (16, 15, 13))
    body_m = mirror4(mask(q, q, body))
    c.over((16, 15, 13), body_m, 0.88)
    c.over(MUTED, mirror4(mask(q, q, rim)), 0.85)
    foot = np.zeros((64, 64), dtype=np.float32)
    foot[57:60, 9:55] = 1.0
    c.over(MUTED, foot * body_m, 0.55)
    c.save("key_cap")


def emblem_diamond():
    """128x128 level emblem: dark lozenge inside a worn double gold rule with pointed tips."""
    n = 128

    def body(d, s):
        poly(d, s, diamond_pts(64, 64, 58))

    def outer(d, s):
        pts = diamond_pts(64, 64, 58)
        line(d, s, pts + [pts[0], pts[1]], 2.2)

    def inner(d, s):
        pts = diamond_pts(64, 64, 46)
        line(d, s, pts + [pts[0], pts[1]], 1.1)

    def tips(d, s):
        for px, py in diamond_pts(64, 64, 58):
            poly(d, s, diamond_pts(px + (64 - px) * 0.06, py + (64 - py) * 0.06, 5.0))

    c = Canvas(n, n, PANEL)
    body_m = mask(n, n, body)
    c.over(PANEL, body_m, 0.9)
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    dist = (np.abs(xx - 63.5) + np.abs(yy - 63.5)) / 58.0
    c.over((60, 44, 22), body_m * smooth(1.0 - dist * 1.6), 0.35)
    w = wear(n, n, 0.66)
    c.over(GOLD, mask(n, n, outer) * w, 0.95)
    c.over(GOLD_DIM, mask(n, n, inner) * w, 0.6)
    c.over(GOLD, mask(n, n, tips), 0.95)
    c.save("diamond")


def icon_placeholder():
    def draw(d, s):
        pts = diamond_pts(32, 32, 19)
        line(d, s, pts + [pts[0], pts[1]], 1.4)
        poly(d, s, diamond_pts(32, 32, 3.2))

    c = Canvas(64, 64, MUTED)
    c.over(MUTED, mask(64, 64, draw), 0.5)
    c.save("icon_placeholder")


def ember():
    """64x64 ember glyph: a banked coal drop with a hot core and a soft halo."""
    def drop(scale, cy):
        def draw(d, s):
            r = 15.0 * scale
            d.ellipse([(32 - r) * s, (cy - r) * s, (32 + r) * s, (cy + r) * s], fill=255)
            k = r * 0.94
            poly(d, s, [(32, cy - r * 2.45), (32 + k, cy - r * 0.34), (32 - k, cy - r * 0.34)])
        return mask(64, 64, draw)

    outer = drop(1.0, 40)
    core = blur(drop(0.52, 44), 1.2)
    c = Canvas(64, 64, EMBER)
    c.over(EMBER, blur(outer, 4.5), 0.4)
    c.over((176, 62, 22), outer, 1.0)
    c.over(EMBER, blur(drop(0.8, 41.5), 1.5), 0.95)
    c.over(EMBER_HOT, core, 0.95)
    c.save("ember")


def flask():
    """64x64 flask: round-bellied bottle, gilt outline, ember-lit draught."""
    def body(d, s):
        d.ellipse([15 * s, 23 * s, 49 * s, 57 * s], fill=255)
        d.rectangle([27 * s, 12 * s, 37 * s, 28 * s], fill=255)

    def liquid(d, s):
        d.ellipse([19 * s, 27 * s, 45 * s, 53 * s], fill=255)

    def stopper(d, s):
        d.rectangle([25 * s, 7 * s, 39 * s, 12 * s], fill=255)

    body_m = mask(64, 64, body)
    outline = np.clip(blur(body_m, 1.1) * 2.0, 0, 1) * (1.0 - np.clip((blur(body_m, 1.3) - 0.62) * 6.0, 0, 1))
    yy = np.arange(64, dtype=np.float32)[:, None]
    liquid_m = mask(64, 64, liquid) * smooth((yy - 36.0) / 2.5)
    c = Canvas(64, 64, GOLD)
    c.over((20, 18, 15), body_m, 0.92)
    c.over(EMBER, liquid_m, 0.95)
    c.over(EMBER_HOT, liquid_m * smooth((yy - 46.0) / 8.0), 0.55)
    c.over(GOLD, outline, 0.95)
    c.over(GOLD, mask(64, 64, stopper), 1.0)
    c.save("flask")


def row_highlight():
    """256x32 menu row wash: strong at the left, gone by the right, hairlines top and bottom."""
    w, h = 256, 32
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ax = (1.0 - smooth(xx / (w - 1.0))) ** 1.2
    body = ax * 0.34
    lines = np.zeros((h, w), dtype=np.float32)
    lines[0, :] = lines[-1, :] = 1.0
    c = Canvas(w, h)
    c.over(WHITE, body, 1.0)
    c.over(WHITE, lines * ax, 0.9)
    c.save("row_highlight")


def toast_bg():
    """256x64 right-anchored toast plate: dark, feathering out to the left, gilt footline."""
    w, h = 256, 64
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ax = smooth(xx / 150.0)
    ay = smooth((1.0 - np.abs(yy - (h - 1) / 2.0) / (h / 2.0)) / 0.18)
    c = Canvas(w, h, PANEL)
    c.over(PANEL, ax * ay, 0.84)
    foot = np.zeros((h, w), dtype=np.float32)
    foot[h - 4, :] = 1.0
    c.over(GOLD, foot * ax, 0.7)
    c.save("toast_bg")


def pointer():
    """32x32 downward marker used above the compass and beside menu rows."""
    def draw(d, s):
        poly(d, s, [(16, 25), (8, 9), (16, 13), (24, 9)])

    c = Canvas(32, 32)
    c.over(WHITE, mask(32, 32, draw), 1.0)
    c.save("pointer")


def main():
    os.makedirs(OUT, exist_ok=True)
    panel_frame()
    slot(False)
    slot(True)
    bars()
    divider()
    banner_bg()
    vignette()
    reticle()
    compass_strip()
    key_cap()
    emblem_diamond()
    icon_placeholder()
    ember()
    flask()
    row_highlight()
    toast_bg()
    pointer()
    print("done ->", OUT)


if __name__ == "__main__":
    main()
