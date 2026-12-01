"""Caer Varrow: curtain walls, gatehouse, causeway, courtyard and a hollow keep with a great hall and
throne room. Built from solids with boolean cuts so walls have real thickness and interiors are seamless.

Plan coordinates: x across, n = distance north of the gate threshold (Blender y = -n), z up.
Gameplay placement is exported as MK_* empties that the Unity scene builder turns into prefabs.
"""
import bpy, bmesh, math, os, sys, importlib
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)

PARTS = []      # (object, chunk, collide)
MARKERS = []


def P(x, n, z):
    return Vector((x, -n, z))


def sel(obs):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]


def obj_from_bm(name, bm, mat):
    me = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    me.materials.append(lib.mat(mat))
    return ob


def box(name, x0, x1, n0, n1, z0, z1, mat="Env_Wall"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(abs(x1 - x0), abs(n1 - n0), abs(z1 - z0)), verts=bm.verts)
    bmesh.ops.translate(bm, vec=P((x0 + x1) / 2, (n0 + n1) / 2, (z0 + z1) / 2), verts=bm.verts)
    return obj_from_bm(name, bm, mat)


def cyl(name, x, n, r0, r1, z0, z1, segs=28, mat="Env_Wall"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r0, radius2=max(r1, 0.001), depth=z1 - z0)
    bmesh.ops.translate(bm, vec=P(x, n, (z0 + z1) / 2), verts=bm.verts)
    return obj_from_bm(name, bm, mat)


def prism(name, profile, axis, a0, a1, mat="Env_Wall"):
    """Extrude a closed 2D profile. axis 'n': profile is (x, z); axis 'x': profile is (n, z)."""
    bm = bmesh.new()
    if axis == "n":
        vs = [bm.verts.new(P(u, a0, z)) for u, z in profile]
        vec = P(0, a1, 0) - P(0, a0, 0)
    else:
        vs = [bm.verts.new(P(a0, u, z)) for u, z in profile]
        vec = Vector((a1 - a0, 0, 0))
    f = bm.faces.new(vs)
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=vec, verts=[e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)])
    return obj_from_bm(name, bm, mat)


def arch_profile(c, w, base, spring, rise=0.75, segs=8):
    """Pointed arch outline centred on c; rise is apex height above the spring as a fraction of width."""
    apex = spring + w * rise
    amax = math.radians(64)
    left = []
    for i in range(1, segs):
        a = amax * i / segs
        left.append((c - w / 2 * (math.cos(a) - math.cos(amax)) / (1 - math.cos(amax)),
                     spring + (apex - spring) * math.sin(a) / math.sin(amax)))
    pts = [(c - w / 2, base), (c - w / 2, spring)] + left + [(c, apex)]
    pts += [(2 * c - x, z) for x, z in reversed(left)]
    pts += [(c + w / 2, spring), (c + w / 2, base)]
    return pts


def boolean(target, cutter, op="DIFFERENCE"):
    sel([target])
    md = target.modifiers.new("b", "BOOLEAN")
    md.operation = op
    md.object = cutter
    try:
        md.solver = "EXACT"
    except TypeError:
        pass
    bpy.ops.object.modifier_apply(modifier=md.name)
    bpy.data.objects.remove(cutter, do_unlink=True)


def add(ob, chunk, collide=True, bevel=0.05):
    ob["bevel"] = bevel
    PARTS.append((ob, chunk, collide))
    return ob


def marker(kind, x, n, z, yaw=0.0, scale=(1, 1, 1)):
    """yaw in degrees, 0 = facing north, positive = clockwise (as Unity sees it)."""
    e = bpy.data.objects.new("MK_%s" % kind, None)
    bpy.context.scene.collection.objects.link(e)
    e.empty_display_size = 0.5
    e.location = P(x, n, z)
    # Export mirrors X, which also mirrors this rotation, so the plan stays self-consistent in Unity.
    e.rotation_euler = (0, 0, math.radians(yaw))
    e.scale = scale
    MARKERS.append(e)
    return e


def merlons(chunk, x0, x1, n0, n1, z, along, w=1.5, gap=1.1, h=1.5, mat="Env_Blocks"):
    a0, a1 = (x0, x1) if along == "x" else (n0, n1)
    count = max(1, int((a1 - a0 + gap) / (w + gap)))
    pitch = (a1 - a0 - w) / max(1, count - 1) if count > 1 else 0
    for i in range(count):
        s = a0 + i * pitch
        if along == "x":
            add(box("merlon", s, s + w, n0, n1, z, z + h, mat), chunk, False, 0.06)
        else:
            add(box("merlon", x0, x1, s, s + w, z, z + h, mat), chunk, False, 0.06)


