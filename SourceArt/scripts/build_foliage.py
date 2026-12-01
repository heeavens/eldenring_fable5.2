"""Procedural trees (with LOD chains and outward leaf normals) and grass tufts."""
import bpy, bmesh, math, random, os, sys, importlib
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)
from lib import V, Mesh


def rand_dir(rnd, base, spread):
    """Unit vector within `spread` radians of `base`."""
    base = base.normalized()
    side = base.orthogonal().normalized()
    q = Matrix.Rotation(rnd.uniform(0, math.tau), 3, base) @ (Matrix.Rotation(spread, 3, side) @ base)
    return q.normalized()


def tree(name, seed, height, trunk_r, leaf_mat, bark, lod=0, dead=False):
    rnd = random.Random(seed)
    m = Mesh(name)
    cards = []
    tips = []
    max_depth = 3 if dead else 2
    segs = [10, 7, 5][lod]
    steps = [6, 4, 3][lod]

    def grow(start, d, length, r0, depth):
        pts, radii = [start], [r0]
        for i in range(1, steps + 1):
            d = (d + rand_dir(rnd, d, 0.9) * (0.16 + 0.1 * depth) + V(0, 0, 0.05 if depth else 0.02)).normalized()
            pts.append(pts[-1] + d * (length / steps))
            radii.append(r0 * (1 - 0.7 * i / steps))
        if not (lod == 2 and depth >= 2):
            m.tube(pts, radii, segs=max(4, segs - depth * 2), mat=bark, cap1=True)
        if depth < max_depth:
            for k in range(rnd.randint(3, 4)):
                t = rnd.uniform(0.45, 1.0)
                i = min(steps - 1, int(t * steps))
                p = pts[i].lerp(pts[i + 1], t * steps - i)
                bd = rand_dir(rnd, d, rnd.uniform(0.6, 1.15))
                bd = (bd + V(0, 0, 0.25)).normalized()
                grow(p, bd, length * rnd.uniform(0.5, 0.72), radii[i] * 0.62, depth + 1)
        else:
            tips.append((pts[-1], d, length))
            if steps >= 3:
                tips.append((pts[len(pts) // 2], d, length))

    lean = V(rnd.uniform(-0.12, 0.12), rnd.uniform(-0.12, 0.12), 1).normalized()
    grow(V(0, 0, -0.4), lean, height * 0.5, trunk_r, 0)
    # Root flare.
    m.tube([V(0, 0, -0.5), V(0, 0, 0.0), V(0, 0, 0.5)], [trunk_r * 1.9, trunk_r * 1.45, trunk_r * 1.02], segs=segs, mat=bark)
    ob = m.finish(subsurf=0)
    if not dead:
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        uv = bm.loops.layers.uv.verify()
        mi = len(ob.data.materials)
        ob.data.materials.append(lib.mat(leaf_mat))
        centre = sum((t[0] for t in tips), Vector()) / len(tips)
        keep = [1.0, 0.6, 0.34][lod]
        leaf_verts = []
        for tip, d, length in tips:
            for k in range(rnd.randint(3, 5)):
                if rnd.random() > keep:
                    continue
                size = rnd.uniform(1.7, 2.9) * (1.0 + 0.35 * lod)
                up = rand_dir(rnd, (d + V(0, 0, 0.6)).normalized(), 0.9)
                side = up.cross(rand_dir(rnd, up, 1.3)).normalized()
                base = tip + rand_dir(rnd, d, 1.4) * rnd.uniform(0.0, 0.9) - up * size * 0.15
                quad = [base - side * size / 2, base + side * size / 2, base + side * size / 2 + up * size, base - side * size / 2 + up * size]
                vs = [bm.verts.new(q) for q in quad]
                f = bm.faces.new(vs)
                f.material_index = mi
                f.smooth = True
                for l, t in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
                    l[uv].uv = t
                leaf_verts += vs
        bm.verts.index_update()
        leaf_idx = {v.index for v in leaf_verts}
        bm.to_mesh(ob.data)
        bm.free()
        # Leaf cards borrow normals from a sphere around the canopy so they shade as one soft volume.
        me = ob.data
        normals = []
        for v in me.vertices:
            if v.index in leaf_idx:
                n = (v.co - (centre - V(0, 0, height * 0.12))).normalized()
                normals.append((n + V(0, 0, 0.35)).normalized())
            else:
                normals.append(v.normal.copy())
        me.normals_split_custom_set_from_vertices(normals)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def grass(name, seed, blades, height, spread, width=0.009):
    rnd = random.Random(seed)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    for _ in range(blades):
        a = rnd.uniform(0, math.tau)
        r = spread * math.sqrt(rnd.random())
        base = V(math.cos(a) * r, math.sin(a) * r, 0)
        h = height * rnd.uniform(0.55, 1.1)
        out = V(math.cos(a), math.sin(a), 0) * rnd.uniform(0.1, 0.45) * h + V(rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0) * 0.08 * h
        facing = rnd.uniform(0, math.tau)
        side = V(math.cos(facing), math.sin(facing), 0)
        w = width * rnd.uniform(0.7, 1.4)
        rows = []
        for i in range(3):
            t = i / 2
            c = base + out * (t * t) + V(0, 0, h * t)
            ww = w * (1 - t) ** 0.7
            rows.append((bm.verts.new(c - side * ww), bm.verts.new(c + side * ww), t))
        for i in range(2):
            a0, b0, t0 = rows[i]
            a1, b1, t1 = rows[i + 1]
            f = bm.faces.new([a0, b0, b1, a1])
            f.smooth = True
            for l, t in zip(f.loops, ((0.2, t0), (0.8, t0), (0.8, t1), (0.2, t1))):
                l[uv].uv = t
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    me.materials.append(lib.mat("Env_Grass"))
    # Upward normals: blades take the terrain's lighting instead of flickering per face.
    me.normals_split_custom_set_from_vertices([(V(0, 0, 1) + V(v.co.x, v.co.y, 0) * 0.6).normalized() for v in me.vertices])
    return ob


def build(export=True):
    lib.clear_scene()
    out = os.path.join(lib.EXPORT, "Environment")
    report = []
    specs = [("Tree_A", 11, 11.0, 0.34, "Env_LeavesRust", "Env_Bark", False), ("Tree_B", 23, 14.0, 0.44, "Env_LeavesRust", "Env_Bark", False),
             ("Tree_C", 37, 8.0, 0.26, "Env_LeavesGold", "Env_Bark", False), ("Tree_Dead", 51, 9.0, 0.3, "", "Env_BarkDark", True)]
    for i, (name, seed, h, r, leaf, bark, dead) in enumerate(specs):
        lods = []
        for lod in range(3):
            ob = tree("%s_LOD%d" % (name, lod), seed, h, r, leaf, bark, lod, dead)
            lods.append(ob)
        report.append((name, [lib.tri_count(o) for o in lods]))
        if export:
            lib.export_fbx(os.path.join(out, name + ".fbx"), lods, static=True)
        for o in lods[1:]:
            o.hide_set(True)
        lods[0].location = (i * 14, 0, 0)
    for name, seed, blades, h, spread in (("Grass_A", 3, 30, 0.36, 0.24), ("Grass_B", 4, 34, 0.6, 0.26), ("Grass_C", 5, 22, 0.2, 0.2)):
        ob = grass(name, seed, blades, h, spread)
        report.append((name, lib.tri_count(ob)))
        if export:
            lib.export_fbx(os.path.join(out, name + ".fbx"), [ob], static=True)
        ob.location = (-3, 0, 0)
    return report
