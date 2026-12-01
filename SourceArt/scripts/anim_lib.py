"""Pose solver and clip baker for the shared humanoid rig.

Poses are authored in character coordinates (right, up, forward) with semantic controls
(limb directions, IK foot targets, blade direction). The solver converts each sampled pose
to per-bone basis matrices and keys every frame, so exported clips need no constraints.
"""
import bpy, math
from mathutils import Vector, Matrix, Quaternion


def B(v):
    """Character (right, up, fwd) -> Blender armature space (x left, -y fwd, z up)."""
    return Vector((-v[0], -v[2], v[1]))


def T(v):
    return Matrix.Translation(v)


def R3(pitch, yaw, roll):
    """Pitch = lean forward, yaw = turn right, roll = lean right (degrees)."""
    return (Matrix.Rotation(math.radians(-yaw), 4, "Z") @ Matrix.Rotation(math.radians(pitch), 4, "X")
            @ Matrix.Rotation(math.radians(-roll), 4, "Y"))


def frame(a, b):
    a = a.normalized()
    b = (b - a * b.dot(a))
    if b.length < 1e-5:
        b = a.orthogonal()
    b.normalize()
    c = a.cross(b)
    m = Matrix((a, b, c)).transposed()
    return m


def rot_between(a0, b0, a1, b1):
    """Rotation taking the frame (a0, b0) to (a1, b1), as 4x4."""
    return (frame(a1, b1) @ frame(a0, b0).transposed()).to_4x4()


def swing(a, b):
    return a.normalized().rotation_difference(b.normalized()).to_matrix()


def about(p, r):
    return T(p) @ r @ T(-p)


def two_bone(root, target, l1, l2, pole):
    d = target - root
    dist = max(abs(l1 - l2) + 1e-3, min(l1 + l2 - 1e-3, d.length))
    n = d.normalized() if d.length > 1e-6 else Vector((0, 0, -1))
    a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    perp = pole - n * pole.dot(n)
    if perp.length < 1e-5:
        perp = n.orthogonal()
    perp.normalize()
    knee = root + n * a + perp * h
    return knee, root + n * dist