def wall(chunk, x0, x1, n0, n1, outer, height=13.0):
    """Curtain wall slab with plinth, wall-walk parapets, merlons and buttresses. outer: 's','n','w','e'."""
    add(box("wall", x0, x1, n0, n1, -2.0, height, "Env_Wall"), chunk)
    along = "x" if outer in "sn" else "n"
    t = 0.8
    if outer == "s":
        o = (x0, x1, n0 - 0.3, n0 + t - 0.3); i = (x0, x1, n1 - 0.5, n1); pl = (x0, x1, n0 - 0.7, n0 + 0.1)
    elif outer == "n":
        o = (x0, x1, n1 - t + 0.3, n1 + 0.3); i = (x0, x1, n0, n0 + 0.5); pl = (x0, x1, n1 - 0.1, n1 + 0.7)
    elif outer == "w":
        o = (x0 - 0.3, x0 + t - 0.3, n0, n1); i = (x1 - 0.5, x1, n0, n1); pl = (x0 - 0.7, x0 + 0.1, n0, n1)
    else:
        o = (x1 - t + 0.3, x1 + 0.3, n0, n1); i = (x0, x0 + 0.5, n0, n1); pl = (x1 - 0.1, x1 + 0.7, n0, n1)
    add(box("parapet", o[0], o[1], o[2], o[3], height - 0.4, height + 1.1, "Env_Blocks"), chunk, True, 0.06)
    add(box("parapet_in", i[0], i[1], i[2], i[3], height, height + 0.8, "Env_Blocks"), chunk, True, 0.06)
    add(box("plinth", pl[0], pl[1], pl[2], pl[3], -2.0, 2.2, "Env_Blocks"), chunk, False, 0.12)
    add(box("course", o[0] - (0.12 if outer in "w" else 0), o[1] + (0.12 if outer == "e" else 0),
            o[2] - (0.12 if outer == "s" else 0), o[3] + (0.12 if outer == "n" else 0), height - 0.75, height - 0.4, "Env_Blocks"), chunk, False, 0.05)
    merlons(chunk, o[0], o[1], o[2], o[3], height + 1.1, along)
    a0, a1 = (x0, x1) if along == "x" else (n0, n1)
    k = max(1, int((a1 - a0) / 13))
    for j in range(k):
        c = a0 + (j + 0.5) * (a1 - a0) / k
        if outer == "s":
            b = (c - 1.1, c + 1.1, n0 - 1.6, n0 + 0.2)
        elif outer == "n":
            b = (c - 1.1, c + 1.1, n1 - 0.2, n1 + 1.6)
        elif outer == "w":
            b = (x0 - 1.6, x0 + 0.2, c - 1.1, c + 1.1)
        else:
            b = (x1 - 0.2, x1 + 1.6, c - 1.1, c + 1.1)
        add(box("buttress", b[0], b[1], b[2], b[3], -2.0, 9.5, "Env_Blocks"), chunk, True, 0.1)
        add(box("buttress_cap", b[0] + 0.25 * (outer == "w"), b[1] - 0.25 * (outer == "e"), b[2] + 0.25 * (outer == "s"),
                b[3] - 0.25 * (outer == "n"), 9.5, 10.6, "Env_Blocks"), chunk, False, 0.1)


def tower(chunk, x, n, r, h, roof=True):
    add(cyl("tower_base", x, n, r + 1.3, r + 0.1, -3.0, 4.0, 28, "Env_Blocks"), chunk, True, 0.0)
    shaft = cyl("tower", x, n, r, r, 0.0, h, 28, "Env_Wall")
    for k in range(4):
        a = math.radians(45 + 90 * k)
        for zc in (h * 0.42, h * 0.72):
            cx, cn = x + math.cos(a) * r, n + math.sin(a) * r
            c = box("slit", cx - 0.9, cx + 0.9, cn - 0.9, cn + 0.9, zc - 1.1, zc + 1.1)
            c.data.transform(Matrix.Translation(P(cx, cn, zc)) @ Matrix.Rotation(-a, 4, "Z") @ Matrix.Scale(0.14, 4, (0, 1, 0)) @ Matrix.Translation(-P(cx, cn, zc)))
            boolean(shaft, c)
    add(shaft, chunk, True, 0.0)
    add(cyl("tower_corbel", x, n, r, r + 1.0, h - 1.4, h, 28, "Env_Blocks"), chunk, False, 0.0)
    add(cyl("tower_parapet", x, n, r + 1.0, r + 1.0, h, h + 1.3, 28, "Env_Blocks"), chunk, True, 0.0)
    count = 12
    for k in range(count):
        a = 2 * math.pi * k / count
        cx, cn = x + math.cos(a) * (r + 0.62), n + math.sin(a) * (r + 0.62)
        mrl = box("merlon", cx - 0.38, cx + 0.38, cn - 0.75, cn + 0.75, h + 1.3, h + 2.7, "Env_Blocks")
        mrl.data.transform(Matrix.Translation(P(cx, cn, 0)) @ Matrix.Rotation(-a, 4, "Z") @ Matrix.Translation(-P(cx, cn, 0)))
        add(mrl, chunk, False, 0.06)
    if roof:
        add(cyl("tower_drum", x, n, r - 1.2, r - 1.2, h, h + 3.0, 28, "Env_Wall"), chunk, False, 0.0)
        add(cyl("tower_roof", x, n, r - 0.5, 0.05, h + 3.0, h + 3.0 + r * 1.5, 28, "Env_Roof"), chunk, False, 0.0)
        add(cyl("tower_finial", x, n, 0.12, 0.02, h + 3.0 + r * 1.5 - 0.3, h + 5.2 + r * 1.5, 8, "Env_Iron"), chunk, False, 0.0)


