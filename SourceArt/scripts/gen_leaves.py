"""Composes a rust-coloured leaf-cluster card from the Poly Haven single-leaf atlas."""
import os, json, math
import numpy as np
from PIL import Image, ImageDraw
import colorsys

ROOT = "/Users/admin/Downloads/elden_fable/elden_fable"
TEX = os.path.join(ROOT, "Assets/Art/Textures")
rng = np.random.default_rng(5)
atlas = Image.open(os.path.join(TEX, "island_tree_02_leaves", "island_tree_02_leaves_diff.png")).convert("RGBA")
W, H = atlas.size
regions = [(0.0, 0.0, 0.16, 0.52), (0.17, 0.0, 0.36, 0.42), (0.36, 0.0, 0.50, 0.40), (0.52, 0.02, 0.68, 0.40),
           (0.70, 0.0, 0.84, 0.44), (0.0, 0.60, 0.20, 1.0), (0.21, 0.56, 0.37, 1.0), (0.41, 0.58, 0.58, 1.0)]
leaves = []
for x0, y0, x1, y1 in regions:
    crop = atlas.crop((int(x0 * W), int(y0 * H), int(x1 * W), int(y1 * H)))
    bbox = crop.split()[3].point(lambda v: 255 if v > 40 else 0).getbbox()
    if bbox:
        leaves.append(crop.crop(bbox))


def recolor(img, hue, sat, val):
    a = np.asarray(img).astype(np.float32) / 255
    lum = a[..., :3].mean(-1)
    lum = lum / max(1e-4, lum[a[..., 3] > 0.5].mean()) * val
    r, g, b = colorsys.hsv_to_rgb(hue, sat, 1.0)
    out = np.dstack([np.clip(lum * r, 0, 1), np.clip(lum * g, 0, 1), np.clip(lum * b, 0, 1), a[..., 3]])
    return Image.fromarray((out * 255).astype(np.uint8), "RGBA")


def cluster(name, hues, sat, val, seed):
    r = np.random.default_rng(seed)
    n = 1024
    canvas = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(canvas)
    twigs = []
    for k in range(6):
        ang = math.radians(-90 + (k - 2.5) * 26 + r.normal(0, 6))
        length = r.uniform(0.55, 0.9) * n
        pts = [(n / 2 + math.cos(ang) * length * t + math.sin(t * 3 + k) * 14, n * 0.97 + math.sin(ang) * length * t) for t in np.linspace(0, 1, 12)]
        d.line(pts, fill=(58, 40, 30, 255), width=5)
        twigs.append(pts)
    for pts in twigs:
        for i in range(2, len(pts)):
            for side in (-1, 1):
                if r.random() < 0.12:
                    continue
                src = leaves[int(r.integers(len(leaves)))]
                size = r.uniform(0.11, 0.19) * n
                s = size / max(src.size)
                leaf = src.resize((max(2, int(src.width * s)), max(2, int(src.height * s))), Image.LANCZOS)
                leaf = recolor(leaf, float(r.uniform(*hues)), sat * r.uniform(0.8, 1.0), val * r.uniform(0.6, 1.15))
                dx, dy = pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]
                rot = -math.degrees(math.atan2(dy, dx)) - 90 + side * r.uniform(35, 80)
                leaf = leaf.rotate(rot + 180, expand=True, resample=Image.BICUBIC)
                off = side * size * 0.3
                px = pts[i][0] + math.cos(math.radians(-rot)) * off - leaf.width / 2 + r.normal(0, 8)
                py = pts[i][1] + math.sin(math.radians(-rot)) * off - leaf.height / 2 + r.normal(0, 8)
                canvas.alpha_composite(leaf, (int(np.clip(px, 0, n - leaf.width)), int(np.clip(py, 0, n - leaf.height))))
    out = os.path.join(TEX, name)
    os.makedirs(out, exist_ok=True)
    # Bleed colour under transparent pixels so mip-maps do not fringe dark.
    arr = np.asarray(canvas).astype(np.float32)
    mean = arr[arr[..., 3] > 128][:, :3].mean(0)
    rgb = np.where(arr[..., 3:4] > 8, arr[..., :3], mean)
    Image.fromarray(np.dstack([rgb, arr[..., 3]]).astype(np.uint8), "RGBA").save(os.path.join(out, name + "_diff.png"))
    lum = arr[..., :3].mean(-1) / 255
    dx = np.roll(lum, -1, 1) - np.roll(lum, 1, 1)
    dy = np.roll(lum, -1, 0) - np.roll(lum, 1, 0)
    nz = np.ones_like(lum)
    l = np.sqrt((dx * 2) ** 2 + (dy * 2) ** 2 + 1)
    nor = np.dstack([-dx * 2 / l, dy * 2 / l, nz / l]) * 0.5 + 0.5
    Image.fromarray((nor * 255).astype(np.uint8), "RGB").save(os.path.join(out, name + "_nor.jpg"), quality=92)
    mask = np.dstack([np.zeros_like(lum), np.ones_like(lum), np.full_like(lum, 0.5), np.clip(0.25 + lum * 0.3, 0, 1)])
    Image.fromarray((mask * 255).astype(np.uint8), "RGBA").save(os.path.join(out, name + "_mask.png"))
    return dict(name=name, size=1.0, alpha=True, tiling=False)


sets = [cluster("gen_leaves_rust", (0.0, 0.075), 0.78, 0.62, 1), cluster("gen_leaves_gold", (0.07, 0.13), 0.7, 0.75, 2)]
json.dump({"sets": sets}, open(os.path.join(TEX, "sets_leaves.json"), "w"), indent=1)
print("ok", len(leaves), "source leaves")
