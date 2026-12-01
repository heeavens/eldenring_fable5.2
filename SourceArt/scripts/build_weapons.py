"""Weapons and shields. Blade along +Z, edge along X, grip centred on the origin.
Shields: outward face normal +Z, up +Y, grip at the origin.
"""
import bpy, math, sys, importlib
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)
from lib import V, Mesh

X = V(1, 0, 0)


def sword(name, blade_len, blade_w, grip_len, grip_below, guard_w, thick=0.011, steel="Wpn_Steel", fuller=True):
    parts = []
    b = Mesh(name + "_blade")
    z0 = grip_len - grip_below + 0.018
    zs = [0.0, 0.02, 0.30, 0.62, 0.86, 0.95, 1.0]
    ws = [0.90, 1.0, 0.92, 0.80, 0.62, 0.36, 0.02]
    ts = [1.0, 1.0, 0.90, 0.75, 0.55, 0.35, 0.05]
    path = [V(0, 0, z0 + z * blade_len) for z in zs]
    b.tube(path, [(blade_w / 2 * w, thick / 2 * t) for w, t in zip(ws, ts)], segs=8, ref=V(0, 1, 0), mat=steel,
           sq=1.15, cap1=True, cap0=True)
    parts.append(b.finish(subsurf=0, bevel=0.0))
    g = Mesh(name + "_hilt")
    # Crossguard with flared, slightly down-curved quillons.
    n = 9
    pts, rr = [], []
    for i in range(n):
        u = i / (n - 1) * 2 - 1
        pts.append(V(u * guard_w / 2, 0, z0 - 0.012 + 0.018 * u * u))
        rr.append((0.012 + 0.006 * abs(u) ** 2 - 0.004 * (1 - abs(u)) * 0, 0.010 + 0.008 * (1 - abs(u))))
    g.tube(pts, rr, segs=8, ref=V(0, 1, 0), mat="Wpn_Brass", cap0=True, cap1=True, sq=2.6)
    # Leather grip with wrap ridges.
    gz0 = -grip_below
    rings = 15
    gp = [V(0, 0, gz0 + grip_len * i / (rings - 1)) for i in range(rings)]
    gr = [(0.0155 + 0.0018 * (i % 2) + 0.002 * math.sin(i / (rings - 1) * math.pi),
           0.0125 + 0.0018 * (i % 2) + 0.002 * math.sin(i / (rings - 1) * math.pi)) for i in range(rings)]
    g.tube(gp, gr, segs=10, ref=V(0, 1, 0), mat="Wpn_Leather")
    # Pommel.
    pz = gz0
    g.tube([V(0, 0, pz + 0.004), V(0, 0, pz - 0.008), V(0, 0, pz - 0.028), V(0, 0, pz - 0.046), V(0, 0, pz - 0.054)],
           [(0.014, 0.012), (0.026, 0.020), (0.030, 0.022), (0.020, 0.016), (0.006, 0.005)], segs=10, ref=V(0, 1, 0),
           mat="Wpn_Brass", cap1=True)
    parts.append(g.finish(subsurf=1))
    ob = lib.join(parts, name)
    lib.shade(ob, 35)
    return ob


def spear(name="Spear", length=2.1):
    m = Mesh(name)
    z0 = -0.75
    m.tube([V(0, 0, z0), V(0, 0, z0 + 0.01), V(0, 0, 0), V(0, 0, length + z0 - 0.26)], [0.012, 0.017, 0.016, 0.015],
           segs=10, mat="Wpn_Wood", cap0=True)
    zt = length + z0 - 0.28
    m.tube([V(0, 0, zt), V(0, 0, zt + 0.07), V(0, 0, zt + 0.09)], [0.020, 0.018, 0.012], segs=10, mat="Wpn_Steel")
    zs = [0.085, 0.12, 0.19, 0.30, 0.36]
    ws = [(0.010, 0.008), (0.034, 0.010), (0.030, 0.008), (0.012, 0.004), (0.001, 0.001)]
    m.tube([V(0, 0, zt + z) for z in zs], ws, segs=8, ref=V(0, 1, 0), mat="Wpn_Steel", sq=1.15, cap0=True, cap1=True)
    ob = m.finish(subsurf=1)
    lib.apply_modifiers(ob)
    lib.shade(ob, 35)
    return ob