def stairs(chunk, a0, a1, z0, z1, axis, b0, b1, mat="Env_Flagstone", steps=None):
    """Stepped solid rising from (a0, z0) to (a1, z1) along `axis`; b0..b1 is the width extent."""
    steps = steps or max(1, int(round(abs(z1 - z0) / 0.25)))
    da, dz = (a1 - a0) / steps, (z1 - z0) / steps
    prof = [(a0, z0 - 0.6)]
    for i in range(steps):
        prof += [(a0 + i * da, z0 + (i + 1) * dz), (a0 + (i + 1) * da, z0 + (i + 1) * dz)]
    prof += [(a1, z0 - 0.6)]
    vis = prism("stairs", prof, "x" if axis == "n" else "n", b0, b1, mat)
    add(vis, chunk, False, 0.02)
    ramp = prism("stairs_ramp", [(a0, z0 - 0.6), (a0, z0), (a1, z1), (a1, z0 - 0.6)], "x" if axis == "n" else "n", b0, b1, mat)
    ramp["col_only"] = True
    add(ramp, chunk, True, 0.0)


def pillar(chunk, x, n, z0, z1, r=1.15):
    add(box("pillar_plinth", x - r - 0.45, x + r + 0.45, n - r - 0.45, n + r + 0.45, z0, z0 + 0.7, "Env_Blocks"), chunk, True, 0.1)
    add(cyl("pillar_base", x, n, r + 0.3, r, z0 + 0.7, z0 + 1.3, 20, "Env_Blocks"), chunk, False, 0.0)
    add(cyl("pillar", x, n, r, r * 0.94, z0 + 1.3, z1 - 1.6, 20, "Env_Interior"), chunk, True, 0.0)
    add(cyl("pillar_cap", x, n, r * 0.94, r + 0.55, z1 - 1.6, z1 - 0.7, 20, "Env_Blocks"), chunk, False, 0.0)
    add(box("pillar_abacus", x - r - 0.7, x + r + 0.7, n - r - 0.7, n + r + 0.7, z1 - 0.7, z1, "Env_Blocks"), chunk, False, 0.08)


def banner(chunk, x, n, z_top, w, h, face):
    """Hanging cloth with a swallow-tail hem. face: 'x+', 'x-', 'n+', 'n-' is the direction it faces."""
    bm = bmesh.new()
    rows = 8
    grid = []
    for r in range(rows + 1):
        t = r / rows
        row = []
        for c in range(5):
            u = c / 4 - 0.5
            notch = 0.9 * (1 - abs(u) * 2) if r == rows else 0.0
            sway = 0.06 * math.sin(t * 5 + c) * t
            if face[0] == "x":
                row.append(bm.verts.new(P(x + sway, n + u * w, z_top - h * t + notch)))
            else:
                row.append(bm.verts.new(P(x + u * w, n + sway, z_top - h * t + notch)))
        grid.append(row)
    for r in range(rows):
        for c in range(4):
            bm.faces.new([grid[r][c], grid[r + 1][c], grid[r + 1][c + 1], grid[r][c + 1]])
    add(obj_from_bm("banner", bm, "Env_Banner"), chunk, False, 0.0)
    if face[0] == "x":
        add(box("banner_rod", x - 0.06, x + 0.06, n - w / 2 - 0.25, n + w / 2 + 0.25, z_top - 0.06, z_top + 0.06, "Env_Iron"), chunk, False, 0.0)
    else:
        add(box("banner_rod", x - w / 2 - 0.25, x + w / 2 + 0.25, n - 0.06, n + 0.06, z_top - 0.06, z_top + 0.06, "Env_Iron"), chunk, False, 0.0)


# ---------------------------------------------------------------- layout constants
HALF_W, DEPTH = 60.0, 140.0
KX, K0, K1, KZ = 28.0, 84.0, 178.0, 36.0     # keep half width, south/north faces, eaves height
FLOOR = 4.0
HALL = (87.0, 131.0)
THRONE = (134.0, 174.0)


def build_walls():
    wall("Walls", -56, -11, 0, 4, "s")
    wall("Walls", 11, 56, 0, 4, "s")
    wall("Walls", -60, -56, 6, 134, "w")
    wall("Walls", 56, 60, 6, 134, "e")
    wall("Walls", -56, -KX, 136, 140, "n")
    wall("Walls", KX, 56, 136, 140, "n")
    for sx in (-1, 1):
        tower("Towers", sx * 58, 2, 8.5, 26)
        tower("Towers", sx * 58, 138, 8.5, 26)
        tower("Towers", sx * 58, 70, 7.0, 22)
    # Rampart stair inside the south wall, east of the gate.
    stairs("Walls", 15, 43, 0, 13, "x", 4, 7.2, "Env_Blocks", 52)
    add(box("stair_landing", 43, 47, 4, 7.2, -0.6, 13, "Env_Blocks"), "Walls", True, 0.06)


