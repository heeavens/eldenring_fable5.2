"""Builds the shared humanoid skeleton and the armour-clad character variants.

All variants share one skeleton so animation clips are interchangeable.
"""
import bpy, math, random, importlib, sys
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)
from lib import V, Mesh

# Joint positions for the left side (+X); the right side is mirrored.
SH = V(0.185, 0.0, 1.45)
ARM_D = V(math.cos(math.radians(50)), 0, -math.sin(math.radians(50)))
EL = SH + ARM_D * 0.30
FORE_D = V(0.60, -0.20, -0.775).normalized()
WR = EL + FORE_D * 0.27
HT = WR + FORE_D * 0.10
HIP = V(0.095, 0.0, 0.955)
KNEE = V(0.105, -0.02, 0.52)
ANK = V(0.105, 0.015, 0.09)
BALL = V(0.105, -0.12, 0.025)
TOE = V(0.105, -0.20, 0.02)
GRIP = WR + FORE_D * 0.075

CAPE_ROWS = 4
CAPE_LEN = 0.27


def mirror(v):
    return V(-v.x, v.y, v.z)


def build_armature(name="Armature"):
    arm = bpy.data.armatures.new(name)
    ob = bpy.data.objects.new(name, arm)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.edit_bones

    def bone(n, head, tail, parent=None, deform=True):
        b = eb.new(n)
        b.head, b.tail = head, tail
        b.use_deform = deform
        if parent:
            b.parent = eb[parent]
        return b

    bone("Root", V(0, 0, 0), V(0, 0, 0.12), deform=False)
    bone("Hips", V(0, 0, 0.98), V(0, 0, 1.08), "Root")
    bone("Spine", V(0, 0, 1.08), V(0, 0, 1.20), "Hips")
    bone("Chest", V(0, 0, 1.20), V(0, 0, 1.34), "Spine")
    bone("UpperChest", V(0, 0, 1.34), V(0, 0, 1.48), "Chest")
    bone("Neck", V(0, -0.005, 1.48), V(0, -0.015, 1.58), "UpperChest")
    bone("Head", V(0, -0.015, 1.58), V(0, -0.015, 1.82), "Neck")
    blade_dir = (V(0, -1, 0) - FORE_D * V(0, -1, 0).dot(FORE_D)).normalized()
    for s, f in ((".L", lambda v: v), (".R", mirror)):
        bone("Shoulder" + s, f(V(0.025, 0, 1.44)), f(SH), "UpperChest")
        bone("UpperArm" + s, f(SH), f(EL), "Shoulder" + s)
        bone("LowerArm" + s, f(EL), f(WR), "UpperArm" + s)
        bone("Hand" + s, f(WR), f(HT), "LowerArm" + s)
        bone("UpperLeg" + s, f(HIP), f(KNEE), "Hips")
        bone("LowerLeg" + s, f(KNEE), f(ANK), "UpperLeg" + s)
        bone("Foot" + s, f(ANK), f(BALL), "LowerLeg" + s)
        bone("Toe" + s, f(BALL), f(TOE), "Foot" + s)
    # Sockets are deform bones with no weights so the FBX exporter keeps them.
    # Socket rolls are explicit so attached props have a known local frame:
    # weapon Y = blade, Z = blade flat normal; shield Y = outward normal, Z = shield up.
    wb = bone("Weapon.R", mirror(GRIP), mirror(GRIP + blade_dir * 0.2), "Hand.R")
    fore_r, blade_r = mirror(FORE_D), mirror(blade_dir)
    edge_r = (fore_r - blade_r * fore_r.dot(blade_r)).normalized()
    wb.align_roll(blade_r.cross(edge_r))
    sb = bone("Shield.L", GRIP, GRIP + V(1, 0, 0) * 0.2, "Hand.L")
    s0 = (FORE_D - V(1, 0, 0) * FORE_D.x).normalized()
    sb.align_roll(s0.cross(V(1, 0, 0)))
    bone("GripAssist", mirror(GRIP - blade_dir * 0.22), mirror(GRIP - blade_dir * 0.12), "Weapon.R")
    for col, x in (("L", 0.17), ("M", 0.0), ("R", -0.17)):
        prev = "UpperChest"
        for r in range(CAPE_ROWS):
            z0, z1 = 1.38 - CAPE_LEN * r, 1.38 - CAPE_LEN * (r + 1)
            spread = 1 + 0.12 * r
            n = "Cape%s%d" % (col, r + 1)
            bone(n, V(x * spread, 0.14 + 0.03 * r, z0), V(x * (spread + 0.12), 0.17 + 0.03 * r, z1), prev)
            prev = n
    for tag, y in (("F", -0.14), ("B", 0.14)):
        prev = "Hips"
        for r in range(3):
            n = "Tab%s%d" % (tag, r + 1)
            bone(n, V(0, y * (1 + 0.05 * r), 1.02 - 0.17 * r), V(0, y * (1 + 0.05 * (r + 1)), 0.85 - 0.17 * r), prev)
            prev = n
    bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def lerp(a, b, t):
    return a + (b - a) * t


