"""Horse: lofted proxy -> voxel-fused body, tack, rig and gait clips. Faces -Y, Z up."""
import bpy, bmesh, math, sys, importlib, json, os
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)
from lib import V, Mesh

X = 0.20
FL = dict(sh=V(X, -0.56, 1.26), el=V(X, -0.44, 0.98), kn=V(X, -0.52, 0.53), fe=V(X, -0.52, 0.20), hf=V(X, -0.585, 0.06),
          tip=V(X, -0.66, 0.0))
HL = dict(sh=V(X, 0.60, 1.27), el=V(X, 0.40, 0.97), kn=V(X, 0.76, 0.57), fe=V(X, 0.70, 0.20), hf=V(X, 0.635, 0.06),
          tip=V(X, 0.56, 0.0))
SPINE = [("Pelvis", V(0, 0.66, 1.34), V(0, 0.30, 1.30)), ("Spine1", V(0, 0.30, 1.30), V(0, -0.10, 1.28)),
         ("Spine2", V(0, -0.10, 1.28), V(0, -0.46, 1.30)), ("Chest", V(0, -0.46, 1.30), V(0, -0.70, 1.36))]
NECK = [("Neck1", V(0, -0.64, 1.42), V(0, -0.82, 1.72)), ("Neck2", V(0, -0.82, 1.72), V(0, -0.99, 2.00)),
        ("Head", V(0, -0.99, 2.00), V(0, -1.47, 1.66))]
LEG_BONES = ["Upper", "Fore", "Cannon", "Pastern", "Hoof"]


def m(v):
    return V(-v.x, v.y, v.z)


def build_armature():
    arm = bpy.data.armatures.new("HorseArmature")
    ob = bpy.data.objects.new("Armature", arm)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.edit_bones

    def bone(n, h, t, p=None, deform=True):
        b = eb.new(n)
        b.head, b.tail, b.use_deform = h, t, deform
        if p:
            b.parent = eb[p]
        return b

    bone("Root", V(0, 0, 0), V(0, 0, 0.15), deform=False)
    prev = "Root"
    for n, h, t in SPINE:
        bone(n, h, t, prev)
        prev = n
    prev = "Chest"
    for n, h, t in NECK:
        bone(n, h, t, prev)
        prev = n
    for tag, J, parent in (("F", FL, "Chest"), ("H", HL, "Pelvis")):
        for s, f in ((".L", lambda v: v), (".R", m)):
            keys = ["sh", "el", "kn", "fe", "hf", "tip"]
            prev = parent
            for i, bn in enumerate(LEG_BONES):
                n = "%s%s%s" % (tag, bn, s)
                bone(n, f(J[keys[i]]), f(J[keys[i + 1]]), prev)
                prev = n
    prev = "Pelvis"
    pts = [V(0, 0.86, 1.40), V(0, 1.00, 1.30), V(0, 1.08, 1.08), V(0, 1.10, 0.84), V(0, 1.10, 0.58)]
    for i in range(4):
        bone("Tail%d" % (i + 1), pts[i], pts[i + 1], prev)
        prev = "Tail%d" % (i + 1)
    for i, (y, z) in enumerate(((-0.70, 1.62), (-0.80, 1.80), (-0.90, 1.96))):
        bone("Mane%dA" % (i + 1), V(0, y, z), V(-0.10, y + 0.02, z - 0.16), "Neck1" if i == 0 else "Neck2")
        bone("Mane%dB" % (i + 1), V(-0.10, y + 0.02, z - 0.16), V(-0.14, y + 0.03, z - 0.34), "Mane%dA" % (i + 1))
    sb = bone("Seat", V(0, -0.14, 1.50), V(0, -0.14, 1.70), "Spine2")
    bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def lerp(a, b, t):
    return a + (b - a) * t


def spine_w(y):
    """Blend along the back by longitudinal position."""
    stops = [(0.70, "Pelvis"), (0.30, "Spine1"), (-0.10, "Spine2"), (-0.50, "Chest")]
    if y >= stops[0][0]:
        return {"Pelvis": 1}
    if y <= stops[-1][0]:
        return {"Chest": 1}
    for i in range(len(stops) - 1):
        a, b = stops[i], stops[i + 1]
        if b[0] <= y <= a[0]:
            t = (a[0] - y) / (a[0] - b[0])
            return {a[1]: 1 - t, b[1]: t}