def build_gatehouse():
    g = box("gatehouse", -11, 11, -5, 9, -2, 20, "Env_Wall")
    boolean(g, prism("cut", arch_profile(0, 7.0, -0.5, 5.6, 0.5), "n", -6, 10))
    add(g, "Gatehouse", True, 0.08)
    add(box("gate_plinth_l", -11.6, -3.4, -5.6, 9.4, -2, 1.4, "Env_Blocks"), "Gatehouse", False, 0.12)
    add(box("gate_plinth_r", 3.4, 11.6, -5.6, 9.4, -2, 1.4, "Env_Blocks"), "Gatehouse", False, 0.12)
    add(box("gate_course", -11.3, 11.3, -5.3, 9.3, 12.2, 12.8, "Env_Blocks"), "Gatehouse", False, 0.06)
    add(box("gate_parapet", -11.5, 11.5, -5.5, 9.5, 19.6, 21.0, "Env_Blocks"), "Gatehouse", False, 0.06)
    merlons("Gatehouse", -11.5, 11.5, -5.5, -4.6, 21.0, "x")
    merlons("Gatehouse", -11.5, 11.5, 8.6, 9.5, 21.0, "x")
    # Arch mouldings on both faces.
    for nn in (-5.25, 9.0):
        m = prism("gate_mould", arch_profile(0, 8.6, -0.5, 5.6, 0.5), "n", nn, nn + 0.25, "Env_Blocks")
        boolean(m, prism("cut", arch_profile(0, 7.0, -1.0, 5.6, 0.5), "n", nn - 1, nn + 1))
        add(m, "Gatehouse", False, 0.05)
    for sx in (-1, 1):
        tower("Gatehouse", sx * 13.5, -3.5, 6.5, 26)
    # Raised portcullis: an iron lattice hanging in the arch head.
    for i in range(9):
        add(box("port_v", -3.4 + i * 0.85 - 0.06, -3.4 + i * 0.85 + 0.06, 1.0, 1.14, 5.6, 10.0, "Env_Iron"), "Gatehouse", False, 0.0)
    for j in range(5):
        add(box("port_h", -3.5, 3.5, 0.98, 1.16, 5.9 + j * 0.9, 6.02 + j * 0.9, "Env_Iron"), "Gatehouse", False, 0.0)
    banner("Gatehouse", -7.2, -5.45, 18.5, 2.6, 9.0, "n-")
    banner("Gatehouse", 7.2, -5.45, 18.5, 2.6, 9.0, "n-")


def build_bridge():
    deck = box("bridge", -4.5, 4.5, -62, -5, -26, 0, "Env_Wall")
    for c in (-17, -33.5, -50):
        boolean(deck, prism("cut", arch_profile(c, 12.5, -40, -10.0, 0.55), "x", -6, 6))
    add(deck, "Bridge", True, 0.1)
    for sx in (-1, 1):
        add(box("bridge_parapet", sx * 4.5 - 0.35, sx * 4.5 + 0.35, -62, -5, 0, 1.15, "Env_Blocks"), "Bridge", True, 0.08)
        for k in range(9):
            nn = -8 - k * 6.5
            add(box("bridge_post", sx * 4.5 - 0.5, sx * 4.5 + 0.5, nn - 0.5, nn + 0.5, 0, 1.7, "Env_Blocks"), "Bridge", False, 0.1)
        add(box("bridge_course", sx * 4.5 - 0.2 + 0.25 * sx, sx * 4.5 + 0.2 + 0.25 * sx, -62, -5, -1.2, -0.7, "Env_Blocks"), "Bridge", False, 0.05)
    add(box("bridge_paving", -4.15, 4.15, -62, -5, 0.0, 0.06, "Env_Cobble"), "Bridge", False, 0.0)
    # Timber drawbridge leaf over the last span, with chains to the gatehouse.
    add(box("drawbridge", -3.3, 3.3, -14, -4.6, 0.06, 0.28, "Env_Planks"), "Bridge", False, 0.02)
    for k in range(5):
        add(box("draw_band", -3.4, 3.4, -13.4 + k * 2.1, -13.2 + k * 2.1, 0.27, 0.33, "Env_Iron"), "Bridge", False, 0.0)
    for sx in (-1, 1):
        a, b = P(sx * 3.0, -13.6, 0.3), P(sx * 3.0, -5.2, 11.5)
        m = lib.Mesh("chain")
        m.tube([a, a.lerp(b, 0.5) + Vector((0, 0, -0.7)), b], [0.07, 0.07, 0.07], segs=6, mat="Env_Iron")
        add(m.finish(subsurf=0), "Bridge", False, 0.0)


