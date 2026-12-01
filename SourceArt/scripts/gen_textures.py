"""Procedural tileable texture sets (steel, mail, fur, coat, hair, grass) and particle sprites."""
import os, json, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = "/Users/admin/Downloads/elden_fable/elden_fable"
TEX = os.path.join(ROOT, "Assets/Art/Textures")
rng = np.random.default_rng(11)


def fbm(n, beta=2.0, seed=0, aniso=(1.0, 1.0)):
    """Tileable noise in [0,1] with a 1/f^beta spectrum."""
    r = np.random.default_rng(seed)
    f = np.fft.fft2(r.standard_normal((n, n)))
    fy = np.fft.fftfreq(n)[:, None] * aniso[0]
    fx = np.fft.fftfreq(n)[None, :] * aniso[1]
    k = np.sqrt(fx * fx + fy * fy)
    k[0, 0] = 1
    out = np.real(np.fft.ifft2(f / k ** (beta / 2)))
    out -= out.min()
    return out / out.max()


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    nz = np.ones_like(h)
    l = np.sqrt(dx * dx + dy * dy + nz)
    n = np.stack([-dx / l, dy / l, nz / l], -1)
    return ((n * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)


def save_set(name, albedo, height, metal, ao, smooth, nstrength, size, alpha=None):
    d = os.path.join(TEX, name)
    os.makedirs(d, exist_ok=True)
    a8 = (albedo.clip(0, 1) * 255).astype(np.uint8)
    if alpha is not None:
        img = Image.fromarray(np.dstack([a8, (alpha.clip(0, 1) * 255).astype(np.uint8)]), "RGBA")
        img.save(os.path.join(d, name + "_diff.png"))
    else:
        Image.fromarray(a8, "RGB").save(os.path.join(d, name + "_diff.jpg"), quality=93)
    Image.fromarray(normal_from_height(height, nstrength), "RGB").save(os.path.join(d, name + "_nor.jpg"), quality=95)
    to8 = lambda x: (np.broadcast_to(x, height.shape).clip(0, 1) * 255).astype(np.uint8)
    Image.fromarray(np.dstack([to8(metal), to8(ao), to8(height), to8(smooth)]), "RGBA").save(
        os.path.join(d, name + "_mask.png"))
    SETS.append(dict(name=name, size=size, alpha=alpha is not None, tiling=True))


SETS = []
N = 1024


def scratches(n, count, seed):
    img = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(img)
    r = np.random.default_rng(seed)
    for _ in range(count):
        x, y = r.uniform(0, n, 2)
        a = r.normal(0.4, 0.9)
        l = r.uniform(20, 160)
        c = int(r.uniform(60, 255))
        for ox in (-n, 0, n):
            for oy in (-n, 0, n):
                d.line([(x + ox, y + oy), (x + ox + math.cos(a) * l, y + oy + math.sin(a) * l)], fill=c, width=1)
    return np.asarray(img.filter(ImageFilter.GaussianBlur(0.6)), dtype=np.float32) / 255


def steel(name, base, rust=0.25):
    dents = fbm(N, 2.6, 1)
    fine = fbm(N, 1.2, 2)
    patina = np.clip((fbm(N, 2.2, 3) - 0.45) * 3.0, 0, 1)
    sc = scratches(N, 900, 4)
    height = 0.5 + (dents - 0.5) * 0.5 + (fine - 0.5) * 0.08 - sc * 0.06
    rustm = np.clip((fbm(N, 2.0, 5) - 0.62) * 6, 0, 1) * rust
    col = np.ones((N, N, 3)) * np.array(base)
    col *= (0.86 + 0.2 * fine)[..., None]
    col *= (1 - 0.35 * patina)[..., None]
    col = col * (1 - rustm[..., None]) + np.array([0.30, 0.16, 0.09]) * rustm[..., None]
    col += sc[..., None] * 0.10
    smooth = 0.78 - 0.30 * patina - 0.45 * rustm - 0.12 * fine + sc * 0.05
    metal = 1 - rustm * 0.8
    ao = 1 - 0.25 * patina
    save_set(name, col, height, metal, ao, smooth, 2.0, 0.6)


def mail():
    rings = 18
    cell = N / rings
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    height = np.zeros((N, N), np.float32)
    for row_shift, layer in ((0.0, 1.0), (0.5, 0.8)):
        cx = ((xx / cell + row_shift) % 1.0 - 0.5) * cell
        cy = ((yy / (cell * 0.5) + row_shift) % 1.0 - 0.5) * cell * 0.5
        d = np.sqrt(cx * cx + (cy * 1.9) ** 2)
        prof = np.clip(1 - np.abs(d - cell * 0.36) / (cell * 0.11), 0, 1)
        height = np.maximum(height, np.sqrt(prof) * layer)
    fine = fbm(N, 1.5, 7)
    col = (0.20 + 0.42 * height)[..., None] * np.array([0.92, 0.94, 1.0]) * (0.85 + 0.3 * fine)[..., None]
    save_set("gen_mail", col, height, np.float32(1.0), 0.35 + 0.65 * height, 0.25 + 0.5 * height, 5.0, 0.11)


def fur():
    strands = fbm(N, 1.6, 8, aniso=(0.12, 1.0))
    clumps = fbm(N, 2.4, 9)
    height = 0.6 * strands + 0.4 * clumps
    col = (0.10 + 0.34 * height)[..., None] * np.array([1.0, 0.93, 0.84])
    save_set("gen_fur", col, height, np.float32(0.0), 0.4 + 0.6 * height, 0.08 + 0.15 * strands, 6.0, 0.35)


def coat(name, base, seed):
    hair = fbm(N, 1.4, seed, aniso=(0.2, 1.0))
    blotch = fbm(N, 2.8, seed + 1)
    height = 0.5 + (hair - 0.5) * 0.3 + (blotch - 0.5) * 0.2
    col = np.array(base) * (0.75 + 0.5 * blotch)[..., None] * (0.9 + 0.2 * hair)[..., None]
    save_set(name, col, height, np.float32(0.0), 0.8 + 0.2 * blotch, 0.30 + 0.25 * hair, 1.6, 0.5)


def hair_cards(name, base, seed):
    w, h = 512, 1024
    img = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(img)
    r = np.random.default_rng(seed)
    for _ in range(420):
        x = r.uniform(0.08, 0.92) * w
        sway = r.normal(0, 26)
        length = r.uniform(0.55, 1.0) * h
        pts = [(x + sway * (t ** 1.6) + 8 * math.sin(t * 6 + x), t * length) for t in np.linspace(0, 1, 24)]
        d.line(pts, fill=int(r.uniform(120, 255)), width=int(r.uniform(1, 4)))
    a = np.asarray(img.filter(ImageFilter.GaussianBlur(0.8)), dtype=np.float32) / 255
    fade = np.clip((1 - np.linspace(0, 1, h)[:, None]) * 4, 0, 1)
    alpha = np.clip(a * 2.2, 0, 1) * fade
    col = np.array(base) * (0.5 + 0.8 * a)[..., None]
    d_ = os.path.join(TEX, name)
    os.makedirs(d_, exist_ok=True)
    Image.fromarray(np.dstack([(col.clip(0, 1) * 255).astype(np.uint8), (alpha * 255).astype(np.uint8)]), "RGBA").save(
        os.path.join(d_, name + "_diff.png"))
    Image.fromarray(normal_from_height(a, 3.0), "RGB").save(os.path.join(d_, name + "_nor.jpg"), quality=95)
    SETS.append(dict(name=name, size=1.0, alpha=True, tiling=False))


def grass():
    w, h = 64, 256
    t = np.linspace(1, 0, h)[:, None] * np.ones((1, w))
    u = np.abs(np.linspace(-1, 1, w))[None, :] * np.ones((h, 1))
    base, tip = np.array([0.045, 0.085, 0.030]), np.array([0.36, 0.40, 0.13])
    col = base + (tip - base) * (t ** 1.4)[..., None]
    col *= (1 - 0.25 * np.exp(-(u * 6) ** 2))[..., None]
    col *= (0.9 + 0.2 * fbm(256, 1.5, 12)[:h, :w])[..., None]
    d = os.path.join(TEX, "gen_grass")
    os.makedirs(d, exist_ok=True)
    Image.fromarray((col.clip(0, 1) * 255).astype(np.uint8), "RGB").save(os.path.join(d, "gen_grass_diff.png"))
    SETS.append(dict(name="gen_grass", size=1.0, alpha=False, tiling=False))


def sprites():
    d = os.path.join(ROOT, "Assets/Art/Textures/vfx")
    os.makedirs(d, exist_ok=True)
    n = 256
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    r = np.sqrt((xx - n / 2) ** 2 + (yy - n / 2) ** 2) / (n / 2)
    soft = np.clip(1 - r, 0, 1) ** 2.2
    white = np.ones((n, n, 3))

    def save(name, rgb, a):
        Image.fromarray(np.dstack([(rgb.clip(0, 1) * 255).astype(np.uint8), (a.clip(0, 1) * 255).astype(np.uint8)]),
                        "RGBA").save(os.path.join(d, name + ".png"))
    save("vfx_soft", white, soft)
    puff = soft * (0.35 + 0.9 * fbm(n, 2.4, 21)) * np.clip(1.25 - r, 0, 1)
    save("vfx_smoke", white, puff)
    streak = np.clip(1 - np.abs(xx - n / 2) / (n * 0.06), 0, 1) ** 2 * np.clip(1 - np.abs(yy - n / 2) / (n / 2), 0, 1) ** 1.5
    save("vfx_streak", white, streak)
    # Flame flipbook, 4x4, tileable in time via phase-shifted noise.
    cells, cs = 4, 128
    sheet = np.zeros((cells * cs, cells * cs, 4), np.float32)
    base_noise = [fbm(cs, 2.2, 30 + i) for i in range(3)]
    cy, cx = np.mgrid[0:cs, 0:cs].astype(np.float32) / cs
    for i in range(cells * cells):
        ph = i / (cells * cells)
        nse = sum(np.roll(b, int(ph * cs * (k + 1)), 0) for k, b in enumerate(base_noise)) / 3
        width = 0.34 * (1 - (1 - cy)) ** 0.0 * (cy ** 0.55) + 0.02
        body = np.clip(1 - np.abs(cx - 0.5 + (nse - 0.5) * 0.35 * (1 - cy)) / (width + 1e-3), 0, 1)
        body *= np.clip(cy * 1.25, 0, 1) ** 0.6 * np.clip((nse - 0.25 * (1 - cy)) * 2.4, 0, 1)
        body *= np.clip(cy / 0.08, 0, 1) * np.clip((1 - cy) / 0.02 + 1, 0, 1)
        heat = body ** 0.7
        rgb = np.stack([np.clip(heat * 1.6, 0, 1), np.clip(heat ** 1.8 * 1.25, 0, 1), np.clip(heat ** 4 * 0.9, 0, 1)], -1)
        y0, x0 = (i // cells) * cs, (i % cells) * cs
        sheet[y0:y0 + cs, x0:x0 + cs, :3] = rgb
        sheet[y0:y0 + cs, x0:x0 + cs, 3] = np.clip(body * 1.4, 0, 1)
    Image.fromarray((sheet.clip(0, 1) * 255).astype(np.uint8), "RGBA").save(os.path.join(d, "vfx_flame.png"))


if __name__ == "__main__":
    steel("gen_steel", (0.66, 0.67, 0.70), 0.18)
    steel("gen_darksteel", (0.20, 0.20, 0.22), 0.30)
    steel("gen_brass", (0.86, 0.64, 0.30), 0.0)
    mail()
    fur()
    coat("gen_coat_bay", (0.20, 0.105, 0.055), 40)
    coat("gen_coat_grey", (0.42, 0.40, 0.38), 44)
    hair_cards("gen_hair_dark", (0.07, 0.05, 0.04), 50)
    grass()
    sprites()
    json.dump({"sets": SETS}, open(os.path.join(TEX, "sets_gen.json"), "w"), indent=1)
    print("generated", [s["name"] for s in SETS])