class Rig:
    def __init__(self, arm_ob):
        self.ob = arm_ob
        self.rest = {b.name: b.matrix_local.copy() for b in arm_ob.data.bones}
        self.head = {b.name: b.head_local.copy() for b in arm_ob.data.bones}
        self.tail = {b.name: b.tail_local.copy() for b in arm_ob.data.bones}
        self.parent = {b.name: (b.parent.name if b.parent else None) for b in arm_ob.data.bones}
        self.limb = {}
        for s in (".L", ".R"):
            sh, el, wr = self.head["UpperArm" + s], self.head["LowerArm" + s], self.head["Hand" + s]
            u0, f0 = (el - sh).normalized(), (wr - el).normalized()
            hip, kn, an = self.head["UpperLeg" + s], self.head["LowerLeg" + s], self.head["Foot" + s]
            lu0, lf0 = (kn - hip).normalized(), (an - kn).normalized()
            sock = "Weapon.R" if s == ".R" else "Shield.L"
            d0 = (self.tail[sock] - self.head[sock]).normalized()
            self.limb[s] = dict(sh=sh, el=el, wr=wr, u0=u0, f0=f0, h0=u0.cross(f0).normalized(),
                                la=(el - sh).length, lb=(wr - el).length,
                                hip=hip, kn=kn, an=an, lu0=lu0, lf0=lf0, lh0=lu0.cross(lf0).normalized(),
                                l1=(kn - hip).length, l2=(an - kn).length, d0=d0, ball=self.head["Toe" + s])
        self.prev_q = {}

    # ---- solve one pose dict -> {bone: delta matrix} ----
    def solve(self, p):
        D = {}
        rx, rz, ryaw = p["root"]
        D["Root"] = T(B((rx, 0, rz))) @ R3(0, ryaw, 0)
        hx, hy, hz, hp, hyw, hr = p["hips"]
        D["Hips"] = D["Root"] @ T(B((hx, hy, hz))) @ about(self.head["Hips"], R3(hp, hyw, hr))
        sp, sy, sr = p["spine"]
        prev = "Hips"
        for name, f in (("Spine", 0.3), ("Chest", 0.35), ("UpperChest", 0.35)):
            D[name] = D[prev] @ about(self.head[name], R3(sp * f, sy * f, sr * f))
            prev = name
        hp_, hy_, hr_ = p["head"]
        D["Neck"] = D["UpperChest"] @ about(self.head["Neck"], R3(hp_ * 0.4, hy_ * 0.4, hr_ * 0.4))
        D["Head"] = D["Neck"] @ about(self.head["Head"], R3(hp_ * 0.6, hy_ * 0.6, hr_ * 0.6))
        chest = D["UpperChest"]
        crot = chest.to_3x3()

        hand_world = {}
        for s, key in ((".R", "R"), (".L", "L")):
            L = self.limb[s]
            D["Shoulder" + s] = chest
            U, F = B(p["arm" + key][0]).normalized(), B(p["arm" + key][1]).normalized()
            if key == "L" and p.get("twoHand", 0) > 0.001 and ".R" in hand_world:
                tgt = hand_world[".R"] @ self.head["GripAssist"]
                root = chest @ L["sh"]
                pole = crot @ B((-0.7, -1.0, -0.2))
                k, t2 = two_bone(root, tgt, L["la"], L["lb"], pole)
                inv = crot.inverted()
                wgt = p["twoHand"]
                U = U.lerp(inv @ (k - root).normalized(), wgt).normalized()
                F = F.lerp(inv @ (t2 - k).normalized(), wgt).normalized()
            h = U.cross(F)
            if h.length < 0.06:
                h = swing(L["u0"], U) @ L["h0"]
            h.normalize()
            Ru = rot_between(L["u0"], L["h0"], U, h)
            Rf = rot_between(L["f0"], L["h0"], F, h)
            el = L["sh"] + Ru.to_3x3() @ (L["el"] - L["sh"])
            wr = el + Rf.to_3x3() @ (L["wr"] - L["el"])
            D["UpperArm" + s] = chest @ about(L["sh"], Ru)
            D["LowerArm" + s] = chest @ T(el) @ Rf @ T(-L["el"])
            spec = p.get("blade" if key == "R" else "shield")
            if spec is not None:
                Dn = B(spec).normalized()
                hint = p.get("edge" + key)
                sref = B(hint) if hint is not None else F
                s0 = L["f0"]
                Rh = rot_between(L["d0"], s0, Dn, sref)
            else:
                Rh = Rf
            D["Hand" + s] = chest @ T(wr) @ Rh @ T(-L["wr"])
            hand_world[s] = D["Hand" + s]
        D["Weapon.R"] = D["Hand.R"]
        D["GripAssist"] = D["Hand.R"]
        D["Shield.L"] = D["Hand.L"]

        hips = D["Hips"]
        hrot = hips.to_3x3()
        rrot = D["Root"].to_3x3()
        for s, key in ((".R", "R"), (".L", "L")):
            L = self.limb[s]
            fx, fy, fz, fpitch, fyaw = p["foot" + key]
            root = hips @ L["hip"]
            # Foot targets are authored in clip space (they already include root travel), so planted feet stay put.
            tgt = B((fx, fy, fz))
            kd = p.get("knee" + key)
            pole = rrot @ (Matrix.Rotation(math.radians(-fyaw), 3, "Z") @ B(kd if kd is not None else (0.0, 0.25, 1.0)))
            k, a2 = two_bone(root, tgt, L["l1"], L["l2"], pole)
            U, F = (k - root).normalized(), (a2 - k).normalized()
            # Hinge from the pole, not from U x F: it stays defined when the leg is straight.
            n_ik = (a2 - root).normalized()
            perp_ik = pole - n_ik * pole.dot(n_ik)
            hinge_ik = perp_ik.cross(n_ik) if perp_ik.length > 1e-5 else None
            fk = p.get("fk" + key, 0.0)
            if fk > 0.001:
                lu, lf = p["leg" + key]
                U = U.lerp(hrot @ B(lu).normalized(), fk).normalized()
                F = F.lerp(hrot @ B(lf).normalized(), fk).normalized()
                k = root + U * L["l1"]
                a2 = k + F * L["l2"]
            if fk <= 0.001 and hinge_ik is not None:
                h = hinge_ik
            else:
                h = U.cross(F)
                if h.length < 0.03:
                    h = swing(L["lu0"], U) @ L["lh0"]
            h.normalize()
            Ru = rot_between(L["lu0"], L["lh0"], U, h)
            Rf = rot_between(L["lf0"], L["lh0"], F, h)
            D["UpperLeg" + s] = T(root) @ Ru @ T(-L["hip"])
            D["LowerLeg" + s] = T(k) @ Rf @ T(-L["kn"])
            base = (hrot if fk > 0.5 else rrot).to_4x4()
            Rfoot = base @ R3(fpitch, fyaw, 0) if fk <= 0.5 else Rf @ R3(fpitch, 0, 0)
            D["Foot" + s] = T(a2) @ Rfoot @ T(-L["an"])
            D["Toe" + s] = D["Foot" + s] @ about(L["ball"], R3(-p.get("toe" + key, 0.0), 0, 0))
        return D

    def apply(self, D, frame_no, key_loc=("Root", "Hips")):
        pb = self.ob.pose.bones
        for name, d in D.items():
            par = self.parent[name]
            dp = D.get(par, Matrix.Identity(4)) if par else Matrix.Identity(4)
            rest = self.rest[name]
            basis = rest.inverted() @ dp.inverted() @ d @ rest
            loc, q, _ = basis.decompose()
            last = self.prev_q.get(name)
            if last is not None and last.dot(q) < 0:
                q.negate()
            self.prev_q[name] = q.copy()
            b = pb[name]
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = q
            b.keyframe_insert("rotation_quaternion", frame=frame_no)
            if name in key_loc:
                b.location = loc
                b.keyframe_insert("location", frame=frame_no)