def build_courtyard():
    add(box("yard", -56, 56, 4, 136, -1.0, 0.0, "Env_Cobble"), "Courtyard", True, 0.0)
    add(box("yard_gate", -11, 11, -5, 4, -1.0, 0.0, "Env_Cobble"), "Courtyard", True, 0.0)
    # Keep podium and grand stair.
    add(box("podium", -32, 32, 76, K0 + 0.5, -1.0, FLOOR, "Env_Blocks"), "Courtyard", True, 0.1)
    add(box("podium_top", -31.6, 31.6, 76.4, K0, FLOOR, FLOOR + 0.05, "Env_Flagstone"), "Courtyard", False, 0.0)
    stairs("Courtyard", 66, 76, 0, FLOOR, "n", -11, 11, "Env_Flagstone", 16)
    for sx in (-1, 1):
        add(box("stair_cheek", sx * 11, sx * 13, 66, 76.4, -1, FLOOR + 1.0, "Env_Blocks"), "Courtyard", True, 0.1)
        add(box("stair_pedestal", sx * 12 - 1.4, sx * 12 + 1.4, 63.6, 66.4, -1, 1.6, "Env_Blocks"), "Courtyard", True, 0.1)
        marker("Brazier", sx * 12, 65, 1.6)
        marker("Prop_gothic_statue", sx * 16, 80, FLOOR + 0.05, 180)
    # Barracks: a closed stone range along the east wall.
    add(box("barracks", 34, 56, 38, 68, -1, 8.5, "Env_Wall"), "Courtyard", True, 0.08)
    add(prism("barracks_roof", [(33.2, 8.5), (45, 14.5), (56.8, 8.5)], "n", 37.2, 68.8, "Env_Roof"), "Courtyard", False, 0.03)
    add(box("barracks_door", 33.8, 34.05, 51, 53.6, 0, 3.6, "Env_Door"), "Courtyard", False, 0.03)
    for nn in (42, 46.5, 58, 62.5):
        add(box("barracks_win", 33.85, 34.05, nn, nn + 1.2, 3.6, 5.8, "Env_Planks"), "Courtyard", False, 0.03)
        add(box("barracks_sill", 33.6, 34.05, nn - 0.2, nn + 1.4, 3.3, 3.6, "Env_Blocks"), "Courtyard", False, 0.04)
    # Stable lean-to on the west side.
    for k in range(5):
        nn = 30 + k * 7.5
        add(box("stable_post", -44.3, -43.9, nn - 0.2, nn + 0.2, 0, 4.2, "Env_Beam"), "Courtyard", True, 0.03)
    add(prism("stable_roof", [(-56, 6.4), (-56, 6.7), (-43.2, 4.5), (-43.2, 4.2)], "n", 29, 61, "Env_Planks"), "Courtyard", False, 0.02)
    add(box("stable_beam", -44.4, -43.8, 29.6, 60.4, 4.0, 4.3, "Env_Beam"), "Courtyard", False, 0.03)
    # Well.
    w = cyl("well", -22, 46, 1.7, 1.7, 0, 1.0, 20, "Env_Blocks")
    boolean(w, cyl("cut", -22, 46, 1.25, 1.25, 0.2, 1.5, 20))
    add(w, "Courtyard", True, 0.06)
    for sx in (-1, 1):
        add(box("well_post", -22 + sx * 1.55 - 0.12, -22 + sx * 1.55 + 0.12, 45.88, 46.12, 1.0, 3.2, "Env_Beam"), "Courtyard", False, 0.02)
    add(box("well_beam", -23.8, -20.2, 45.9, 46.1, 3.1, 3.35, "Env_Beam"), "Courtyard", False, 0.02)


