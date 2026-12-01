"""Shared procedural modelling helpers for the Ashfall Vigil asset pipeline.

Conventions: Blender space, Z up, characters face -Y, character left is +X.
UVs are authored in metres (1 UV unit = 1 m) so every asset shares one texel density;
materials set their tiling from the real-world size of the texture.
"""
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix

ROOT = "/Users/admin/Downloads/elden_fable/elden_fable"
EXPORT = os.path.join(ROOT, "Assets", "Art", "Models")


def V(*a):
    return Vector(a)


def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.curves, bpy.data.actions, bpy.data.materials):
        for d in list(coll):
            if d.users == 0:
                coll.remove(d)


PREVIEW = {
    "Plate": ((0.50, 0.51, 0.54), 1.0, 0.35), "Mail": ((0.28, 0.28, 0.30), 0.9, 0.5),
    "Cloth": ((0.10, 0.09, 0.08), 0.0, 0.9), "Leather": ((0.20, 0.12, 0.07), 0.0, 0.7),
    "Trim": ((0.75, 0.55, 0.22), 1.0, 0.35), "Void": ((0.005, 0.005, 0.005), 0.0, 1.0),
    "Cloak": ((0.06, 0.12, 0.09), 0.0, 0.95), "Tabard": ((0.50, 0.46, 0.38), 0.0, 0.9),
    "Fur": ((0.16, 0.14, 0.12), 0.0, 1.0), "Glow": ((0.9, 0.45, 0.1), 0.0, 0.3), "Eyes": ((1.0, 0.35, 0.05), 0.0, 0.3),
    "Steel": ((0.62, 0.63, 0.66), 1.0, 0.25), "Brass": ((0.75, 0.55, 0.22), 1.0, 0.35),
    "Wood": ((0.25, 0.16, 0.09), 0.0, 0.75), "Paint": ((0.30, 0.06, 0.05), 0.0, 0.6),
    "Iron": ((0.22, 0.22, 0.24), 1.0, 0.55),
}
OVERRIDE = {
    "Boss_Plate": ((0.06, 0.06, 0.07), 1.0, 0.4), "Boss_Cloak": ((0.22, 0.03, 0.03), 0.0, 0.95),
    "Boss_Tabard": ((0.22, 0.03, 0.03), 0.0, 0.9), "Soldier_Tabard": ((0.33, 0.06, 0.05), 0.0, 0.9),
    "Guard_Tabard": ((0.33, 0.06, 0.05), 0.0, 0.9), "Soldier_Plate": ((0.34, 0.33, 0.33), 1.0, 0.55),
}


def mat(name, color=None, metal=0.0, rough=0.6, emit=None):
    """Preview material. Unity remaps by name to an HDRP material of the same name."""
    if color is None:
        spec = OVERRIDE.get(name) or PREVIEW.get(name.split("_")[-1], ((0.5, 0.5, 0.5), 0.0, 0.6))
        color, metal, rough = spec
        if name.endswith(("Glow", "Eyes")):
            emit = color
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (*color, 1)
        b.inputs["Metallic"].default_value = metal
        b.inputs["Roughness"].default_value = rough
        if emit:
            b.inputs["Emission Color"].default_value = (*emit, 1)
            b.inputs["Emission Strength"].default_value = 4.0
        m.diffuse_color = (*color, 1)
    return m