# ---------------- interpolation of sparse keys ----------------
def _flat(v):
    out = []
    for x in v:
        if isinstance(x, (tuple, list, Vector)):
            out.extend(float(y) for y in x)
        else:
            out.append(float(x))
    return out


def _shape(v, flat):
    out, i = [], 0
    for x in v:
        if isinstance(x, (tuple, list, Vector)):
            out.append(tuple(flat[i:i + len(x)]))
            i += len(x)
        else:
            out.append(flat[i])
            i += 1
    return tuple(out)


def _hermite(ts, vs, t, loop_len=None):
    n = len(ts)
    if n == 1:
        return vs[0]
    if t <= ts[0]:
        return vs[0]
    if t >= ts[-1]:
        return vs[-1]
    i = max(j for j in range(n - 1) if ts[j] <= t)

    def tangent(j):
        if loop_len and (j == 0 or j == n - 1):
            a, b = vs[n - 2], vs[1]
            dt = (ts[1] - ts[0]) + (ts[n - 1] - ts[n - 2])
            dl, dr = vs[0] - a, b - vs[0]
        elif j == 0 or j == n - 1:
            return 0.0
        else:
            a, b = vs[j - 1], vs[j + 1]
            dt = ts[j + 1] - ts[j - 1]
            dl, dr = vs[j] - a, b - vs[j]
        if dl * dr <= 0:
            return 0.0
        return (b - a) / dt

    h = ts[i + 1] - ts[i]
    u = (t - ts[i]) / h
    m0, m1 = tangent(i) * h, tangent(i + 1) * h
    u2, u3 = u * u, u * u * u
    return (2 * u3 - 3 * u2 + 1) * vs[i] + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * vs[i + 1] + (u3 - u2) * m1


def sample(keys, base, t, loop_len=None):
    """keys: [(time, partial pose dict)] -> full pose at time t."""
    pose = dict(base)
    tracks = {}
    for kt, kp in keys:
        for name, val in kp.items():
            tracks.setdefault(name, []).append((kt, val))
    for name, tk in tracks.items():
        # A track that starts late eases in from the base pose instead of snapping to its first key.
        if tk[0][0] > 1e-6 and base.get(name) is not None:
            tk.insert(0, (0.0, base[name]))
        v0 = tk[0][1]
        if v0 is None:
            pose[name] = None
            continue
        if not isinstance(v0, (tuple, list)):
            ts = [k[0] for k in tk]
            pose[name] = _hermite(ts, [float(k[1]) for k in tk], t, loop_len)
            continue
        ts = [k[0] for k in tk]
        flats = [_flat(k[1]) for k in tk]
        res = [_hermite(ts, [f[c] for f in flats], t, loop_len) for c in range(len(flats[0]))]
        pose[name] = _shape(v0, res)
    return pose


def bake(rig, name, length, pose_fn, fps=30):
    """Sample pose_fn(t_seconds) for every frame into a new action."""
    ob = rig.ob
    if ob.animation_data is None:
        ob.animation_data_create()
    old = bpy.data.actions.get(name)
    if old:
        bpy.data.actions.remove(old)
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    ob.animation_data.action = act
    for b in ob.pose.bones:
        b.rotation_mode = "QUATERNION"
        b.location = (0, 0, 0)
        b.rotation_quaternion = (1, 0, 0, 0)
    rig.prev_q = {}
    for f in range(length + 1):
        rig.apply(rig.solve(pose_fn(f / fps)), f)
    act.frame_range = (0, length)
    act.use_frame_range = True
    return act