def build_keep():
    k = box("keep", -KX, KX, K0, K1, -2, KZ, "Env_Wall")
    hall = box("room", -25, 25, HALL[0], HALL[1], FLOOR, 18)
    boolean(k, hall)
    boolean(k, prism("vault", arch_profile(0, 18.0, 17.5, 18.0, 0.55, 10), "n", HALL[0], HALL[1]))
    boolean(k, box("room", -25, 25, THRONE[0], THRONE[1], FLOOR, 20))
    boolean(k, prism("vault", arch_profile(0, 26.0, 19.5, 20.0, 0.45, 10), "n", THRONE[0], THRONE[1]))
    # Doors: courtyard portal, inner door, and the reliquary behind the throne.
    boolean(k, prism("cut", arch_profile(0, 8.0, FLOOR, 10.0, 0.5), "n", K0 - 1, HALL[0] + 0.5))
    boolean(k, prism("cut", arch_profile(0, 6.0, FLOOR, 8.5, 0.5), "n", HALL[1] - 0.5, THRONE[0] + 0.5))
    boolean(k, box("cut", -4.5, 4.5, THRONE[1] - 0.5, THRONE[1] + 3.2, FLOOR, 9.5))
    # Lancet windows, east and west.
    for nn in (95.5, 102.5, 109.5, 116.5, 123.5, 141, 149, 157, 165):
        tall = nn > 132
        prof = arch_profile(nn, 1.7 if not tall else 2.1, 9.5, 14.5 if not tall else 16.0, 0.8)
        boolean(k, prism("cut", prof, "x", -KX - 1, -24))
        boolean(k, prism("cut", prof, "x", 24, KX + 1))
    # Great west-facing windows are matched by a triple lancet over the reliquary.
    for xc in (-9, 0, 9):
        boolean(k, prism("cut", arch_profile(xc, 2.6, 11.0, 19.0 if xc == 0 else 17.0, 0.8), "n", THRONE[1] - 1, K1 + 1))
    me = k.data
    for name in ("Env_Interior", "Env_Flagstone", "Env_Throne"):
        me.materials.append(lib.mat(name))
    for p in me.polygons:
        c = p.center
        n = -c.y
        inside = abs(c.x) < KX - 0.05 and K0 + 0.05 < n < K1 - 0.05 and -1.9 < c.z < KZ - 0.05
        if not inside:
            p.material_index = 0
        elif p.normal.z > 0.7:
            p.material_index = 3 if n > HALL[1] + 1.5 else 2
        else:
            p.material_index = 1
    add(k, "Keep", True, 0.06)
    # Exterior dressing.
    add(box("keep_plinth", -KX - 0.7, KX + 0.7, K0 - 0.7, K1 + 0.7, -2, 3.0, "Env_Blocks"), "KeepExterior", False, 0.15)
    plinth = PARTS[-1][0]
    boolean(plinth, box("cut", -5.2, 5.2, K0 - 2, K0 + 2, 0, 5))
    add(box("keep_course", -KX - 0.25, KX + 0.25, K0 - 0.25, K1 + 0.25, 21.5, 22.2, "Env_Blocks"), "KeepExterior", False, 0.06)
    add(box("keep_cornice", -KX - 0.5, KX + 0.5, K0 - 0.5, K1 + 0.5, KZ - 0.6, KZ + 0.2, "Env_Blocks"), "KeepExterior", False, 0.08)
    add(box("keep_parapet_s", -KX - 0.5, KX + 0.5, K0 - 0.5, K0 + 0.4, KZ + 0.2, KZ + 1.4, "Env_Blocks"), "KeepExterior", False, 0.06)
    add(box("keep_parapet_n", -KX - 0.5, KX + 0.5, K1 - 0.4, K1 + 0.5, KZ + 0.2, KZ + 1.4, "Env_Blocks"), "KeepExterior", False, 0.06)
    merlons("KeepExterior", -KX - 0.5, KX + 0.5, K0 - 0.5, K0 + 0.4, KZ + 1.4, "x", 1.8, 1.3, 1.7)
    merlons("KeepExterior", -KX - 0.5, KX + 0.5, K1 - 0.4, K1 + 0.5, KZ + 1.4, "x", 1.8, 1.3, 1.7)
    for sx in (-1, 1):
        add(box("keep_parapet_side", sx * KX - 0.45 + 0.5 * sx * 0, sx * KX + 0.45, K0, K1, KZ + 0.2, KZ + 1.4, "Env_Blocks"), "KeepExterior", False, 0.06)
        merlons("KeepExterior", sx * KX - 0.45, sx * KX + 0.45, K0 + 1, K1 - 1, KZ + 1.4, "n", 1.8, 1.3, 1.7)
        for nn in (92, 99, 106, 113, 120, 127.5, 137, 145, 153, 161, 169):
            add(box("keep_buttress", sx * KX + (0 if sx > 0 else -2.0), sx * KX + (2.0 if sx > 0 else 0), nn - 1.0, nn + 1.0, -2, 26, "Env_Blocks"), "KeepExterior", True, 0.12)
            add(box("keep_buttress_top", sx * KX + (0 if sx > 0 else -1.2), sx * KX + (1.2 if sx > 0 else 0), nn - 0.8, nn + 0.8, 26, 30.5, "Env_Blocks"), "KeepExterior", False, 0.12)
        tower("KeepExterior", sx * KX, K0, 4.6, 43)
        tower("KeepExterior", sx * KX, K1, 4.6, 43)
    add(prism("keep_roof", [(-KX + 0.6, KZ + 0.2), (0, KZ + 13), (KX - 0.6, KZ + 0.2)], "n", K0 + 0.8, K1 - 0.8, "Env_Roof"), "KeepExterior", False, 0.04)
    add(box("keep_ridge", -0.2, 0.2, K0 + 0.6, K1 - 0.6, KZ + 12.8, KZ + 13.3, "Env_Iron"), "KeepExterior", False, 0.0)
    # Portal surround and banners.
    m = prism("portal_mould", arch_profile(0, 10.4, FLOOR, 10.0, 0.5), "n", K0 - 0.45, K0, "Env_Blocks")
    boolean(m, prism("cut", arch_profile(0, 8.0, FLOOR - 1, 10.0, 0.5), "n", K0 - 2, K0 + 1))
    add(m, "KeepExterior", False, 0.06)
    banner("KeepExterior", -9.5, K0 - 0.6, 21.0, 3.2, 12.0, "n-")
    banner("KeepExterior", 9.5, K0 - 0.6, 21.0, 3.2, 12.0, "n-")