def build_proxy():
    """Smooth organic body as overlapping tubes; fused later by voxel remesh."""
    p = Mesh("Horse_proxy")
    body = [(0.95, 1.30, .09, .11), (0.84, 1.31, .22, .25), (0.62, 1.28, .295, .32), (0.36, 1.23, .30, .32),
            (0.06, 1.20, .325, .335), (-0.24, 1.20, .33, .36), (-0.48, 1.24, .30, .385), (-0.70, 1.27, .235, .33),
            (-0.83, 1.30, .13, .21)]
    p.tube([V(0, y, z) for y, z, _, _ in body], [(rx, rz) for _, _, rx, rz in body], segs=20, ref=V(0, 0, 1),
           w=[spine_w(y) for y, _, _, _ in body], mat="Horse_Coat", cap0=True, cap1=True, sq=2.25)
    neck = [(V(0, -0.60, 1.36), .175, .31, {"Chest": 1}), (V(0, -0.70, 1.52), .15, .27, {"Chest": .5, "Neck1": .5}),
            (V(0, -0.80, 1.70), .12, .21, {"Neck1": 1}), (V(0, -0.90, 1.87), .10, .17, {"Neck1": .3, "Neck2": .7}),
            (V(0, -0.98, 2.00), .092, .145, {"Neck2": .6, "Head": .4}), (V(0, -1.02, 2.06), .08, .12, {"Head": 1})]
    p.tube([n[0] for n in neck], [(n[1], n[2]) for n in neck], segs=14, ref=V(0, 0.85, 0.52), w=[n[3] for n in neck],
           mat="Horse_Coat", cap1=True)
    head = [(V(0, -0.93, 2.04), .085, .12), (V(0, -1.02, 2.01), .105, .145), (V(0, -1.13, 1.94), .100, .135),
            (V(0, -1.26, 1.84), .075, .105), (V(0, -1.38, 1.75), .066, .088), (V(0, -1.47, 1.68), .062, .078),
            (V(0, -1.51, 1.65), .040, .050)]
    p.tube([h[0] for h in head], [(h[1], h[2]) for h in head], segs=14, ref=V(0, -0.62, 0.78), w={"Head": 1},
           mat="Horse_Coat", cap0=True, cap1=True, sq=2.3)
    for sx in (1, -1):
        base = V(sx * 0.065, -0.99, 2.10)
        p.tube([base, base + V(sx * 0.02, -0.01, 0.07), base + V(sx * 0.03, -0.02, 0.13)],
               [(.034, .022), (.028, .016), (.004, .003)], segs=8, ref=V(0, -1, 0), w={"Head": 1}, mat="Horse_Coat")
    for tag, J, par in (("F", FL, "Chest"), ("H", HL, "Pelvis")):
        for s, f in ((".L", lambda v: v), (".R", m)):
            if tag == "F":
                pts = [(J["sh"] + V(-0.03, 0.0, 0.12), .10, .17, {par: 1}), (J["sh"], .095, .15, {par: .5, "FUpper" + s: .5}),
                       (J["el"], .085, .115, {"FUpper" + s: .5, "FFore" + s: .5}),
                       (lerp(J["el"], J["kn"], .5), .058, .075, {"FFore" + s: 1}),
                       (J["kn"] + V(0, 0, .04), .050, .056, {"FFore" + s: .7, "FCannon" + s: .3}),
                       (J["kn"] + V(0, 0, -.05), .042, .048, {"FCannon" + s: 1}),
                       (lerp(J["kn"], J["fe"], .6), .033, .038, {"FCannon" + s: 1}),
                       (J["fe"], .043, .050, {"FCannon" + s: .5, "FPastern" + s: .5}),
                       (lerp(J["fe"], J["hf"], .6), .036, .042, {"FPastern" + s: 1}),
                       (J["hf"], .050, .056, {"FPastern" + s: .3, "FHoof" + s: .7}),
                       (J["tip"] + V(0, 0.045, 0.0), .062, .074, {"FHoof" + s: 1})]
            else:
                pts = [(J["sh"] + V(-0.04, -0.02, 0.10), .13, .24, {par: 1}), (J["sh"], .125, .22, {par: .5, "HUpper" + s: .5}),
                       (J["el"], .105, .16, {"HUpper" + s: .5, "HFore" + s: .5}),
                       (lerp(J["el"], J["kn"], .5), .066, .092, {"HFore" + s: 1}),
                       (J["kn"] + V(0, -.02, .04), .050, .066, {"HFore" + s: .6, "HCannon" + s: .4}),
                       (J["kn"] + V(0, -.01, -.06), .040, .050, {"HCannon" + s: 1}),
                       (lerp(J["kn"], J["fe"], .6), .034, .040, {"HCannon" + s: 1}),
                       (J["fe"], .044, .050, {"HCannon" + s: .5, "HPastern" + s: .5}),
                       (lerp(J["fe"], J["hf"], .6), .037, .042, {"HPastern" + s: 1}),
                       (J["hf"], .050, .056, {"HPastern" + s: .3, "HHoof" + s: .7}),
                       (J["tip"] + V(0, 0.045, 0.0), .062, .074, {"HHoof" + s: 1})]
            p.tube([f(q[0]) for q in pts], [(q[1], q[2]) for q in pts], segs=12, ref=V(0, -1, 0), w=[q[3] for q in pts],
                   mat="Horse_Coat", cap0=True, cap1=True)
    return p.finish(subsurf=2)