def heater_shield(name="Shield_Heater", w=0.52, h=0.74, paint="Wpn_Paint"):
    m = Mesh(name)
    rows, cols = 15, 11
    grid, wg = [], []
    for r in range(rows):
        v = r / (rows - 1)
        t = max(0.0, (v - 0.30) / 0.70)
        hw = w / 2 * (1 - t ** 1.9) * (0.94 + 0.06 * min(1, v / 0.08))
        row = []
        for c in range(cols):
            u = c / (cols - 1) * 2 - 1
            x = u * max(hw, 0.004)
            bulge = 0.075 * (1 - (x / (w / 2)) ** 2) + 0.01 * (1 - (2 * v - 1) ** 2)
            row.append(V(x, h * 0.42 - v * h, bulge - 0.075))
        grid.append(row)
        wg.append([None] * cols)
    m.sheet([[V(-p.x, p.y, p.z) for p in row] for row in grid], wg, mat="Wpn_Wood", uv_scale=1.0)
    ob = m.finish(solidify=0.014, subsurf=1)
    md = ob.modifiers["Solid"]
    md.material_offset_rim = 1
    md.material_offset = 2
    ob.data.materials.append(lib.mat("Wpn_Iron"))
    ob.data.materials.append(lib.mat(paint))
    lib.apply_modifiers(ob)
    # Central boss and rivets.
    d = Mesh(name + "_boss")
    d.tube([V(0, 0.02, 0.0), V(0, 0.02, 0.022), V(0, 0.02, 0.045), V(0, 0.02, 0.052)], [0.070, 0.058, 0.030, 0.006],
           segs=14, ref=V(0, 1, 0), mat="Wpn_Iron", cap1=True)
    for x, y in ((-0.19, 0.24), (0.19, 0.24), (-0.16, -0.02), (0.16, -0.02), (0, -0.30), (0, 0.27)):
        z = 0.075 * (1 - (x / (w / 2)) ** 2) - 0.062
        d.tube([V(x, y, z), V(x, y, z + 0.008), V(x, y, z + 0.011)], [0.012, 0.009, 0.002], segs=8, ref=V(0, 1, 0),
               mat="Wpn_Iron", cap1=True)
    # Arm strap and grip on the back.
    d.tube([V(-0.06, 0.05, -0.085), V(0.0, 0.05, -0.115), V(0.06, 0.05, -0.085)], [(0.014, 0.004)] * 3, segs=6,
           ref=V(0, 1, 0), mat="Wpn_Leather")
    db = d.finish(subsurf=1)
    ob = lib.join([ob, db], name)
    lib.shade(ob, 40)
    return ob


def round_shield(name="Shield_Round", r=0.36):
    m = Mesh(name)
    zs = [0.0, 0.012, 0.03, 0.04]
    rs = [r, r * 0.8, r * 0.4, 0.075]
    m.tube([V(0, 0, z) for z in zs], rs, segs=28, ref=V(0, 1, 0), mat="Wpn_Wood")
    m.tube([V(0, 0, 0.04), V(0, 0, 0.068), V(0, 0, 0.09), V(0, 0, 0.097)], [0.078, 0.064, 0.032, 0.005], segs=28,
           ref=V(0, 1, 0), mat="Wpn_Iron", cap1=True)
    m.tube([V(0, 0, -0.014), V(0, 0, -0.016), V(0, 0, 0.006), V(0, 0, 0.012)], [r - 0.03, r + 0.006, r + 0.006, r - 0.03],
           segs=28, ref=V(0, 1, 0), mat="Wpn_Iron")
    m.tube([V(0, 0, -0.01), V(0, 0, -0.012)], [r - 0.02, 0.01], segs=28, ref=V(0, 1, 0), mat="Wpn_Wood")
    ob = m.finish(subsurf=1)
    lib.apply_modifiers(ob)
    lib.shade(ob, 40)
    return ob


def build_all():
    out = {
        "Sword_Long": sword("Sword_Long", 0.84, 0.050, 0.17, 0.085, 0.22),
        "Sword_Wayfarer": sword("Sword_Wayfarer", 0.74, 0.058, 0.15, 0.075, 0.17),
        "Sword_Great": sword("Sword_Great", 1.32, 0.092, 0.40, 0.33, 0.36, thick=0.016, steel="Wpn_DarkSteel"),
        "Spear": spear(),
        "Shield_Heater": heater_shield(),
        "Shield_Round": round_shield(),
    }
    for i, (k, o) in enumerate(out.items()):
        o.location = (2.0 + i * 0.7, 0, 1.0)
        print(k, lib.tri_count(o))
    return out


def attach_preview(arm, weapon, shield=None):
    """Bone-parent props for pose review, using the same axes Unity will see."""
    bones = arm.data.bones
    for ob, bn in ((weapon, "Weapon.R"), (shield, "Shield.L")):
        if ob is None:
            continue
        b = bones[bn]
        ob.parent = arm
        ob.parent_type = "BONE"
        ob.parent_bone = bn
        # Prop axes (X, Y, Z) -> bone axes: weapon Z=bone Y, Y=bone Z; shield Z=bone Y, Y=bone Z.
        rot = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0))).to_4x4()
        rot[0][0] = -1.0
        ob.matrix_parent_inverse = Matrix.Identity(4)
        ob.matrix_basis = Matrix.Translation((0, -b.length, 0)) @ rot