def build_interior():
    # Great hall: pillars under the vault springing, transverse ribs, aisle beams.
    rows = [92.5, 99.5, 106.5, 113.5, 120.5, 127.0]
    for nn in rows:
        for sx in (-1, 1):
            pillar("Hall", sx * 9.9, nn, FLOOR, 18.0)
            marker("Torch", sx * 8.6, nn, FLOOR + 5.2, 90 * sx)
            banner("Hall", sx * 8.55, nn, 15.0, 1.8, 6.5, "x-" if sx > 0 else "x+")
        rib = prism("rib", arch_profile(0, 18.0, 17.5, 18.0, 0.55, 10), "n", nn - 0.45, nn + 0.45, "Env_Blocks")
        boolean(rib, prism("cut", arch_profile(0, 16.6, 16.0, 18.0, 0.55, 10), "n", nn - 1, nn + 1))
        add(rib, "Hall", False, 0.05)
        for sx in (-1, 1):
            add(box("aisle_beam", sx * 11 + (0 if sx > 0 else -14), sx * 11 + (14 if sx > 0 else 0), nn - 0.3, nn + 0.3, 17.2, 18.0, "Env_Beam"), "Hall", False, 0.04)
    for nn in (96, 103, 110, 117, 124):
        marker("Chandelier", 0, nn, 14.0)
    # Long tables and benches in the aisles; clutter comes from Poly Haven props.
    for sx in (-1, 1):
        for nn in (97, 109, 121):
            marker("Prop_WoodenTable_01", sx * 17.5, nn, FLOOR, 90)
            marker("Prop_wooden_stool_01", sx * 16.2, nn - 0.6, FLOOR, 20)
            marker("Prop_wooden_stool_01", sx * 18.8, nn + 0.5, FLOOR, 200)
            marker("Prop_brass_candleholders_c", sx * 17.5, nn, FLOOR + 0.56, 30)
        marker("Brazier", sx * 6.5, 89.5, FLOOR)
        marker("Brazier", sx * 6.5, 128.5, FLOOR)
        marker("Prop_GothicCabinet_01", sx * 24.0, 104, FLOOR, -90 * sx)
        marker("Prop_wine_barrel_01", sx * 23.5, 90, FLOOR, 40)
        marker("Prop_Barrel_01", sx * 22.6, 91.2, FLOOR, 10)
        marker("Prop_wooden_crate_01", sx * 23.3, 126.5, FLOOR, 15)
    # Carpet strip down the nave.
    add(box("carpet", -2.4, 2.4, HALL[0] + 1, HALL[1] - 1.5, FLOOR, FLOOR + 0.03, "Env_Banner"), "Hall", False, 0.0)
    # Throne room: wall pillars, dais and throne.
    for nn in (139, 147, 155, 163, 171):
        for sx in (-1, 1):
            pillar("Throne", sx * 13.9, nn, FLOOR, 20.0, 1.25)
            if nn < 170:
                marker("Brazier", sx * 11.4, nn + 4, FLOOR)
        rib = prism("rib", arch_profile(0, 26.0, 19.5, 20.0, 0.45, 10), "n", nn - 0.5, nn + 0.5, "Env_Blocks")
        boolean(rib, prism("cut", arch_profile(0, 24.4, 18.0, 20.0, 0.45, 10), "n", nn - 1, nn + 1))
        add(rib, "Throne", False, 0.05)
    for i, (hw, n0, top) in enumerate(((9.0, 162.0, 0.35), (7.6, 163.2, 0.7), (6.2, 164.4, 1.05))):
        add(box("dais", -hw, hw, n0, THRONE[1], FLOOR, FLOOR + top, "Env_Blocks"), "Throne", True, 0.06)
    tz = FLOOR + 1.05
    add(box("throne_seat", -1.3, 1.3, 169.0, 171.4, tz, tz + 1.3, "Env_DarkStone"), "Throne", True, 0.08)
    add(prism("throne_back", [(-1.6, tz), (-1.6, tz + 6.2), (0, tz + 8.4), (1.6, tz + 6.2), (1.6, tz)], "n", 171.2, 172.2, "Env_DarkStone"), "Throne", True, 0.1)
    for sx in (-1, 1):
        add(box("throne_arm", sx * 1.3 + (0 if sx > 0 else -0.6), sx * 1.3 + (0.6 if sx > 0 else 0), 168.8, 171.4, tz, tz + 2.2, "Env_DarkStone"), "Throne", True, 0.08)
        add(prism("throne_wing", [(sx * 1.9 - 0.45, tz), (sx * 1.9 - 0.45, tz + 4.2), (sx * 1.9, tz + 5.6), (sx * 1.9 + 0.45, tz + 4.2), (sx * 1.9 + 0.45, tz)], "n", 171.3, 172.1, "Env_DarkStone"), "Throne", False, 0.08)
        banner("Throne", sx * 6.5, THRONE[1] - 0.25, 17.5, 3.0, 10.0, "n-")
    add(box("throne_carpet", -2.2, 2.2, THRONE[0] + 1, 162.0, FLOOR, FLOOR + 0.03, "Env_Banner"), "Throne", False, 0.0)