def fuse(proxy, tris=22000):
    lib.apply_modifiers(proxy)
    for o in bpy.context.selected_objects:
        o.select_set(False)
    proxy.select_set(True)
    bpy.context.view_layer.objects.active = proxy
    bpy.ops.object.duplicate()
    body = bpy.context.view_layer.objects.active
    body.name = "Horse_Body"
    md = body.modifiers.new("Remesh", "REMESH")
    md.mode = "VOXEL"
    md.voxel_size = 0.014
    md.use_smooth_shade = True
    bpy.ops.object.modifier_apply(modifier=md.name)
    md = body.modifiers.new("Smooth", "LAPLACIANSMOOTH")
    md.lambda_factor = 0.9
    md.iterations = 4
    md.use_volume_preserve = True
    bpy.ops.object.modifier_apply(modifier=md.name)
    md = body.modifiers.new("Decimate", "DECIMATE")
    md.ratio = min(1.0, tris / max(1, lib.tri_count(body)))
    bpy.ops.object.modifier_apply(modifier=md.name)
    body.vertex_groups.clear()
    md = body.modifiers.new("Transfer", "DATA_TRANSFER")
    md.object = proxy
    md.use_vert_data = True
    md.data_types_verts = {"VGROUP_WEIGHTS"}
    md.vert_mapping = "POLYINTERP_NEAREST"
    bpy.ops.object.datalayout_transfer(modifier=md.name)
    bpy.ops.object.modifier_apply(modifier=md.name)
    # Metre-scaled UVs so the coat texture keeps the shared texel density.
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.003)
    bpy.ops.object.mode_set(mode="OBJECT")
    me = body.data
    area3d = sum(p.area for p in me.polygons)
    uv = me.uv_layers.active.data
    area_uv = 0.0
    for p in me.polygons:
        pts = [uv[i].uv for i in p.loop_indices]
        for i in range(1, len(pts) - 1):
            a, b = pts[i] - pts[0], pts[i + 1] - pts[0]
            area_uv += abs(a.x * b.y - a.y * b.x) * 0.5
    k = math.sqrt(area3d / max(area_uv, 1e-9))
    for l in uv:
        l.uv = l.uv * k
    # Dark points: lower legs and muzzle use the darker coat.
    me.materials.clear()
    me.materials.append(lib.mat("Horse_Coat"))
    me.materials.append(lib.mat("Horse_CoatDark"))
    for p in me.polygons:
        c = p.center
        p.material_index = 1 if (c.z < 0.50 or (c.y < -1.36 and c.z < 1.80)) else 0
        p.use_smooth = True
    bpy.data.objects.remove(proxy, do_unlink=True)
    return body


