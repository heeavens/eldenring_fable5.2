"""Turns downloaded Poly Haven glTF sources into game-ready FBX: renamed materials, bottom pivots,
decimated LOD chains and separated moving parts."""
import bpy, os, math, sys, importlib
from mathutils import Vector, Matrix

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib
importlib.reload(lib)

SRC = os.path.join(lib.ROOT, "SourceArt", "polyhaven")
# name: (mode, folder, lod0 tris, lod ratios, extra)
ROCK = (0.33, 0.1)
SPEC = {
    "boulder_01": ("join", "Environment", 10000, ROCK), "namaqualand_boulder_03": ("join", "Environment", 10000, ROCK),
    "namaqualand_boulder_04": ("join", "Environment", 10000, ROCK), "namaqualand_cliff_01": ("join", "Environment", 20000, ROCK),
    "rock_face_01": ("join", "Environment", 14000, ROCK), "rock_face_02": ("join", "Environment", 14000, ROCK),
    "mountainside": ("join", "Environment", 30000, ROCK), "rock_moss_set_01": ("split", "Environment", 6000, ROCK),
    "rock_moss_set_02": ("split", "Environment", 6000, ROCK), "dead_tree_trunk": ("join", "Environment", 8000, ROCK),
    "tree_stump_01": ("join", "Environment", 6000, ROCK), "fern_02": ("split", "Environment", 2500, ()),
    "shrub_03": ("join", "Environment", 5000, (0.4,)), "shrub_04": ("join", "Environment", 6000, (0.4,)),
    "nettle_plant": ("join", "Environment", 5000, (0.4,)), "weed_plant_02": ("join", "Environment", 4000, (0.4,)),
    "dry_branches_medium_01": ("join", "Environment", 4000, (0.4,)),
    "treasure_chest": ("parts", "Props", 8000, (), ["lid"]), "large_castle_door": ("parts", "Props", 6000, (), ["left", "right"]),
    "large_iron_gate": ("parts", "Props", 7000, (), ["left_door", "right_door"]),
    "gothic_statue": ("join", "Props", 14000, (0.35,)), "GothicCabinet_01": ("join", "Props", 12000, ()),
    "stone_fire_pit": ("join", "Props", 4000, ()), "WoodenTable_01": ("join", "Props", 2000, ()),
    "wooden_table_02": ("join", "Props", 2000, ()), "wine_barrel_01": ("join", "Props", 6000, (0.35,)),
    "Chandelier_03": ("join", "Props", 14000, (0.35,)), "Barrel_01": ("join", "Props", 3000, ()),
    "wooden_crate_01": ("join", "Props", 5000, ()), "wooden_crate_02": ("join", "Props", 5000, ()),
    "wooden_bucket_01": ("join", "Props", 4000, ()), "wooden_lantern_01": ("join", "Props", 6000, ()),
    "Lantern_01": ("join", "Props", 8000, ()), "lantern_chandelier_01": ("join", "Props", 6000, ()),
    "brass_candleholders": ("split", "Props", 7000, ()), "wooden_candlestick": ("join", "Props", 3400, ()),
    "WoodenChair_01": ("join", "Props", 8000, ()), "wooden_stool_01": ("join", "Props", 5000, ()),
    "marble_bust_01": ("join", "Props", 8000, ()), "brass_goblets": ("split", "Props", 3500, ()),
    "jug_01": ("join", "Props", 4000, ()), "ceramic_vase_01": ("join", "Props", 2600, ()),
}


def tri(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def select(obs):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]


def rename_materials(obs):
    for o in obs:
        for slot in o.material_slots:
            m = slot.material
            if m is None or not m.use_nodes:
                continue
            for n in m.node_tree.nodes:
                if n.type == "TEX_IMAGE" and n.image and "_diff" in n.image.name:
                    setname = n.image.name.split("_diff")[0]
                    if m.name != setname:
                        existing = bpy.data.materials.get(setname)
                        if existing and existing is not m:
                            slot.material = existing
                        else:
                            m.name = setname
                    break


def decimate(ob, target):
    n = tri(ob)
    if n <= target:
        return
    select([ob])
    md = ob.modifiers.new("Dec", "DECIMATE")
    md.ratio = target / n
    bpy.ops.object.modifier_apply(modifier=md.name)


def pivot_bottom(ob):
    select([ob])
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    vs = [v.co for v in ob.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    off = Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))
    ob.data.transform(Matrix.Translation(-off))
    return off


def pivot_at(ob, point):
    select([ob])
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    ob.data.transform(Matrix.Translation(-point))
    ob.location = point


def export(name, folder, obs):
    for o in obs:
        for p in o.data.polygons:
            p.use_smooth = True
    lib.export_fbx(os.path.join(lib.EXPORT, folder, name + ".fbx"), obs, static=True)


def with_lods(ob, name, ratios):
    out = [ob]
    if not ratios:
        ob.name = name
        return out
    ob.name = name + "_LOD0"
    base = tri(ob)
    for i, r in enumerate(ratios):
        select([ob])
        bpy.ops.object.duplicate()
        d = bpy.context.view_layer.objects.active
        d.name = "%s_LOD%d" % (name, i + 1)
        decimate(d, max(120, int(base * r)))
        out.append(d)
    return out