def build_markers():
    # Rest sites.
    marker("Wayfire_Varrow Causeway", 6, -78, 0, 200)
    marker("Wayfire_Outer Bailey", -18, 20, 0, 120)
    # Garrison.
    marker("Soldier", -3, -2, 0, 180)
    marker("Spearman", 3, 1, 0, 180)
    marker("Soldier", -26, 34, 0, 150)
    marker("Spearman", -18, 40, 0, 200)
    marker("Soldier", 22, 30, 0, 250)
    marker("Soldier", 26, 54, 0, 270)
    marker("Guard", 0, 58, 0, 180)
    marker("Guard", -8, 79, FLOOR, 180)
    marker("Guard", 8, 79, FLOOR, 180)
    marker("Spearman", 38, 5.5, 13, 270)
    marker("Guard", -17, 100, FLOOR, 110)
    marker("Guard", 17, 112, FLOOR, 250)
    marker("Captain", 0, 122, FLOOR, 180)
    marker("Boss", 0, 160.5, FLOOR, 180)
    # Doors, gates and triggers.
    marker("Door_Inner", 0, HALL[1] + 1.5, FLOOR, 0)
    marker("Gate_Reward", 0, THRONE[1] + 0.2, FLOOR, 0)
    marker("Trigger_Boss", 0, THRONE[0] + 9, FLOOR + 3, 0, (44, 8, 6))
    marker("CamShot", 5.5, 151, FLOOR + 2.2, 28)
    marker("CamShot", -3.0, 154.5, FLOOR + 4.8, -18)
    marker("Area_Caer Varrow", 0, 2, 3, 0, (10, 10, 8))
    marker("Area_The Great Hall", 0, HALL[0] + 3, FLOOR + 3, 0, (10, 6, 8))
    marker("Interior", 0, (HALL[0] + THRONE[1]) / 2, 14, 0, (50, 90, 24))
    marker("NoMount", 0, 80, FLOOR + 2, 0, (26, 8, 6))
    # Loot.
    marker("Chest_charm_vigor+ember_shard", 0, THRONE[1] + 2.0, FLOOR, 180)
    marker("Chest_tonic_gale+herb_moorwort", 45, 5.6, 13, 270)
    marker("Chest_shield_kite", -50, 126, 0, 135)
    marker("Pickup_sword_estoc", 23.5, 118, FLOOR + 0.4, 0)
    marker("Pickup_ember_shard", -22, 47.6, 0.5, 0)
    marker("Pickup_herb_moorwort", -46, 36, 0.4, 0)
    # Courtyard dressing.
    for x, n, yaw in ((-40, 12, 20), (-38.4, 13.2, 80), (-41, 14.2, 140), (30, 10, 10), (31.6, 11, 60), (-48, 70, 0), (-46.6, 71.4, 45),
                      (20, 72, 30), (48, 100, 0), (-30, 110, 15)):
        marker("Prop_Barrel_01", x, n, 0, yaw)
    for x, n, yaw in ((-36.5, 11, 10), (28, 12.4, 70), (-50, 72.4, 30), (46, 102, 20), (-28, 112, 60), (-48, 46, 0)):
        marker("Prop_wooden_crate_02", x, n, 0, yaw)
    for x, n, yaw in ((-37, 12.4, 40), (47.5, 100.2, 80), (-29.5, 108.6, 5)):
        marker("Prop_wooden_crate_01", x, n, 0, yaw)
    marker("Prop_wooden_bucket_01", -20.2, 47.2, 0, 30)
    marker("Prop_wine_barrel_01", -52, 34, 0, 90)
    marker("Prop_wine_barrel_01", -52, 37, 0, 90)
    for x, n in ((-9, 12), (9, 12), (-30, 60), (30, 74), (-52, 100), (52, 90), (-14, 74), (14, 74)):
        marker("Brazier", x, n, 0)
    for x in (-40, -25, 25, 40):
        marker("Torch", x, 4.0, 4.2, 0)
    for n in (25, 50, 95, 120):
        marker("Torch", -56, n, 4.2, 90)
        marker("Torch", 56, n, 4.2, -90)
    marker("Torch", -3.5, 2, 3.6, 90)
    marker("Torch", 3.5, 2, 3.6, -90)


def box_uv(ob):
    """Metre-scaled box projection so every wall shares the same texel density."""
    me = ob.data
    layer = me.uv_layers[0] if len(me.uv_layers) else me.uv_layers.new(name="UVMap")
    me.uv_layers.active = layer
    uv = layer.data
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            if ax == 0:
                uv[li].uv = (co.y, co.z)
            elif ax == 1:
                uv[li].uv = (co.x, co.z)
            else:
                uv[li].uv = (co.x, co.y)


def finish():
    chunks = {}
    for ob, chunk, collide in PARTS:
        chunks.setdefault(chunk, []).append((ob, collide))
    out = []
    for chunk, items in chunks.items():
        cols = []
        for ob, collide in items:
            if collide:
                sel([ob])
                bpy.ops.object.duplicate()
                cols.append(bpy.context.view_layer.objects.active)
        vis = [ob for ob, _ in items if not ob.get("col_only")]
        for ob in [o for o, _ in items if o.get("col_only")]:
            bpy.data.objects.remove(ob, do_unlink=True)
        for ob in vis:
            w = ob.get("bevel", 0.0)
            if w > 0:
                sel([ob])
                md = ob.modifiers.new("Bevel", "BEVEL")
                md.width = w
                md.segments = 2
                md.limit_method = "ANGLE"
                md.angle_limit = math.radians(40)
                md.harden_normals = False
                try:
                    bpy.ops.object.modifier_apply(modifier=md.name)
                except RuntimeError:
                    ob.modifiers.remove(md)
        sel(vis)
        if len(vis) > 1:
            bpy.ops.object.join()
        v = bpy.context.view_layer.objects.active
        v.name = "Castle_" + chunk
        box_uv(v)
        lib.shade(v, 38)
        out.append(v)
        if cols:
            sel(cols)
            if len(cols) > 1:
                bpy.ops.object.join()
            c = bpy.context.view_layer.objects.active
            c.name = "Castle_" + chunk + "_COL"
            c.data.materials.clear()
            out.append(c)
        print(chunk, "tris", lib.tri_count(v), "col", lib.tri_count(bpy.context.view_layer.objects.active) if cols else 0)
    return out


def build(export=True):
    lib.clear_scene()
    PARTS.clear()
    MARKERS.clear()
    build_walls()
    build_gatehouse()
    build_bridge()
    build_courtyard()
    build_keep()
    build_interior()
    build_markers()
    objs = finish()
    if export:
        lib.export_fbx(os.path.join(lib.EXPORT, "Environment", "Castle.fbx"), objs + MARKERS, static=True)
    return objs