def chain_w(s, bones, soft=0.12):
    """Blend weights along a chain; `bones` is [(name, start_s)] sorted by start."""
    w = {}
    for i, (n, s0) in enumerate(bones):
        s1 = bones[i + 1][1] if i + 1 < len(bones) else 1e9
        lo = 1.0 if i == 0 else min(1.0, max(0.0, (s - (s0 - soft)) / (2 * soft)))
        hi = 1.0 if i + 1 == len(bones) else 1.0 - min(1.0, max(0.0, (s - (s1 - soft)) / (2 * soft)))
        x = min(lo, hi)
        if x > 0:
            w[n] = x
    return w


TORSO = [("Hips", 0.0), ("Spine", 1.08), ("Chest", 1.20), ("UpperChest", 1.34)]
TORSO_RINGS = [(0.87, .150, .105), (0.93, .172, .118), (1.00, .170, .115), (1.08, .150, .102), (1.16, .152, .104),
               (1.25, .172, .118), (1.34, .185, .125), (1.41, .180, .118), (1.46, .140, .100), (1.495, .075, .070)]


def torso_r(z):
    for i in range(len(TORSO_RINGS) - 1):
        a, b = TORSO_RINGS[i], TORSO_RINGS[i + 1]
        if a[0] <= z <= b[0]:
            t = (z - a[0]) / (b[0] - a[0])
            return lerp(a[1], b[1], t), lerp(a[2], b[2], t)
    return TORSO_RINGS[0][1:] if z < TORSO_RINGS[0][0] else TORSO_RINGS[-1][1:]


def tw(z):
    return chain_w(z, TORSO, 0.04)


def gauss(a, c, s):
    d = (a - c + 180) % 360 - 180
    return math.exp(-(d / s) ** 2)