def process(name):
    spec = SPEC[name]
    mode, folder, budget, ratios = spec[0], spec[1], spec[2], spec[3]
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, name, name + ".gltf"), loglevel=50)
    obs = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in list(bpy.data.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    for o in obs:
        select([o])
        bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    rename_materials(obs)
    done = []
    if mode == "join":
        select(obs)
        if len(obs) > 1:
            bpy.ops.object.join()
        ob = bpy.context.view_layer.objects.active
        decimate(ob, budget)
        pivot_bottom(ob)
        export(name, folder, with_lods(ob, name, ratios))
        done.append((name, tri(ob)))
    elif mode == "split":
        for i, ob in enumerate(sorted(obs, key=lambda o: o.name)):
            n = "%s_%s" % (name, chr(ord("a") + i))
            decimate(ob, budget)
            pivot_bottom(ob)
            ob.location = (0, 0, 0)
            export(n, folder, with_lods(ob, n, ratios))
            done.append((n, tri(ob)))
    elif mode == "parts":
        keys = spec[4]
        moving = [o for o in obs if any(o.name.endswith(k) for k in keys)]
        static = [o for o in obs if o not in moving]
        select(static)
        if len(static) > 1:
            bpy.ops.object.join()
        body = bpy.context.view_layer.objects.active
        body.name = name
        decimate(body, budget)
        select([body])
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        vs = [v.co for v in body.data.vertices] + [m.matrix_world @ v.co for m in moving for v in m.data.vertices]
        off = Vector(((min(v.x for v in vs) + max(v.x for v in vs)) / 2, (min(v.y for v in vs) + max(v.y for v in vs)) / 2,
                      min(v.z for v in vs)))
        body.data.transform(Matrix.Translation(-off))
        for mo in moving:
            decimate(mo, budget)
            select([mo])
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
            mo.data.transform(Matrix.Translation(-off))
            ws = [v.co for v in mo.data.vertices]
            mn = Vector((min(v.x for v in ws), min(v.y for v in ws), min(v.z for v in ws)))
            mx = Vector((max(v.x for v in ws), max(v.y for v in ws), max(v.z for v in ws)))
            if "lid" in mo.name:
                # Hinge along the long back edge: the lid's low edge on the side further from the lock.
                hinge = Vector(((mn.x + mx.x) / 2, mx.y, mn.z))
                key = "Lid"
            else:
                left = (mn.x + mx.x) / 2 < 0
                hinge = Vector((mn.x if left else mx.x, (mn.y + mx.y) / 2, mn.z))
                key = "Leaf_L" if left else "Leaf_R"
            mo.data.transform(Matrix.Translation(-hinge))
            mo.location = hinge
            mo.name = key
            mo.parent = body
        export(name, folder, [body] + moving)
        done.append((name, tri(body) + sum(tri(m) for m in moving)))
    return done


def weapons():
    """Poly Haven estoc and kite shield, re-oriented to the socket convention."""
    out = []
    for name, target in (("antique_estoc", "Sword_Estoc"), ("kite_shield", "Shield_Kite")):
        for o in list(bpy.data.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, name, name + ".gltf"), loglevel=50)
        obs = [o for o in bpy.data.objects if o.type == "MESH"]
        for o in list(bpy.data.objects):
            if o.type != "MESH":
                bpy.data.objects.remove(o, do_unlink=True)
        rename_materials(obs)
        select(obs)
        if len(obs) > 1:
            bpy.ops.object.join()
        ob = bpy.context.view_layer.objects.active
        select([ob])
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        vs = [v.co.copy() for v in ob.data.vertices]
        if target == "Sword_Estoc":
            # Long axis -> +Z, with the guard (widest across) near the origin and the tip up.
            ext = [max(getattr(v, a) for v in vs) - min(getattr(v, a) for v in vs) for a in "xyz"]
            long_axis = ext.index(max(ext))
            rot = Matrix.Identity(4) if long_axis == 2 else Matrix.Rotation(math.radians(90), 4, "X" if long_axis == 1 else "Y")
            ob.data.transform(rot)
            vs = [v.co.copy() for v in ob.data.vertices]
            zmin, zmax = min(v.z for v in vs), max(v.z for v in vs)
            guard_z = max(vs, key=lambda v: abs(v.x) + abs(v.y)).z
            if guard_z > (zmin + zmax) / 2:
                ob.data.transform(Matrix.Rotation(math.radians(180), 4, "X"))
                vs = [v.co.copy() for v in ob.data.vertices]
                guard_z = -guard_z
            # Widest guard extent along X so the flat of the guard matches the edge axis.
            near = [v for v in vs if abs(v.z - guard_z) < 0.03]
            if max(abs(v.y) for v in near) > max(abs(v.x) for v in near):
                ob.data.transform(Matrix.Rotation(math.radians(90), 4, "Z"))
            cx = sum(v.co.x for v in ob.data.vertices) / len(vs)
            cy = sum(v.co.y for v in ob.data.vertices) / len(vs)
            ob.data.transform(Matrix.Translation(Vector((-cx, -cy, -(guard_z - 0.09)))))
            out.append((target, max(v.co.z for v in ob.data.vertices)))
        else:
            # Upright shield facing along Y -> face normal +Z, top +Y, centred on the grip.
            ob.data.transform(Matrix.Rotation(math.radians(-90), 4, "X"))
            vs = [v.co.copy() for v in ob.data.vertices]
            c = Vector((sum(v.x for v in vs) / len(vs), (min(v.y for v in vs) + max(v.y for v in vs)) / 2 + 0.12, min(v.z for v in vs)))
            ob.data.transform(Matrix.Translation(-c))
            out.append((target, max(v.co.y for v in ob.data.vertices)))
        ob.name = target
        export(target, "Weapons", [ob])
    return out


def run(only=None):
    report = []
    for name in SPEC:
        if only and name not in only:
            continue
        try:
            report += process(name)
        except Exception as e:
            import traceback
            report.append((name, "ERROR " + traceback.format_exc()[-300:]))
    if not only:
        report += weapons()
    return report