def build_tack():
    t = Mesh("Horse_tack")
    bw = lambda y: spine_w(y)

    def body_r(y):
        prof = [(0.36, 1.23, .30, .32), (0.06, 1.20, .325, .335), (-0.24, 1.20, .33, .36), (-0.48, 1.24, .30, .385)]
        for i in range(len(prof) - 1):
            a, b = prof[i], prof[i + 1]
            if b[0] <= y <= a[0]:
                u = (a[0] - y) / (a[0] - b[0])
                return lerp(a[1], b[1], u), lerp(a[2], b[2], u), lerp(a[3], b[3], u)
        return prof[0][1:] if y > prof[0][0] else prof[-1][1:]
    # Saddle cloth, then saddle with pommel and cantle.
    ys = [0.26, 0.10, -0.10, -0.30, -0.40]
    t.tube([V(0, y, body_r(y)[0]) for y in ys], [(body_r(y)[1] + .012, body_r(y)[2] + .012) for y in ys], segs=18,
           ref=V(0, 0, 1), w=[bw(y) for y in ys], mat="Horse_Cloth", arc=(-8, 188), sq=2.25)
    ys = [0.20, 0.12, 0.0, -0.14, -0.26, -0.33]
    lift = [.085, .045, .028, .030, .060, .075]
    t.tube([V(0, y, body_r(y)[0]) for y in ys], [(body_r(y)[1] + .022 - .02 * (i in (0, 5)), body_r(y)[2] + lift[i]) for i, y in enumerate(ys)],
           segs=16, ref=V(0, 0, 1), w=[bw(y) for y in ys], mat="Horse_Leather", arc=(22, 158), sq=2.2)
    # Girth.
    gy = -0.36
    t.tube([V(0, gy + .035, body_r(gy)[0]), V(0, gy, body_r(gy)[0]), V(0, gy - .035, body_r(gy)[0])],
           [(body_r(gy)[1] + .008, body_r(gy)[2] + .008), (body_r(gy)[1] + .014, body_r(gy)[2] + .014),
            (body_r(gy)[1] + .008, body_r(gy)[2] + .008)], segs=20, ref=V(0, 0, 1), w=bw(gy), mat="Horse_Leather", sq=2.25)
    for sx in (1, -1):
        # Stirrup leather and iron.
        a = V(sx * 0.31, -0.14, 1.36)
        b = V(sx * 0.36, -0.20, 0.86)
        t.tube([a, lerp(a, b, .5), b], [(.004, .016)] * 3, segs=6, ref=V(0, -1, 0), w=bw(-0.14), mat="Horse_Leather")
        n = 12
        ring = [b + V(0, math.cos(i / n * math.tau) * .055, -.05 + math.sin(i / n * math.tau) * .05) for i in range(n + 1)]
        t.tube(ring, [.007] * (n + 1), segs=6, ref=V(1, 0, 0), w=bw(-0.14), mat="Horse_Iron")
        # Reins from bit to pommel.
        bit = V(sx * 0.07, -1.40, 1.72)
        hand = V(sx * 0.10, -0.42, 1.60)
        mid = lerp(bit, hand, .5) + V(sx * 0.08, 0, -0.16)
        pts = [bit, lerp(bit, mid, .5) + V(0, 0, -.03), mid, lerp(mid, hand, .5) + V(0, 0, -.03), hand]
        ws = [{"Head": 1}, {"Head": .6, "Neck2": .4}, {"Neck1": .6, "Chest": .4}, {"Chest": .5, "Spine2": .5}, {"Spine2": 1}]
        t.tube(pts, [(.003, .009)] * 5, segs=6, ref=V(0, 0, 1), w=ws, mat="Horse_Leather")
    # Bridle bands.
    for c, rx, rz, ref in ((V(0, -1.40, 1.735), .072, .094, V(0, -0.62, 0.78)), (V(0, -1.10, 1.965), .108, .148, V(0, -0.62, 0.78))):
        d = V(0, -0.78, -0.62) * 0.012
        t.tube([c - d, c, c + d], [(rx, rz), (rx + .004, rz + .004), (rx, rz)], segs=14, ref=ref, w={"Head": 1},
               mat="Horse_Leather", sq=2.3)
    for sx in (1, -1):
        a, b = V(sx * 0.074, -1.40, 1.74), V(sx * 0.108, -1.10, 1.97)
        t.tube([a, lerp(a, b, .5) + V(sx * .01, 0, 0), b], [(.003, .010)] * 3, segs=6, ref=V(0, -0.62, 0.78), w={"Head": 1},
               mat="Horse_Leather")
        e = V(sx * 0.098, -1.09, 1.99)
        t.tube([e + V(sx * -.01, 0, 0), e + V(sx * .012, 0, 0), e + V(sx * .02, 0, 0)], [.024, .020, .004], segs=10,
               ref=V(0, 0, 1), w={"Head": 1}, mat="Horse_Eye", cap1=True)
    tack = t.finish(solidify=0.006, subsurf=1)
    # Tail as a tapered volume of hair; mane and forelock as alpha cards.
    h = Mesh("Horse_hair")
    tp = [V(0, 0.90, 1.38), V(0, 1.00, 1.31), V(0, 1.08, 1.10), V(0, 1.10, 0.86), V(0, 1.10, 0.62), V(0, 1.09, 0.46)]
    tr = [(.045, .05), (.06, .065), (.085, .08), (.095, .085), (.075, .07), (.02, .02)]
    tw = [{"Pelvis": .5, "Tail1": .5}, {"Tail1": 1}, {"Tail2": 1}, {"Tail3": 1}, {"Tail4": 1}, {"Tail4": 1}]
    h.tube(tp, tr, segs=10, ref=V(0, 1, 0), w=tw, mat="Horse_Tail", cap0=True, cap1=True)
    crest = [(V(0, -0.64, 1.60), "Neck1", "Mane1A"), (V(0, -0.72, 1.72), "Neck1", "Mane1A"), (V(0, -0.80, 1.84), "Neck2", "Mane2A"),
             (V(0, -0.88, 1.96), "Neck2", "Mane3A"), (V(0, -0.96, 2.08), "Head", "Mane3A"), (V(0, -1.00, 2.13), "Head", "Mane3A")]
    for layer, (side, drop) in enumerate(((-0.13, 0.34), (-0.10, 0.27), (0.03, 0.12))):
        grid, wg = [], []
        for r in range(4):
            f = r / 3
            row, wr = [], []
            for c, (pt, nb, mb) in enumerate(crest):
                row.append(pt + V(side * f + 0.004 * layer, 0.03 * f, -drop * f + 0.015 * math.sin(c * 2.3 + layer)))
                wr.append({nb: 1} if r == 0 else {nb: 1 - f * 0.8, mb: f * 0.5, mb[:-1] + "B": f * 0.3})
            grid.append(row)
            wg.append(wr)
        h.sheet(grid, wg, mat="Horse_Mane", uv_scale=1.0)
    hair = h.finish(subsurf=1)
    ob = lib.join([tack, hair], "Horse_Tack")
    lib.shade(ob, 45)
    return ob