class Mesh:
    """bmesh wrapper that lofts ring-based tubes with skin weights and metre UVs."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.dl = self.bm.verts.layers.deform.new()
        self.groups = []
        self.mats = []

    def gi(self, g):
        if g not in self.groups:
            self.groups.append(g)
        return self.groups.index(g)

    def mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def vert(self, co, w=None):
        v = self.bm.verts.new(co)
        if w:
            tot = sum(w.values()) or 1.0
            for g, x in w.items():
                if x > 1e-4:
                    v[self.dl][self.gi(g)] = x / tot
        return v

    def face(self, vs, uvs, mat):
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = self.mi(mat)
        f.smooth = True
        for l, uv in zip(f.loops, uvs):
            l[self.uv].uv = uv
        return f

    def tube(self, path, radii, segs=12, ref=None, w=None, mat="M", arc=None, cap0=False, cap1=False,
             sq=2.0, shape=None, holes=None, offs=None, twist=0.0):
        """Loft rings along `path`.

        radii: per ring (ra, rb); ra across (side axis), rb along `ref` (front axis).
        arc: (a0, a1) degrees for an open shell; 0 = side axis, 90 = ref axis.
        shape(i, a_deg) -> radius multiplier; holes(i, k) -> True skips that quad.
        w: one weight dict or a per-ring list. offs: per-ring centre offset vectors.
        """
        ref = ref or V(0, -1, 0)
        n = len(path)
        if not isinstance(w, list):
            w = [w] * n
        if not isinstance(radii[0], (tuple, list)):
            radii = [(r, r) for r in radii]
        closed = arc is None
        a0, a1 = (0.0, 360.0) if closed else arc
        cols = segs if closed else segs + 1
        rings, length, lens = [], 0.0, []
        for i in range(n):
            p = Vector(path[i])
            t = (Vector(path[min(i + 1, n - 1)]) - Vector(path[max(i - 1, 0)])).normalized()
            u = ref - ref.dot(t) * t
            if u.length < 1e-4:
                u = V(1, 0, 0) - t.x * t
            u.normalize()
            v = t.cross(u)
            if i > 0:
                length += (p - Vector(path[i - 1])).length
            lens.append(length)
            ra, rb = radii[i]
            c = p + (offs[i] if offs else V(0, 0, 0))
            ring = []
            for k in range(cols):
                ad = a0 + (a1 - a0) * k / segs + twist * i
                a = math.radians(ad)
                ca, sa = math.cos(a), math.sin(a)
                ex = 2.0 / sq
                ca2 = math.copysign(abs(ca) ** ex, ca)
                sa2 = math.copysign(abs(sa) ** ex, sa)
                m = shape(i, ad % 360.0) if shape else 1.0
                ring.append(self.vert(c + v * (ca2 * ra * m) + u * (sa2 * rb * m), w[i]))
            rings.append(ring)
        avg = sum((r[0] + r[1]) for r in radii) / (2 * n)
        circ = 2 * math.pi * avg * (a1 - a0) / 360.0
        for i in range(n - 1):
            for k in range(segs):
                if holes and holes(i, k):
                    continue
                k2 = (k + 1) % cols if closed else k + 1
                u0, u1 = circ * k / segs, circ * (k + 1) / segs
                self.face([rings[i][k], rings[i + 1][k], rings[i + 1][k2], rings[i][k2]],
                          [(u0, lens[i]), (u0, lens[i + 1]), (u1, lens[i + 1]), (u1, lens[i])], mat)
        for cap, idx, flip in ((cap0, 0, False), (cap1, n - 1, True)):
            if cap and closed:
                ring = rings[idx]
                cen = sum((x.co for x in ring), Vector()) / len(ring)
                cv = self.vert(cen, w[idx])
                for k in range(segs):
                    a, b = ring[k], ring[(k + 1) % segs]
                    vs = [cv, b, a] if flip else [cv, a, b]
                    self.face(vs, [(0, 0), (0.02, 0), (0, 0.02)], mat)
        return rings

    def box(self, center, size, w=None, mat="M", rot=None):
        """Bevel-friendly box; subdivided later by the object's modifiers."""
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        rot = rot or Matrix.Identity(3)
        vs = [self.vert(Vector(center) + rot @ V(x * hx, y * hy, z * hz), w)
              for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        s = max(size)
        for q in idx:
            self.face([vs[i] for i in q], [(0, 0), (s, 0), (s, s), (0, s)], mat)

    def sheet(self, grid, w, mat="M", uv_scale=1.0):
        """grid[r][c] -> Vector, w[r][c] -> weight dict. Quads in row-major order."""
        rows, cols = len(grid), len(grid[0])
        vs = [[self.vert(grid[r][c], w[r][c]) for c in range(cols)] for r in range(rows)]
        for r in range(rows - 1):
            for c in range(cols - 1):
                uv = lambda rr, cc: (cc / (cols - 1) * uv_scale, 1 - rr / (rows - 1) * uv_scale)
                self.face([vs[r][c], vs[r + 1][c], vs[r + 1][c + 1], vs[r][c + 1]],
                          [uv(r, c), uv(r + 1, c), uv(r + 1, c + 1), uv(r, c + 1)], mat)
        return vs

    def finish(self, solidify=0.0, subsurf=1, bevel=0.0, mirror=False, crease=False):
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        for g in self.groups:
            ob.vertex_groups.new(name=g)
        for m in self.mats:
            me.materials.append(mat(m))
        if mirror:
            for g in list(self.groups):
                for a, b in ((".L", ".R"), (".R", ".L")):
                    if g.endswith(a) and g[:-2] + b not in ob.vertex_groups:
                        ob.vertex_groups.new(name=g[:-2] + b)
            md = ob.modifiers.new("Mirror", "MIRROR")
            md.use_axis = (True, False, False)
            md.use_mirror_vertex_groups = True
            md.use_mirror_merge = True
            md.merge_threshold = 0.0005
        if solidify:
            md = ob.modifiers.new("Solid", "SOLIDIFY")
            md.thickness = solidify
            md.offset = 1.0
            md.use_rim = True
        if bevel:
            md = ob.modifiers.new("Bevel", "BEVEL")
            md.width = bevel
            md.segments = 2
            md.limit_method = "ANGLE"
            md.angle_limit = math.radians(50)
        if subsurf:
            md = ob.modifiers.new("Subsurf", "SUBSURF")
            md.levels = subsurf
            md.render_levels = subsurf
        return ob


def apply_modifiers(ob):
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    for md in list(ob.modifiers):
        if md.type == "ARMATURE":
            continue
        try:
            bpy.ops.object.modifier_apply(modifier=md.name)
        except RuntimeError as e:
            print("modifier apply failed", ob.name, md.name, e)
            ob.modifiers.remove(md)


def join(objs, name):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        apply_modifiers(o)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    return ob


def shade(ob, angle=40):
    for p in ob.data.polygons:
        p.use_smooth = True
    try:
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.shade_auto_smooth(angle=math.radians(angle))
    except Exception:
        pass


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def export_fbx(path, objs, anim=False, deform_only=True, static=False):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
        object_types={"ARMATURE", "MESH", "EMPTY"}, use_mesh_modifiers=True, mesh_smooth_type="FACE",
        add_leaf_bones=False, use_armature_deform_only=deform_only, bake_anim=anim,
        bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=anim,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
        axis_forward="-Z", axis_up="Y", use_tspace=True, path_mode="AUTO", bake_space_transform=static)
    print("exported", path)