def build_character(cfg):
    P = cfg["prefix"]
    M = lambda n: "%s_%s" % (P, n)
    bulk = cfg.get("bulk", 1.0)
    parts = []
    rnd = random.Random(cfg.get("seed", 7))

    # ---------------- undersuit (centre) ----------------
    c = Mesh(P + "_body_c")
    c.tube([V(0, 0, z) for z, _, _ in TORSO_RINGS], [(rx, ry) for _, rx, ry in TORSO_RINGS], segs=16,
           w=[tw(z) for z, _, _ in TORSO_RINGS], mat=M("Cloth"), cap0=True, sq=2.3)
    c.tube([V(0, -0.004, 1.47), V(0, -0.010, 1.54), V(0, -0.015, 1.61)], [.058, .054, .056], segs=10,
           w=[{"UpperChest": 1}, {"Neck": 1}, {"Head": .6, "Neck": .4}], mat=M("Mail"))
    # Dark head form that reads as shadow through the visor.
    hz = [1.585, 1.62, 1.68, 1.74, 1.785, 1.805]
    hr = [(.060, .070), (.078, .090), (.084, .098), (.080, .094), (.058, .068), (.025, .03)]
    c.tube([V(0, -0.018, z) for z in hz], hr, segs=12, w={"Head": 1}, mat=M("Void"), cap1=True)
    parts.append(c.finish(subsurf=1))

    # ---------------- undersuit (mirrored limbs) ----------------
    s = Mesh(P + "_body_s")
    arm_pts = [SH - ARM_D * 0.03, SH + ARM_D * 0.06, SH + ARM_D * 0.18, EL - ARM_D * 0.03, EL + FORE_D * 0.03,
               EL + FORE_D * 0.12, WR - FORE_D * 0.02, WR + FORE_D * 0.01]
    arm_r = [.062, .058, .052, .046, .046, .046, .037, .034]
    arm_s = [0.0, .06, .18, .27, .33, .42, .55, .58]
    arm_bones = [("Shoulder.L", -1), ("UpperArm.L", 0.03), ("LowerArm.L", 0.30), ("Hand.L", 0.57)]
    s.tube(arm_pts, arm_r, segs=10, ref=V(0, -1, 0), w=[chain_w(x, arm_bones, 0.045) for x in arm_s], mat=M("Mail"))
    leg_pts = [V(.095, 0, .97), V(.097, -.002, .90), V(.10, -.008, .74), V(.104, -.018, .57), KNEE, V(.105, -.012, .45),
               V(.105, .004, .34), V(.105, .014, .17), V(.105, .015, .09)]
    leg_r = [(.085, .095), (.092, .098), (.083, .088), (.066, .070), (.058, .062), (.056, .060), (.060, .064),
             (.046, .048), (.042, .044)]
    leg_bones = [("Hips", -1), ("UpperLeg.L", 0.0), ("LowerLeg.L", 0.435), ("Foot.L", 0.87)]
    leg_s = [-.015, .055, .215, .385, .435, .505, .615, .785, .865]
    s.tube(leg_pts, leg_r, segs=12, w=[chain_w(x, leg_bones, 0.05) for x in leg_s], mat=M("Leather"))
    # Boot.
    foot_pts = [V(.105, .075, .050), V(.105, .045, .052), V(.105, -.02, .055), V(.105, -.12, .042),
                V(.105, -.185, .034), V(.105, -.215, .030)]
    foot_r = [(.022, .028), (.040, .046), (.046, .052), (.052, .040), (.044, .030), (.020, .016)]
    foot_w = [{"Foot.L": 1}] * 3 + [{"Foot.L": .5, "Toe.L": .5}, {"Toe.L": 1}, {"Toe.L": 1}]
    s.tube(foot_pts, foot_r, segs=10, ref=V(0, 0, 1), w=foot_w, mat=M("Leather"), cap0=True, cap1=True, sq=2.4)
    parts.append(s.finish(subsurf=1, mirror=True))

    # ---------------- plate (mirrored) ----------------
    p = Mesh(P + "_plate_s")
    pl = M("Plate")
    plate = cfg.get("plate", "full")
    # Gauntlet fist and cuff.
    fist_pts = [WR - FORE_D * 0.005, WR + FORE_D * 0.03, WR + FORE_D * 0.075, WR + FORE_D * 0.105]
    p.tube(fist_pts, [(.036, .030), (.047, .038), (.048, .040), (.036, .030)], segs=10, w={"Hand.L": 1},
           mat=pl if plate != "light" else M("Leather"), cap1=True, sq=2.8)
    p.tube([WR - FORE_D * 0.10, WR - FORE_D * 0.05, WR + FORE_D * 0.005], [.060 * bulk, .052, .043], segs=12,
           w={"LowerArm.L": 1}, mat=pl if plate != "light" else M("Leather"))
    if plate != "light":
        # Vambrace, couter, rerebrace.
        p.tube([EL + FORE_D * 0.035, EL + FORE_D * 0.12, WR - FORE_D * 0.06], [.056, .054, .046], segs=12,
               w={"LowerArm.L": 1}, mat=pl)
        p.tube([EL - ARM_D * 0.055, EL - ARM_D * 0.02, EL + FORE_D * 0.015, EL + FORE_D * 0.05],
               [.050, .066 * bulk, .068 * bulk, .052], segs=12,
               w=[{"UpperArm.L": 1}, {"UpperArm.L": .7, "LowerArm.L": .3}, {"UpperArm.L": .3, "LowerArm.L": .7},
                  {"LowerArm.L": 1}], mat=pl)
        p.tube([SH + ARM_D * 0.13, SH + ARM_D * 0.19, SH + ARM_D * 0.25], [.064, .062, .056], segs=12,
               w={"UpperArm.L": 1}, mat=pl, arc=(-70, 250))
    # Pauldron lames.
    pk = cfg.get("pauldron", 1.0)
    if pk > 0:
        up = (V(0, 0, 1) - ARM_D * ARM_D.z).normalized()
        lames = [(-0.10, 0.025, .078, .100, {"Shoulder.L": .6, "UpperArm.L": .4}),
                 (0.00, 0.095, .098, .094, {"UpperArm.L": .85, "Shoulder.L": .15}),
                 (0.07, 0.155, .090, .084, {"UpperArm.L": 1})]
        for a, b, r0, r1, w in lames:
            mid = (a + b) / 2
            p.tube([SH + ARM_D * a + up * 0.012, SH + ARM_D * mid + up * 0.012, SH + ARM_D * b + up * 0.012],
                   [(r0 * pk, r0 * pk * .9), ((r0 + r1) / 2 * pk * 1.05, (r0 + r1) / 2 * pk * .95), (r1 * pk, r1 * pk * .9)],
                   segs=12, ref=up, w=w, mat=pl, arc=(-25, 205))
        if cfg.get("spikes"):
            for k in range(3):
                base = SH + ARM_D * (-0.03 + 0.05 * k) + up * 0.085 * pk
                p.tube([base, base + up * 0.07 + V(0.02, 0, 0), base + up * 0.16 + V(0.05, 0, 0)], [.022, .012, .002],
                       segs=6, w={"Shoulder.L": .6, "UpperArm.L": .4}, mat=pl)
    # Legs.
    if plate == "full":
        p.tube([V(.100, -.006, .76), V(.102, -.012, .66), V(.104, -.018, .575)],
               [(.092, .096), (.084, .089), (.072, .077)], segs=12, w={"UpperLeg.L": 1}, mat=pl, arc=(15, 215))
    if plate != "light":
        p.tube([V(.104, -.02, .585), V(.105, -.03, .545), V(.105, -.032, .505), V(.105, -.018, .455)],
               [(.060, .060), (.072 * bulk, .076 * bulk), (.070 * bulk, .074 * bulk), (.058, .058)], segs=12,
               w=[{"UpperLeg.L": 1}, {"UpperLeg.L": .6, "LowerLeg.L": .4}, {"LowerLeg.L": .8, "UpperLeg.L": .2},
                  {"LowerLeg.L": 1}], mat=pl, arc=(0, 180))
        p.tube([V(.105, -.014, .47), V(.105, .002, .35), V(.105, .013, .18), V(.105, .015, .105)],
               [(.060, .064), (.066, .070), (.052, .054), (.050, .052)], segs=12, w={"LowerLeg.L": 1}, mat=pl)
        p.tube([V(.105, -.01, .058), V(.105, -.10, .048), V(.105, -.185, .038), V(.105, -.222, .032)],
               [(.052, .056), (.058, .046), (.050, .035), (.022, .018)], segs=10, ref=V(0, 0, 1),
               w=[{"Foot.L": 1}, {"Foot.L": .7, "Toe.L": .3}, {"Toe.L": 1}, {"Toe.L": 1}], mat=pl, arc=(-10, 190))
    # Hip tassets.
    if cfg.get("tassets", True):
        p.tube([V(.100, -.004, .95), V(.106, -.010, .84), V(.112, -.016, .72)],
               [(.106, .112), (.108, .114), (.102, .108)], segs=10, w={"UpperLeg.L": .55, "Hips": .45},
               mat=pl if plate != "light" else M("Leather"), arc=(35, 235))
    parts.append(p.finish(solidify=0.006, subsurf=1, mirror=True))

    # ---------------- plate / gear (centre) ----------------
    q = Mesh(P + "_plate_c")
    if plate != "light":
        zs = [1.10, 1.16, 1.25, 1.34, 1.41, 1.455, 1.475]
        rr = []
        for z in zs:
            rx, ry = torso_r(z)
            rr.append((rx + .016 * bulk, ry + .020 * bulk))
        rr[-1] = (.112, .098)
        rr[-2] = (.150, .112)
        q.tube([V(0, 0, z) for z in zs], rr, segs=20, w=[tw(z) for z in zs], mat=pl, sq=2.3,
               shape=lambda i, a: 1 + (0.07 * gauss(a, 90, 14) if i < 5 else 0))
        # Gorget.
        q.tube([V(0, 0, 1.445), V(0, -.004, 1.49), V(0, -.008, 1.535)], [(.120, .108), (.094, .090), (.086, .086)],
               segs=16, w=[{"UpperChest": 1}, {"UpperChest": .6, "Neck": .4}, {"Neck": 1}], mat=pl)
        # Fauld lames.
        for z0, z1, g in ((1.115, 1.045, .020), (1.055, .985, .027), (.995, .915, .034)):
            a, b = torso_r(z0), torso_r(z1)
            q.tube([V(0, 0, z0), V(0, 0, (z0 + z1) / 2), V(0, 0, z1)],
                   [(a[0] + g - .004, a[1] + g), ((a[0] + b[0]) / 2 + g + .004, (a[1] + b[1]) / 2 + g + .008),
                    (b[0] + g + .006, b[1] + g + .010)], segs=20, w=[tw(z0), tw((z0 + z1) / 2), tw(z1)], mat=pl, sq=2.3)
    else:
        # Quilted jack with a longer skirt.
        zs = [0.80, 0.90, 1.00, 1.08, 1.20, 1.34, 1.44]
        rr = [(.205, .150), (.190, .135), (.180, .125), (.162, .112), (.172, .118), (.195, .133), (.165, .112)]
        q.tube([V(0, 0, z) for z in zs], rr, segs=20, w=[tw(z) for z in zs], mat=M("Leather"), sq=2.3)
    # Belt, buckle, pouches, flask, scabbard.
    bz = 1.035
    bx, by = torso_r(bz)
    g = .024 * bulk if plate != "light" else .016
    q.tube([V(0, 0, bz - .028), V(0, 0, bz), V(0, 0, bz + .028)],
           [(bx + g, by + g + .006), (bx + g + .006, by + g + .012), (bx + g, by + g + .006)], segs=20,
           w=tw(bz), mat=M("Leather"), sq=2.3)
    q.box(V(0, -(by + g + .016), bz), (.055, .014, .062), w=tw(bz), mat=M("Trim"))
    q.box(V(-.13, .085, bz - .055), (.07, .05, .085), w={"Hips": 1}, mat=M("Leather"),
          rot=Matrix.Rotation(math.radians(-40), 3, "Z"))
    q.box(V(.07, .125, bz - .05), (.085, .045, .075), w={"Hips": 1}, mat=M("Leather"))
    fx = -(bx + g + .03)
    q.tube([V(fx, -.03, bz - .135), V(fx, -.03, bz - .11), V(fx, -.03, bz - .06), V(fx, -.03, bz - .04),
            V(fx, -.03, bz - .01)], [.022, .034, .030, .014, .016], segs=10, w={"Hips": 1}, mat=M("Glow"),
           cap0=True, cap1=True)
    if cfg.get("scabbard", True):
        a, b = V(bx + g + .02, -.05, bz - .02), V(bx + g + .10, .34, bz - .58)
        d = (b - a)
        q.tube([a, a + d * .05, a + d * .5, a + d * .93, b], [(.032, .014), (.030, .013), (.026, .011), (.020, .009),
                                                              (.006, .004)], segs=8, ref=V(1, 0, 0),
               w={"Hips": 1}, mat=M("Leather"), cap0=True, cap1=True)
    # Helmet.
    helm = cfg.get("helm", "sallet")
    if helm == "sallet":
        hz = [1.515, 1.56, 1.615, 1.665, 1.69, 1.712, 1.755, 1.80, 1.835, 1.85]
        hr = [(.104, .122), (.098, .114), (.101, .118), (.105, .124), (.106, .126), (.106, .126), (.102, .120),
              (.086, .100), (.050, .058), (.014, .016)]

        def hshape(i, a):
            m = 1 + 0.05 * gauss(a, 90, 12) * (1 if i >= 5 else 0.3) + 0.05 * gauss(a, 270, 12) * (i >= 5)
            if i <= 1:
                m += 0.32 * gauss(a, 270, 45) * (1 - i * 0.45) + 0.06 * gauss(a, 90, 25)
            return m
        q.tube([V(0, -.016, z) for z in hz], hr, segs=24, w={"Head": 1}, mat=pl, cap1=True, shape=hshape,
               holes=lambda i, k: i == 4 and 3 <= k <= 8)
    elif helm == "great":
        hz = [1.50, 1.56, 1.64, 1.688, 1.71, 1.77, 1.815, 1.84, 1.848]
        hr = [(.112, .128), (.110, .126), (.110, .128), (.110, .128), (.110, .128), (.106, .122), (.088, .100),
              (.045, .052), (.012, .014)]
        q.tube([V(0, -.016, z) for z in hz], hr, segs=24, w={"Head": 1}, mat=pl, cap1=True, sq=2.5,
               shape=lambda i, a: 1 + 0.06 * gauss(a, 90, 10) * (1 if i < 6 else 0.3),
               holes=lambda i, k: i == 3 and (3 <= k <= 5 or 7 <= k <= 9))
        if cfg.get("crown"):
            q.tube([V(0, -.016, 1.735), V(0, -.016, 1.76), V(0, -.016, 1.785)],
                   [(.116, .132), (.119, .135), (.115, .131)], segs=24, w={"Head": 1}, mat=M("Trim"), sq=2.5)
            for k in range(9):
                a = math.radians(k * 40 + 10)
                d = V(math.cos(a) * .112, -math.sin(a) * .128, 0)
                o = V(0, -.016, 1.78) + d
                h = .13 + .06 * ((k * 7) % 3)
                q.tube([o, o + d * .12 + V(0, 0, h * .5), o + d * .16 + V(0, 0, h)], [.016, .010, .002], segs=6,
                       w={"Head": 1}, mat=M("Trim"))
    elif helm == "kettle":
        hz = [1.60, 1.66, 1.72, 1.775, 1.805, 1.815]
        hr = [(.108, .122), (.108, .124), (.102, .116), (.080, .092), (.040, .046), (.010, .012)]
        q.tube([V(0, -.016, z) for z in hz], hr, segs=20, w={"Head": 1}, mat=pl, cap1=True,
               shape=lambda i, a: 1 + 0.04 * gauss(a, 90, 10) + 0.04 * gauss(a, 270, 10))
        q.tube([V(0, -.016, 1.655), V(0, -.016, 1.635), V(0, -.016, 1.605)], [(.106, .122), (.150, .170), (.196, .216)],
               segs=20, w={"Head": 1}, mat=pl)
        # Mail aventail veiling the face, leaving a dark eye gap under the brim.
        az = [1.662, 1.60, 1.53, 1.46, 1.41]
        ar = [(.094, .108), (.098, .112), (.105, .112), (.150, .125), (.190, .140)]
        aw = [{"Head": 1}, {"Head": 1}, {"Neck": .6, "Head": .4}, {"UpperChest": .7, "Neck": .3}, {"UpperChest": 1}]
        q.tube([V(0, -.012, z) for z in az], ar, segs=18, w=aw, mat=M("Mail"),
               holes=lambda i, k: i == 0 and 2 <= k <= 6)
    parts.append(q.finish(solidify=0.006, subsurf=1))

    # ---------------- cloth ----------------
    cl = Mesh(P + "_cloth")
    if cfg.get("mantle", False):
        mz = [1.335, 1.40, 1.46, 1.515, 1.545]
        mr = [(.245, .165), (.232, .160), (.185, .132), (.118, .108), (.100, .104)]
        cl.tube([V(0, .004, z) for z in mz], mr, segs=20, w=[tw(1.40)] * 3 + [{"UpperChest": .6, "Neck": .4}, {"Neck": 1}],
                mat=M("Cloak"), sq=2.2, shape=lambda i, a: 1 + (0.035 * math.sin(math.radians(a) * 7) if i == 0 else 0))
    if cfg.get("fur", False):
        fz = [1.37, 1.42, 1.48, 1.53, 1.55]
        fr = [(.285, .205), (.300, .215), (.270, .195), (.180, .150), (.120, .115)]
        cl.tube([V(0, .01, z) for z in fz], fr, segs=28, w=[tw(1.42)] * 5, mat=M("Fur"), sq=2.2,
                shape=lambda i, a: 1 + 0.07 * math.sin(a * 0.6 + i * 2.1) * math.sin(a * 0.23 + i))
    cape = cfg.get("cape", 0)
    if cape:
        rows, cols = 12, 13
        top, bot = 1.475, 1.38 - CAPE_LEN * CAPE_ROWS * cape
        grid, wg = [], []
        for r in range(rows):
            t = r / (rows - 1)
            z = lerp(top, bot, t ** 0.9)
            a0, a1 = lerp(188, 222, min(1, t * 2.2)), lerp(352, 318, min(1, t * 2.2))
            rx, ry = lerp(.205, .36 * cfg.get("cape_w", 1.0), t ** 0.8), lerp(.135, .30, t ** 0.7)
            row, wr = [], []
            for cidx in range(cols):
                u = cidx / (cols - 1)
                a = math.radians(lerp(a0, a1, u))
                rip = 1 + 0.05 * t * math.sin(u * 17 + r * 0.9) + 0.03 * t * math.sin(u * 31)
                hem = (rnd.uniform(-.07, .03) if r == rows - 1 else 0.0)
                droop = -0.05 * math.sin(u * math.pi) * (1 - t) * 0
                row.append(V(math.cos(a) * rx * rip, -math.sin(a) * ry * rip + .012, z + hem + droop))
                # Column blend across the three chains, row blend down each chain.
                cu = u * 2
                colw = {"R": max(0, 1 - cu), "M": 1 - abs(cu - 1), "L": max(0, cu - 1)}
                if z > 1.40:
                    wr.append({"UpperChest": 1})
                else:
                    fr_ = (1.38 - z) / CAPE_LEN
                    i0 = min(CAPE_ROWS - 1, int(fr_))
                    f = fr_ - i0
                    w = {}
                    for cn, cw in colw.items():
                        if cw <= 0:
                            continue
                        if i0 == 0:
                            w["UpperChest"] = w.get("UpperChest", 0) + cw * max(0, 0.6 - f)
                            w["Cape%s1" % cn] = cw * min(1, 0.4 + f)
                        else:
                            w["Cape%s%d" % (cn, i0)] = cw * (1 - f) * 0.6
                            w["Cape%s%d" % (cn, i0 + 1)] = cw * (0.4 + f * 0.6)
                    wr.append(w)
            grid.append(row)
            wg.append(wr)
        cl.sheet(grid, wg, mat=M("Cloak"), uv_scale=1.0)
    tab = cfg.get("tabard", "")
    for tag, sgn in (("F", -1), ("B", 1)):
        if tag not in tab:
            continue
        rows, cols = 8, 5
        grid, wg = [], []
        for r in range(rows):
            t = r / (rows - 1)
            z = lerp(1.07, 0.47, t)
            _, ry = torso_r(max(z, 0.88))
            off = ry + .040 * bulk + .03 * t + (.02 if plate != "light" else .035)
            row, wr = [], []
            for cidx in range(cols):
                u = cidx / (cols - 1) - 0.5
                hw = lerp(.105, .125, t)
                hem = rnd.uniform(-.03, .01) if r == rows - 1 else 0
                row.append(V(u * 2 * hw * sgn * -1, sgn * (off - abs(u) * .05), z + hem))
                if r == 0:
                    wr.append({"Hips": 1})
                else:
                    fr_ = (1.02 - z) / 0.17
                    i0 = max(0, min(2, int(fr_)))
                    f = min(1, max(0, fr_ - i0))
                    w = {"Tab%s%d" % (tag, i0 + 1): 1 - f * 0.5}
                    if i0 < 2:
                        w["Tab%s%d" % (tag, i0 + 2)] = f * 0.5
                    if i0 == 0:
                        w["Hips"] = max(0, 0.5 - f)
                    wr.append(w)
            grid.append(row)
            wg.append(wr)
        cl.sheet(grid, wg, mat=M("Tabard"), uv_scale=1.0)
    if cl.bm.verts:
        parts.append(cl.finish(subsurf=1))
    else:
        cl.bm.free()
    if cfg.get("glow"):
        gl = Mesh(P + "_glow")
        gl.box(V(0, -.105, 1.70), (.15, .02, .016), w={"Head": 1}, mat=M("Eyes"))
        parts.append(gl.finish(subsurf=0))

    ob = lib.join(parts, P + "_Mesh")
    lib.shade(ob, 50)
    return ob


CONFIGS = {
    "hero": dict(prefix="Hero", helm="sallet", plate="full", pauldron=1.0, cape=1.0, tabard="F", mantle=True, seed=3),
    "soldier": dict(prefix="Soldier", helm="kettle", plate="light", pauldron=0.0, cape=0, tabard="FB", tassets=False,
                    seed=5),
    "guard": dict(prefix="Guard", helm="great", plate="full", pauldron=1.1, cape=0, tabard="FB", seed=9),
    "boss": dict(prefix="Boss", helm="great", crown=True, plate="full", pauldron=1.45, bulk=1.25, cape=1.12,
                 cape_w=1.25, tabard="F", fur=True, spikes=True, glow=True, scabbard=False, seed=11),
}


def build_all(only=None):
    lib.clear_scene()
    arm = build_armature()
    out = {}
    x = 0.0
    for key, cfg in CONFIGS.items():
        if only and key not in only:
            continue
        ob = build_character(cfg)
        ob.parent = arm
        md = ob.modifiers.new("Armature", "ARMATURE")
        md.object = arm
        out[key] = ob
        print(key, "tris", lib.tri_count(ob), "verts", len(ob.data.vertices))
    return arm, out


if __name__ == "__main__":
    build_all()