# ---------------------------------------------------------------- animation
FPS = 30


def ang(v):
    return math.atan2(v.z, v.y)


class HorseRig:
    def __init__(self, ob):
        self.ob = ob
        self.rest = {b.name: b.matrix_local.copy() for b in ob.data.bones}
        self.parent = {b.name: (b.parent.name if b.parent else None) for b in ob.data.bones}
        self.prev = {}

    def leg(self, J, front, S, F, flex, hoof_pitch):
        """Planar 3-segment IK. S, F: (y, z) of the top joint and fetlock; returns joint list and hoof angle."""
        a = (J["el"] - J["sh"]).length
        b = (J["kn"] - J["el"]).length
        c = (J["fe"] - J["kn"]).length
        # The lower two segments act as one bone whose length shrinks as the middle joint flexes.
        ke, kf = J["el"] - J["kn"], J["fe"] - J["kn"]
        rest_inner = ke.angle(kf)
        inner = rest_inner - flex * math.radians(100 if front else 70)
        comp = math.sqrt(b * b + c * c - 2 * b * c * math.cos(inner))
        d = Vector((F[0] - S[0], F[1] - S[1]))
        dist = max(abs(a - comp) + 1e-3, min(a + comp - 1e-3, d.length))
        base = math.atan2(d.y, d.x)
        alpha = math.acos(max(-1, min(1, (a * a + dist * dist - comp * comp) / (2 * a * dist))))
        # Elbow sits behind the line (toward +y) for front legs, stifle in front (-y) for hind legs.
        sgn = 1 if front else -1
        a1 = base + sgn * alpha
        E = Vector((S[0] + math.cos(a1) * a, S[1] + math.sin(a1) * a))
        Fc = Vector((S[0] + math.cos(base) * dist, S[1] + math.sin(base) * dist))
        comp_ang = math.atan2(Fc.y - E.y, Fc.x - E.x)
        beta = math.acos(max(-1, min(1, (b * b + comp * comp - c * c) / (2 * b * comp)))) if comp > 1e-4 else 0
        # Carpus folds so the cannon swings backward (+y); hock folds so the cannon swings forward.
        a2 = comp_ang + (-beta if front else beta)
        K = Vector((E.x + math.cos(a2) * b, E.y + math.sin(a2) * b))
        return [Vector(S), E, K, Fc]

    def solve(self, p):
        """p: dict(root=y_forward_m, bob, pitch_deg, neck, head, legs={key: (S offset unused, F(y,z), flex, hoof)})"""
        D = {}
        root = Matrix.Translation(V(0, -p["root"], 0))
        D["Root"] = root
        pivot = V(0, 0.05, 1.25)
        body = root @ Matrix.Translation(V(0, 0, p["bob"])) @ Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(p["pitch"]), 4, "X") @ Matrix.Translation(-pivot)
        for n, _, _ in SPINE:
            D[n] = body
        D["Seat"] = body
        nb = V(0, -0.64, 1.42)
        neck = body @ Matrix.Translation(nb) @ Matrix.Rotation(math.radians(p["neck"]), 4, "X") @ Matrix.Translation(-nb)
        D["Neck1"] = neck
        n2 = V(0, -0.82, 1.72)
        D["Neck2"] = neck @ Matrix.Translation(n2) @ Matrix.Rotation(math.radians(p["neck"] * 0.5), 4, "X") @ Matrix.Translation(-n2)
        hb = V(0, -0.99, 2.00)
        D["Head"] = D["Neck2"] @ Matrix.Translation(hb) @ Matrix.Rotation(math.radians(p["head"]), 4, "X") @ Matrix.Translation(-hb)
        for key, (tag, J, sx) in {"FL": ("F", FL, 1), "FR": ("F", FL, -1), "HL": ("H", HL, 1), "HR": ("H", HL, -1)}.items():
            s = ".L" if sx > 0 else ".R"
            Fy, Fz, flex, hoof = p["legs"][key]
            top = body @ V(sx * X, J["sh"].y, J["sh"].z)
            pts = self.leg(J, tag == "F", (top.y, top.z), (-Fy, Fz), flex, hoof)
            rest_pts = [J["sh"], J["el"], J["kn"], J["fe"]]
            for i, bn in enumerate(LEG_BONES[:3]):
                r0 = rest_pts[i + 1] - rest_pts[i]
                n1 = pts[i + 1] - pts[i]
                rot = Matrix.Rotation(math.atan2(n1.y, n1.x) - math.atan2(r0.z, r0.y), 4, "X")
                head_rest = V(sx * X, rest_pts[i].y, rest_pts[i].z)
                D[tag + bn + s] = Matrix.Translation(V(sx * X, pts[i].x, pts[i].y)) @ rot @ Matrix.Translation(-head_rest)
            fe_rest = V(sx * X, J["fe"].y, J["fe"].z)
            past = Matrix.Translation(V(sx * X, pts[3].x, pts[3].y)) @ Matrix.Rotation(math.radians(hoof), 4, "X") @ Matrix.Translation(-fe_rest)
            D[tag + "Pastern" + s] = past
            D[tag + "Hoof" + s] = past
        return D

    def apply(self, D, frame):
        pb = self.ob.pose.bones
        for name, d in D.items():
            par = self.parent[name]
            dp = D.get(par, Matrix.Identity(4)) if par else Matrix.Identity(4)
            rest = self.rest[name]
            loc, q, _ = (rest.inverted() @ dp.inverted() @ d @ rest).decompose()
            last = self.prev.get(name)
            if last is not None and last.dot(q) < 0:
                q.negate()
            self.prev[name] = q.copy()
            b = pb[name]
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = q
            b.keyframe_insert("rotation_quaternion", frame=frame)
            if name in ("Root", "Pelvis", "Spine1", "Spine2", "Chest", "Seat") or "Upper" in name:
                b.location = loc
                b.keyframe_insert("location", frame=frame)


GAITS = {
    "Horse_Walk": dict(T=1.10, v=1.8, duty=0.64, lift=0.10, flex=0.45, bob=0.012, rock=0.6, nod=4.0, per=2,
                       phase=dict(HL=0.0, FL=0.25, HR=0.5, FR=0.75)),
    "Horse_Trot": dict(T=0.70, v=4.4, duty=0.42, lift=0.16, flex=0.62, bob=0.035, rock=0.5, nod=1.5, per=2,
                       phase=dict(HL=0.0, FR=0.0, HR=0.5, FL=0.5)),
    "Horse_Canter": dict(T=0.58, v=7.6, duty=0.36, lift=0.22, flex=0.80, bob=0.05, rock=3.6, nod=5.0, per=1,
                         phase=dict(HR=0.0, HL=0.28, FR=0.30, FL=0.58)),
    "Horse_Gallop": dict(T=0.46, v=12.2, duty=0.27, lift=0.28, flex=0.95, bob=0.06, rock=4.6, nod=6.0, per=1,
                         phase=dict(HR=0.0, HL=0.12, FR=0.42, FL=0.55)),
}


def gait_pose(g, t):
    ph = (t / g["T"]) % 1.0
    root = g["v"] * t
    Ls = g["v"] * g["duty"] * g["T"]
    legs = {}
    for key, off in g["phase"].items():
        J = FL if key[0] == "F" else HL
        centre = -J["fe"].y + (0.04 if key[0] == "F" else -0.02)
        q = (ph - off) % 1.0
        if q < g["duty"]:
            s = q / g["duty"]
            along, h, flex = Ls * (0.5 - s), 0.0, 0.0
            hoof = -8 * max(0, 1 - s / 0.2) + 28 * max(0, (s - 0.75) / 0.25)
        else:
            s = (q - g["duty"]) / (1 - g["duty"])
            e = s * s * (3 - 2 * s)
            along = Ls * (-0.5 + e)
            h = g["lift"] * math.sin(math.pi * s) ** 0.8
            flex = g["flex"] * math.sin(math.pi * min(1.0, s * 1.15)) ** 0.9
            hoof = 28 * (1 - e) + 40 * math.sin(math.pi * s) - 8 * e
        legs[key] = (root + centre + along, J["fe"].z + h, flex, hoof)
    w = 2 * math.pi * g["per"] * ph
    return dict(root=root, bob=-0.02 - g["bob"] * math.cos(w), pitch=g["rock"] * math.sin(w - 0.6),
                neck=g["nod"] * math.sin(w + 0.8) - (6 if g["v"] > 7 else 0), head=-g["nod"] * 0.6 * math.sin(w + 0.4), legs=legs)


def idle_pose(t):
    legs = {k: (-(FL if k[0] == "F" else HL)["fe"].y, (FL if k[0] == "F" else HL)["fe"].z, 0.0, 0.0) for k in ("FL", "FR", "HL", "HR")}
    s = math.sin(2 * math.pi * t / 4.0)
    return dict(root=0.0, bob=-0.01 + 0.004 * s, pitch=0.3 * s, neck=3 + 2.5 * math.sin(2 * math.pi * t / 8.0), head=2 * s, legs=legs)


def bake_all(arm):
    rig = HorseRig(arm)
    if arm.animation_data is None:
        arm.animation_data_create()
    meta = []
    clips = {"Horse_Idle": (240, idle_pose, 0.0)}
    for name, g in GAITS.items():
        n = int(round(g["T"] * FPS))
        g2 = dict(g, T=n / FPS)
        clips[name] = (n, (lambda g2: lambda t: gait_pose(g2, t))(g2), g["v"])
    for name, (n, fn, v) in clips.items():
        act = bpy.data.actions.new(name)
        act.use_fake_user = True
        arm.animation_data.action = act
        for b in arm.pose.bones:
            b.rotation_mode = "QUATERNION"
            b.location = (0, 0, 0)
            b.rotation_quaternion = (1, 0, 0, 0)
        rig.prev = {}
        for f in range(n + 1):
            rig.apply(rig.solve(fn(f / FPS)), f)
        act.frame_range = (0, n)
        act.use_frame_range = True
        meta.append(dict(name=name, length=n / FPS, loop=True, speed=v))
    path = "/Users/admin/Downloads/elden_fable/elden_fable/Assets/Resources/anim_meta_horse.json"
    json.dump({"clips": meta}, open(path, "w"), indent=1)
    return clips


def build(export=True):
    lib.clear_scene()
    arm = build_armature()
    body = fuse(build_proxy())
    tack = build_tack()
    for ob in (body, tack):
        ob.parent = arm
        md = ob.modifiers.new("Armature", "ARMATURE")
        md.object = arm
        lib.shade(ob, 60)
        print(ob.name, "tris", lib.tri_count(ob))
    if export:
        out = os.path.join(lib.EXPORT, "Creatures")
        lib.export_fbx(os.path.join(out, "Horse.fbx"), [arm, body, tack], anim=False)
        bake_all(arm)
        lib.export_fbx(os.path.join(out, "Horse_Anims.fbx"), [arm], anim=True)
        arm.animation_data.action = bpy.data.actions["Horse_Trot"]
    return arm, body, tack
