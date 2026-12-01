"""Animation clips for the shared humanoid rig. Coordinates: (right, up, forward), 30 fps."""
import bpy, math, json, os, sys, importlib

sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import anim_lib
importlib.reload(anim_lib)
from anim_lib import Rig, sample, bake

FPS = 30
sin, cos, pi = math.sin, math.cos, math.pi

BASE = dict(
    root=(0, 0, 0), hips=(0, -0.035, 0, 2, 0, 0), spine=(4, 0, 0), head=(-3, 0, 0),
    armR=((0.20, -0.95, -0.10), (0.12, -0.80, 0.55)), blade=(0.15, -0.35, 0.90),
    armL=((-0.25, -0.93, 0.05), (-0.10, -0.55, 0.82)), shield=(-0.75, 0.05, 0.65),
    footR=(0.13, 0.09, -0.10, 0, 18), footL=(-0.11, 0.09, 0.12, 0, -6),
    twoHand=0.0, fkR=0.0, fkL=0.0, toeR=0.0, toeL=0.0,
    legR=((0.1, -1, 0.1), (0, -1, -0.1)), legL=((-0.1, -1, 0.1), (0, -1, -0.1)),
)
# Two-handed greatsword carry used by the boss.
BOSS = dict(BASE, armR=((0.25, -0.90, 0.20), (-0.25, -0.45, 0.85)), blade=(-0.55, 0.45, 0.70),
            armL=((-0.25, -0.9, 0.2), (0.2, -0.5, 0.8)), shield=None, twoHand=1.0,
            footR=(0.16, 0.09, -0.16, 0, 22), footL=(-0.14, 0.09, 0.16, 0, -8), hips=(0, -0.06, 0, 4, 12, 0),
            spine=(6, 8, 0))
RIDE = dict(BASE, hips=(0, -0.98, 0, -4, 0, 0), spine=(6, 0, 0), fkR=1.0, fkL=1.0,
            legR=((0.42, -0.72, 0.55), (0.06, -0.97, -0.22)), legL=((-0.42, -0.72, 0.55), (-0.06, -0.97, -0.22)),
            footR=(0.3, -0.6, 0.2, 8, 0), footL=(-0.3, -0.6, 0.2, 8, 0),
            armL=((-0.18, -0.85, 0.35), (0.15, -0.35, 0.92)), shield=(-0.9, 0.1, 0.4),
            armR=((0.28, -0.90, -0.05), (0.2, -0.75, 0.6)), blade=(0.35, -0.5, 0.75))

CLIPS = {}
META = {}


def clip(name, length, keys=None, fn=None, base=BASE, loop=False, hit=None, **meta):
    CLIPS[name] = dict(length=length, keys=keys, fn=fn, base=base, loop=loop)
    m = dict(length=length / FPS, loop=loop)
    if hit:
        m["hit"] = [hit[0] / FPS, hit[1] / FPS]
    m.update(meta)
    META[name] = m


def K(f, **kw):
    return (f / FPS, kw)


def foot(base, dx=0, dy=0, dz=0, pitch=0, yaw=None):
    return (base[0] + dx, base[1] + dy, base[2] + dz, pitch, base[4] if yaw is None else yaw)


FR, FL = BASE["footR"], BASE["footL"]


# ---------------------------------------------------------------- gaits
def soft_reach(x, front, back):
    """Soft-clip the stance offset to what the leg can reach: linear near the body, saturating at the limits."""
    lim = front if x > 0 else back
    return x / (1.0 + abs(x / lim) ** 4) ** 0.25


def gait(t, T_, v, ang=0.0, duty=0.6, step_h=0.10, drop=0.04, bob=0.02, lean=3.0, arm=0.22, sway=0.018,
         width=0.105, base=BASE, hip_yaw=6.0, kick=0.0, toe_out=5.0, reach=(0.32, 0.40)):
    ph = (t / T_) % 1.0
    a = math.radians(ang)
    dx, dz = sin(a), cos(a)
    fwd = dz
    Ls = v * duty * T_
    p = dict(base)
    rx, rz = dx * v * t, dz * v * t
    p["root"] = (rx, rz, 0)
    for key, off, side in (("L", 0.0, -1), ("R", 0.5, 1)):
        q = (ph + off) % 1.0
        toe = 0.0
        if q < duty:
            s = q / duty
            along, h = soft_reach(Ls * (0.5 - s), *reach), 0.0
            pitch = (-14 * max(0.0, 1 - s / 0.15) + 40 * max(0.0, (s - 0.68) / 0.32) ** 1.4) * fwd
            toe = max(0.0, pitch) * 0.9
        else:
            s = (q - duty) / (1 - duty)
            e = s * s * (3 - 2 * s)
            along = soft_reach(Ls * (-0.5 + e), *reach)
            h = step_h * sin(pi * s) ** 0.85
            pitch = (40 * (1 - e) - 14 * e + kick * sin(pi * s)) * fwd
        lift = max(0.0, sin(math.radians(pitch))) * 0.12
        w = width + 0.07 * abs(dx)
        p["foot" + key] = (rx + side * w + dx * along, 0.09 + h + lift, rz - 0.015 + dz * along, pitch, side * toe_out)
        p["toe" + key] = toe
    shift = 0.0 if duty >= 0.5 else duty / 2
    hz = -drop - bob * cos(4 * pi * (ph - shift))
    hx = -sway * cos(2 * pi * (ph - duty / 2))
    hyaw = hip_yaw * cos(2 * pi * ph) * fwd
    hroll = 2.5 * cos(2 * pi * (ph - duty / 2))
    b = base["hips"]
    p["hips"] = (b[0] + hx, b[1] + hz, b[2], b[3] + lean * 0.5, b[4] + hyaw, hroll)
    bs = base["spine"]
    p["spine"] = (bs[0] + lean * 0.7, bs[1] - 1.3 * hyaw, -hroll)
    p["head"] = (-3 - lean * 0.6, 0.6 * hyaw, 0)
    sw = cos(2 * pi * ph) * arm * fwd
    (u, f) = base["armR"]
    p["armR"] = ((u[0], u[1], u[2] + sw * 0.7), (f[0], f[1] + abs(sw) * 0.2, f[2] + sw * 0.6))
    (u, f) = base["armL"]
    p["armL"] = ((u[0], u[1], u[2] - sw * 0.7), (f[0], f[1] + abs(sw) * 0.2, f[2] - sw * 0.6))
    return p


def add_gait(name, T_, v, **kw):
    n = int(round(T_ * FPS))
    T2 = n / FPS
    clip(name, n, fn=lambda t: gait(t, T2, v, **kw), loop=True, speed=v)


RUN = dict(BASE, armR=((0.22, -0.92, -0.12), (0.15, -0.55, 0.80)), blade=(0.2, 0.1, 0.97),
           armL=((-0.25, -0.90, 0.0), (-0.12, -0.35, 0.92)), shield=(-0.85, 0.1, 0.5))
SPRINT = dict(BASE, armR=((0.25, -0.85, -0.35), (0.12, -0.80, -0.20)), blade=(0.15, -0.45, -0.88),
              armL=((-0.25, -0.90, 0.0), (-0.12, -0.25, 0.95)), shield=(-0.9, 0.1, 0.4))
CROUCH = dict(BASE, hips=(0, -0.26, 0, 22, 0, 0), spine=(18, 0, 0), head=(-28, 0, 0),
              armR=((0.25, -0.85, 0.25), (0.05, -0.45, 0.88)), blade=(0.2, -0.1, 0.97),
              armL=((-0.30, -0.80, 0.35), (0.15, -0.25, 0.95)), shield=(-0.5, 0.1, 0.85),
              footR=(0.15, 0.09, -0.18, 0, 20), footL=(-0.13, 0.09, 0.18, 0, -8))

add_gait("Walk_F", 0.96, 1.3, duty=0.60, step_h=0.07, drop=0.05, lean=3, arm=0.2, reach=(0.33, 0.40))
add_gait("Jog_F", 0.70, 3.7, duty=0.32, step_h=0.16, drop=0.065, bob=0.03, lean=11, arm=0.3, base=RUN, kick=30,
         reach=(0.32, 0.46))
add_gait("Sprint_F", 0.54, 6.2, duty=0.27, step_h=0.22, drop=0.08, bob=0.04, lean=20, arm=0.42, base=SPRINT,
         kick=50, hip_yaw=9, reach=(0.30, 0.50))
add_gait("Walk_B", 0.90, 1.2, ang=180, duty=0.60, step_h=0.06, drop=0.05, lean=-1, arm=0.1, reach=(0.30, 0.32))
add_gait("Crouch_Walk", 1.0, 1.25, duty=0.64, step_h=0.07, drop=0.0, lean=0, arm=0.08, base=CROUCH, width=0.13,
         reach=(0.36, 0.38))
for nm, ang in (("F", 0), ("FR", 45), ("R", 90), ("BR", 135), ("B", 180), ("BL", 225), ("L", 270), ("FL", 315)):
    add_gait("Strafe_" + nm, 0.62, 3.1, ang=ang, duty=0.34, step_h=0.12, drop=0.10, bob=0.025,
             lean=6 * cos(math.radians(ang)), arm=0.12, base=RUN, width=0.125, hip_yaw=4, reach=(0.30, 0.36))
add_gait("Boss_Walk", 1.3, 1.25, duty=0.62, step_h=0.08, drop=0.08, bob=0.03, lean=4, arm=0.0, base=BOSS,
         width=0.15, sway=0.04, toe_out=14, reach=(0.33, 0.40))


def breathe(base, amp=1.0, T_=3.0):
    def fn(t):
        p = dict(base)
        s = sin(2 * pi * t / T_)
        b = base["hips"]
        p["hips"] = (b[0] + 0.004 * s * amp, b[1] - 0.006 * (1 + s) * amp, b[2], b[3], b[4], b[5])
        sp = base["spine"]
        p["spine"] = (sp[0] + 1.6 * s * amp, sp[1], sp[2])
        p["head"] = (base["head"][0] - 1.2 * s * amp, 2.0 * sin(2 * pi * t / T_ / 2) * amp, 0)
        return p
    return fn


clip("Idle", 90, fn=breathe(BASE), loop=True)
clip("Crouch_Idle", 90, fn=breathe(CROUCH, 0.7), loop=True)
clip("Boss_Idle", 120, fn=breathe(BOSS, 1.4, 4.0), loop=True, base=BOSS)
clip("Ride_Idle", 60, fn=breathe(RIDE, 0.8, 2.0), loop=True, base=RIDE)

# ---------------------------------------------------------------- one-handed attacks
clip("Attack_L1", 32, hit=(10, 15), move=0.45, keys=[
    K(0),
    K(7, root=(0, 0.10, 0), hips=(0.03, -0.08, 0, 4, 12, 0), spine=(2, 38, 0), head=(-2, -25, 0),
      armR=((0.75, 0.30, -0.50), (0.20, 0.90, -0.30)), blade=(0.30, 0.50, -0.80),
      footL=foot(FL, dz=0.15, dy=0.06), footR=FR),
    K(11, root=(0, 0.38, 0), hips=(0, -0.10, 0, 8, -4, 0), spine=(8, -8, 0), head=(0, 5, 0),
      armR=((0.55, -0.05, 0.80), (0.02, 0.25, 0.97)), blade=(-0.40, 0.60, 0.70), footL=foot(FL, dz=0.48)),
    K(14, root=(0, 0.45, 0), hips=(-0.02, -0.12, 0, 10, -14, 0), spine=(12, -40, -4), head=(2, 30, 0),
      armR=((-0.10, -0.55, 0.80), (-0.60, -0.50, 0.60)), blade=(-0.85, -0.45, 0.25), footL=foot(FL, dz=0.50),
      footR=foot(FR, pitch=20)),
    K(19, hips=(-0.02, -0.11, 0, 9, -14, 0), spine=(12, -46, -4), blade=(-0.80, -0.55, -0.15),
      footR=foot(FR, pitch=25)),
    K(32, root=(0, 0.45, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      blade=BASE["blade"], footL=foot(FL, dz=0.57), footR=foot(FR, dz=0.45)),
])
clip("Attack_L2", 32, hit=(9, 14), move=0.40, keys=[
    K(0),
    K(6, root=(0, 0.05, 0), hips=(-0.02, -0.09, 0, 5, -12, 0), spine=(6, -42, 0), head=(0, 30, 0),
      armR=((-0.20, -0.50, 0.85), (-0.85, -0.05, 0.50)), blade=(-0.70, 0.30, -0.65), footR=foot(FR, dy=0.05, dz=0.2)),
    K(10, root=(0, 0.30, 0), hips=(0, -0.11, 0, 7, 2, 0), spine=(8, 0, 0), head=(0, 0, 0),
      armR=((0.40, -0.25, 0.88), (0.10, 0.05, 0.99)), blade=(-0.25, 0.12, 0.96), footR=foot(FR, dz=0.62)),
    K(13, root=(0, 0.40, 0), hips=(0.02, -0.12, 0, 8, 14, 0), spine=(8, 42, 3), head=(0, -30, 0),
      armR=((0.80, -0.30, 0.50), (0.85, -0.10, 0.50)), blade=(0.90, 0.10, -0.40), footR=foot(FR, dz=0.66),
      footL=foot(FL, pitch=20)),
    K(18, spine=(8, 48, 3), blade=(0.80, 0.0, -0.60), footL=foot(FL, pitch=25)),
    K(32, root=(0, 0.40, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      blade=BASE["blade"], footR=foot(FR, dz=0.40), footL=foot(FL, dz=0.40)),
])
clip("Attack_L3", 40, hit=(14, 19), move=0.65, keys=[
    K(0),
    K(10, root=(0, 0.12, 0), hips=(0.02, -0.05, 0, -4, 10, 0), spine=(-12, 16, 0), head=(4, -10, 0),
      armR=((0.40, 0.75, -0.25), (0.05, 0.75, -0.65)), blade=(0.0, 0.25, -0.97), footL=foot(FL, dy=0.10, dz=0.25),
      armL=((-0.45, -0.75, 0.3), (-0.3, -0.3, 0.9))),
    K(15, root=(0, 0.50, 0), hips=(0, -0.10, 0, 8, 0, 0), spine=(8, 0, 0), head=(0, 0, 0),
      armR=((0.30, 0.35, 0.88), (0.05, 0.55, 0.83)), blade=(0.0, 0.88, 0.47), footL=foot(FL, dz=0.72)),
    K(18, root=(0, 0.65, 0), hips=(0, -0.20, 0, 16, -6, 0), spine=(26, -10, 0), head=(-12, 6, 0),
      armR=((0.20, -0.45, 0.87), (0.0, -0.50, 0.87)), blade=(-0.05, -0.60, 0.80), footL=foot(FL, dz=0.78),
      footR=foot(FR, pitch=30, dz=0.15)),
    K(24, hips=(0, -0.21, 0, 16, -6, 0), spine=(27, -10, 0), blade=(-0.05, -0.68, 0.73),
      footR=foot(FR, pitch=30, dz=0.2)),
    K(40, root=(0, 0.65, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      armL=BASE["armL"], blade=BASE["blade"], footL=foot(FL, dz=0.77), footR=foot(FR, dz=0.65)),
])
clip("Attack_Heavy", 54, hit=(24, 30), move=0.95, keys=[
    K(0),
    K(16, root=(0, -0.05, 0), hips=(0.03, -0.16, 0, 6, 22, 0), spine=(4, 30, 0), head=(0, -30, 0),
      armR=((0.60, -0.55, -0.55), (0.30, -0.75, -0.60)), blade=(0.35, -0.30, -0.88), twoHand=1.0,
      footR=foot(FR, dz=-0.12)),
    K(21, root=(0, 0.25, 0), hips=(0.02, 0.0, 0, 0, 10, 0), spine=(-10, 12, 0), head=(4, -8, 0),
      armR=((0.45, 0.65, 0.0), (0.05, 0.85, -0.5)), blade=(0.0, 0.45, -0.89), twoHand=1.0,
      footL=foot(FL, dy=0.16, dz=0.45), footR=foot(FR, dz=0.0, pitch=30)),
    K(25, root=(0, 0.75, 0), hips=(0, -0.08, 0, 10, 0, 0), spine=(8, 0, 0), head=(0, 0, 0),
      armR=((0.28, 0.40, 0.87), (0.02, 0.60, 0.80)), blade=(0.0, 0.92, 0.38), footL=foot(FL, dz=0.98)),
    K(29, root=(0, 0.95, 0), hips=(0, -0.30, 0, 22, -4, 0), spine=(34, -6, 0), head=(-18, 0, 0),
      armR=((0.18, -0.55, 0.82), (0.0, -0.62, 0.78)), blade=(-0.03, -0.75, 0.66), footL=foot(FL, dz=1.10),
      footR=foot(FR, dz=0.45, pitch=35)),
    K(38, hips=(0, -0.31, 0, 22, -4, 0), spine=(35, -6, 0), twoHand=1.0, footR=foot(FR, dz=0.5, pitch=35)),
    K(54, root=(0, 0.95, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      blade=BASE["blade"], twoHand=0.0, footL=foot(FL, dz=1.07), footR=foot(FR, dz=0.95)),
])
clip("Attack_Run", 34, hit=(9, 14), move=1.30, base=RUN, keys=[
    K(0, hips=(0, -0.08, 0, 10, 0, 0), spine=(12, 0, 0)),
    K(6, root=(0, 0.45, 0), hips=(0.02, -0.14, 0, 8, 18, 0), spine=(10, 26, 0), head=(-6, -30, 0),
      armR=((0.50, -0.45, -0.72), (0.05, 0.02, 0.99)), blade=(0.0, 0.04, 1.0), footL=foot(FL, dz=0.70, dy=0.05)),
    K(10, root=(0, 1.05, 0), hips=(0, -0.22, 0, 14, -16, 0), spine=(14, -30, 0), head=(-10, 30, 0),
      armR=((0.22, -0.12, 0.96), (0.04, -0.03, 0.99)), blade=(0.0, -0.02, 1.0), footL=foot(FL, dz=1.45),
      footR=foot(FR, dz=0.35, pitch=40)),
    K(15, root=(0, 1.25, 0), hips=(0, -0.24, 0, 14, -18, 0), spine=(15, -32, 0), footL=foot(FL, dz=1.50),
      footR=foot(FR, dz=0.5, pitch=40)),
    K(34, root=(0, 1.30, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      armL=BASE["armL"], shield=BASE["shield"], blade=BASE["blade"], footL=foot(FL, dz=1.42),
      footR=foot(FR, dz=1.30)),
])

# ---------------------------------------------------------------- defence, reactions
BLOCK = dict(armL=((-0.30, -0.60, 0.74), (0.62, 0.30, 0.72)), shield=(-0.05, 0.05, 1.0),
             hips=(0, -0.09, 0, 5, -8, 0), spine=(10, -10, 0), head=(-6, 8, 0))
clip("Block_Idle", 60, fn=breathe(dict(BASE, **BLOCK), 0.5), loop=True)
clip("Block_Hit", 16, move=-0.25, keys=[
    K(0, **BLOCK),
    K(4, root=(0, -0.15, 0), hips=(0, -0.16, 0, -2, -8, 0), spine=(2, -14, 0),
      armL=((-0.30, -0.70, 0.60), (0.55, 0.45, 0.55)), shield=(-0.05, 0.25, 0.95),
      footR=foot(FR, dz=-0.30), footL=foot(FL, dz=-0.05)),
    K(16, root=(0, -0.25, 0), footR=foot(FR, dz=-0.25), footL=foot(FL, dz=-0.25), **BLOCK),
])
clip("Parry", 24, parry=[3 / FPS, 9 / FPS], keys=[
    K(0),
    K(4, hips=(0, -0.08, 0, 4, -14, 0), spine=(8, -24, 0), armL=((-0.15, -0.55, 0.82), (0.75, 0.25, 0.60)),
      shield=(0.35, 0.1, 0.93)),
    K(8, hips=(0, -0.08, 0, 4, 10, 0), spine=(6, 22, 0), armL=((-0.75, -0.30, 0.60), (-0.65, 0.35, 0.68)),
      shield=(-0.90, 0.20, 0.38)),
    K(13, spine=(6, 26, 0), armL=((-0.85, -0.30, 0.42), (-0.80, 0.30, 0.50)), shield=(-0.97, 0.15, 0.15)),
    K(24, hips=BASE["hips"], spine=BASE["spine"], armL=BASE["armL"], shield=BASE["shield"]),
])
clip("Hit_React", 18, move=-0.18, keys=[
    K(0),
    K(4, root=(0, -0.10, 0), hips=(0.02, -0.10, 0, -8, 10, 2), spine=(-14, 14, 4), head=(12, -12, 0),
      armR=((0.45, -0.85, -0.20), (0.35, -0.70, 0.55)), armL=((-0.50, -0.80, -0.10), (-0.40, -0.60, 0.65)),
      footR=foot(FR, dz=-0.22)),
    K(18, root=(0, -0.18, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      armL=BASE["armL"], footR=foot(FR, dz=-0.18), footL=foot(FL, dz=-0.18)),
])
clip("Stagger", 50, move=-0.70, keys=[
    K(0),
    K(6, root=(0, -0.30, 0), hips=(0.03, -0.14, 0, -14, 14, 3), spine=(-22, 18, 6), head=(18, -14, 0),
      armR=((0.70, -0.55, -0.35), (0.60, -0.70, 0.30)), blade=(0.55, -0.75, 0.30),
      armL=((-0.75, -0.50, -0.30), (-0.65, -0.65, 0.35)), footR=foot(FR, dz=-0.50), footL=foot(FL, dz=-0.10)),
    K(14, root=(0, -0.60, 0), hips=(0, -0.42, 0, 20, 4, 0), spine=(24, 0, 0), head=(14, 0, 0),
      armR=((0.35, -0.90, 0.20), (0.25, -0.85, 0.45)), blade=(0.45, -0.85, 0.25),
      armL=((-0.35, -0.90, 0.25), (-0.15, -0.80, 0.55)), footR=foot(FR, dz=-0.80), footL=foot(FL, dz=-0.52)),
    K(32, root=(0, -0.68, 0), hips=(0, -0.44, 0, 22, 4, 0), spine=(28, 0, 0), head=(18, 0, 0)),
    K(50, root=(0, -0.70, 0), hips=BASE["hips"], spine=BASE["spine"], head=BASE["head"], armR=BASE["armR"],
      armL=BASE["armL"], blade=BASE["blade"], footR=foot(FR, dz=-0.70), footL=foot(FL, dz=-0.70)),
])
DEAD = dict(hips=(0, -0.82, 0.55, 86, 6, 0), spine=(4, 8, 0), head=(-8, 40, 0), fkR=1.0, fkL=1.0,
            legR=((0.18, -0.98, -0.10), (0.10, -0.90, -0.42)), legL=((-0.22, -0.97, -0.05), (-0.05, -0.99, 0.10)),
            footR=foot(FR, pitch=45), footL=foot(FL, pitch=45),
            armR=((0.75, 0.10, 0.65), (0.50, 0.55, 0.65)), blade=(0.85, 0.05, 0.50),
            armL=((-0.80, -0.25, 0.55), (-0.30, 0.50, 0.80)), shield=(-0.3, 0.9, 0.3))
clip("Death", 66, keys=[
    K(0, fkR=0.0, fkL=0.0),
    K(8, hips=(0.02, -0.12, -0.08, -10, 8, 0), spine=(-16, 10, 0), head=(16, 0, 0),
      armR=((0.60, -0.70, -0.30), (0.50, -0.80, 0.30)), blade=(0.5, -0.8, 0.3)),
    K(24, hips=(0, -0.52, 0.02, 14, 4, 0), spine=(22, 0, 0), head=(20, 0, 0), fkR=0.0, fkL=0.0,
      footR=foot(FR, dz=-0.30, pitch=60), footL=foot(FL, dz=-0.35, pitch=60),
      armR=((0.30, -0.92, 0.20), (0.20, -0.90, 0.38)), armL=((-0.30, -0.92, 0.20), (-0.20, -0.90, 0.38))),
    K(34, hips=(0, -0.56, 0.10, 34, 4, 0), fkR=1.0, fkL=1.0,
      legR=((0.12, -0.55, 0.82), (0.05, -0.75, -0.65)), legL=((-0.12, -0.55, 0.82), (-0.05, -0.75, -0.65))),
    K(46, **DEAD),
    K(66, **DEAD),
])
clip("Roll", 24, move=3.3, iframes=[2 / FPS, 15 / FPS], keys=[
    K(0, fkR=0.0, fkL=0.0),
    K(4, root=(0, 0.45, 0), hips=(0, -0.42, 0.20, 70, 0, 0), spine=(40, 0, 0), head=(30, 0, 0), fkR=0.6, fkL=0.6,
      legR=((0.15, -0.30, 0.94), (0.05, -0.90, -0.42)), legL=((-0.15, -0.30, 0.94), (-0.05, -0.90, -0.42)),
      armR=((0.35, -0.30, 0.88), (-0.20, 0.30, 0.93)), blade=(0.6, 0.1, 0.79),
      armL=((-0.35, -0.30, 0.88), (0.25, 0.30, 0.92)), shield=(-0.9, 0.0, 0.4)),
    K(9, root=(0, 1.30, 0), hips=(0, -0.66, 0.0, 180, 0, 0), spine=(60, 0, 0), head=(40, 0, 0), fkR=1.0, fkL=1.0,
      legR=((0.16, 0.25, 0.95), (0.05, -0.99, -0.10)), legL=((-0.16, 0.25, 0.95), (-0.05, -0.99, -0.10))),
    K(14, root=(0, 2.25, 0), hips=(0, -0.60, -0.05, 290, 0, 0), spine=(55, 0, 0), head=(30, 0, 0), fkR=1.0,
      fkL=1.0, legR=((0.16, 0.15, 0.97), (0.05, -0.95, -0.30)), legL=((-0.16, 0.15, 0.97), (-0.05, -0.95, -0.30))),
    K(18, root=(0, 2.90, 0), hips=(0, -0.40, 0.0, 372, 0, 0), spine=(26, 0, 0), head=(4, 0, 0), fkR=0.0, fkL=0.0,
      footR=foot(FR, dz=2.95), footL=foot(FL, dz=2.95),
      armR=((0.28, -0.85, 0.25), (0.10, -0.60, 0.75)), blade=(0.2, -0.2, 0.95), armL=BASE["armL"],
      shield=BASE["shield"]),
    K(24, root=(0, 3.30, 0), hips=(0, -0.035, 0, 362, 0, 0), spine=BASE["spine"], head=BASE["head"],
      armR=BASE["armR"], blade=BASE["blade"], footR=foot(FR, dz=3.30), footL=foot(FL, dz=3.30)),
])
clip("Backstep", 16, move=-1.7, iframes=[1 / FPS, 8 / FPS], keys=[
    K(0),
    K(3, root=(0, -0.10, 0), hips=(0, -0.16, 0, 12, 0, 0), spine=(14, 0, 0)),
    K(8, root=(0, -1.20, 0), hips=(0, 0.02, 0, -4, 0, 0), spine=(-2, 0, 0), footR=foot(FR, dz=-1.35, dy=0.10),
      footL=foot(FL, dz=-1.05, dy=0.14)),
    K(12, root=(0, -1.65, 0), hips=(0, -0.18, 0, 10, 0, 0), spine=(12, 0, 0), footR=foot(FR, dz=-1.75),
      footL=foot(FL, dz=-1.62)),
    K(16, root=(0, -1.70, 0), hips=BASE["hips"], spine=BASE["spine"], footR=foot(FR, dz=-1.70),
      footL=foot(FL, dz=-1.70)),
])
clip("Drink", 48, keys=[
    K(0),
    K(10, armL=((-0.28, -0.70, 0.66), (0.30, 0.55, 0.78)), shield=(-0.85, 0.35, 0.40), head=(-4, -6, 0)),
    K(16, armL=((-0.30, -0.42, 0.86), (0.38, 0.90, 0.22)), shield=(-0.80, 0.55, -0.25), head=(-22, -6, 0),
      spine=(-4, 0, 0)),
    K(32, armL=((-0.30, -0.40, 0.87), (0.38, 0.91, 0.18)), shield=(-0.80, 0.52, -0.30), head=(-26, -6, 0),
      spine=(-6, 0, 0)),
    K(48, armL=BASE["armL"], shield=BASE["shield"], head=BASE["head"], spine=BASE["spine"]),
])
KNEEL = dict(hips=(0.02, -0.50, -0.05, 6, 0, 0), spine=(14, 0, 0), head=(10, 0, 0),
             footL=foot(FL, dz=0.16), footR=(0.14, 0.13, -0.42, 78, 6), toeR=60.0, kneeR=(0.1, -1.0, 0.25),
             armR=((0.25, -0.90, 0.30), (0.05, -0.75, 0.66)), blade=(0.05, -0.95, 0.30),
             armL=((-0.25, -0.75, 0.60), (0.15, -0.80, 0.58)), shield=(-0.9, 0.2, 0.3))
clip("Kneel_Down", 30, keys=[K(0, toeR=0.0, kneeR=(0.0, 0.25, 1.0)), K(30, **KNEEL)])
clip("Kneel_Idle", 90, fn=breathe(dict(BASE, **KNEEL), 0.6, 3.6), loop=True)
clip("Kneel_Up", 28, keys=[K(0, **KNEEL), K(28, toeR=0.0, kneeR=(0.0, 0.25, 1.0), **{k: BASE[k] for k in (
    "hips", "spine", "head", "footL", "footR", "armR", "armL", "blade", "shield")})])

# ---------------------------------------------------------------- mounted
clip("Ride_Attack_R", 30, hit=(10, 15), base=RIDE, keys=[
    K(0),
    K(8, spine=(0, 30, 6), head=(0, -10, 0), armR=((0.65, 0.55, -0.35), (0.25, 0.92, -0.20)), blade=(0.35, 0.60, -0.72)),
    K(12, spine=(12, 0, 14), armR=((0.80, -0.05, 0.55), (0.60, 0.10, 0.78)), blade=(0.55, 0.20, 0.81)),
    K(15, spine=(16, -22, 18), head=(0, 20, 0), armR=((0.62, -0.72, 0.30), (0.55, -0.80, 0.15)),
      blade=(0.50, -0.80, -0.33)),
    K(19, spine=(16, -24, 18), blade=(0.40, -0.70, -0.60)),
    K(30, spine=RIDE["spine"], head=RIDE["head"], armR=RIDE["armR"], blade=RIDE["blade"]),
])
clip("Ride_Attack_L", 32, hit=(11, 16), base=RIDE, keys=[
    K(0),
    K(9, spine=(0, -34, -4), head=(0, 26, 0), armR=((-0.05, 0.50, 0.85), (-0.75, 0.62, 0.20)),
      blade=(-0.55, 0.70, -0.45)),
    K(13, spine=(12, -44, -14), armR=((-0.30, 0.0, 0.95), (-0.85, 0.05, 0.50)), blade=(-0.80, 0.25, 0.55)),
    K(16, spine=(18, -50, -20), head=(0, 36, 0), armR=((-0.35, -0.50, 0.78), (-0.80, -0.55, 0.20)),
      blade=(-0.62, -0.75, -0.25)),
    K(20, spine=(18, -50, -20), blade=(-0.50, -0.70, -0.50)),
    K(32, spine=RIDE["spine"], head=RIDE["head"], armR=RIDE["armR"], blade=RIDE["blade"]),
])
STAND_BY = dict(hips=(-0.72, -1.50, 0.05, 2, 0, 0), fkR=1.0, fkL=1.0, spine=(4, 0, 0),
                legR=((0.06, -0.99, 0.02), (0.0, -0.99, -0.08)), legL=((-0.06, -0.99, 0.02), (0.0, -0.99, -0.08)),
                armL=((-0.2, -0.3, 0.9), (0.5, 0.6, 0.6)), armR=((0.3, -0.5, 0.8), (-0.1, 0.5, 0.85)))
OVER = dict(hips=(-0.34, -0.60, 0.02, 10, -10, 22), spine=(14, 0, -10), fkR=1.0, fkL=1.0,
            legR=((0.85, -0.05, 0.50), (0.60, -0.75, -0.25)), legL=((-0.25, -0.95, 0.15), (0.0, -0.98, -0.2)),
            armL=((-0.2, -0.5, 0.84), (0.5, -0.2, 0.84)), armR=((0.3, -0.6, 0.74), (-0.1, -0.2, 0.97)))
clip("Mount", 27, base=RIDE, keys=[K(0, **STAND_BY), K(5, **dict(STAND_BY, hips=(-0.72, -1.60, 0.05, 8, 0, 0))),
                                   K(15, **OVER), K(27, **{k: RIDE[k] for k in STAND_BY})])
clip("Dismount", 27, base=RIDE, keys=[K(0, **{k: RIDE[k] for k in STAND_BY}), K(11, **OVER),
                                      K(22, **dict(STAND_BY, hips=(-0.72, -1.62, 0.05, 8, 0, 0))), K(27, **STAND_BY)])

# ---------------------------------------------------------------- boss (two-handed)
BFR, BFL = BOSS["footR"], BOSS["footL"]
BOSS_REST = {k: BOSS[k] for k in ("hips", "spine", "head", "armR", "armL", "blade")}
clip("Boss_Sweep_R", 54, hit=(21, 28), move=0.9, base=BOSS, keys=[
    K(0),
    K(15, root=(0, 0.05, 0), hips=(0.04, -0.14, 0, 4, 30, 0), spine=(4, 44, 0), head=(0, -44, 0),
      armR=((0.85, -0.10, -0.50), (0.60, 0.30, -0.74)), blade=(0.70, 0.25, -0.67), footR=foot(BFR, dz=-0.10)),
    K(22, root=(0, 0.55, 0), hips=(0, -0.20, 0, 10, 4, 0), spine=(12, 6, 0), head=(0, 0, 0),
      armR=((0.55, -0.35, 0.76), (0.25, -0.20, 0.95)), blade=(0.55, -0.05, 0.83), footL=foot(BFL, dz=0.75)),
    K(27, root=(0, 0.85, 0), hips=(-0.03, -0.22, 0, 12, -24, 0), spine=(14, -46, -4), head=(0, 40, 0),
      armR=((-0.15, -0.50, 0.85), (-0.55, -0.30, 0.78)), blade=(-0.88, -0.15, 0.45), footL=foot(BFL, dz=0.95),
      footR=foot(BFR, dz=0.25, pitch=30)),
    K(34, spine=(14, -54, -4), blade=(-0.90, -0.30, -0.30), footR=foot(BFR, dz=0.35, pitch=30)),
    K(54, root=(0, 0.90, 0), footL=foot(BFL, dz=0.90), footR=foot(BFR, dz=0.90), **BOSS_REST),
])
clip("Boss_Sweep_L", 50, hit=(18, 25), move=0.8, base=BOSS, keys=[
    K(0),
    K(12, root=(0, 0.05, 0), hips=(-0.04, -0.14, 0, 4, -26, 0), spine=(6, -50, 0), head=(0, 44, 0),
      armR=((-0.20, -0.45, 0.87), (-0.80, 0.05, 0.60)), blade=(-0.80, 0.30, -0.52), footL=foot(BFL, dz=-0.05)),
    K(19, root=(0, 0.50, 0), hips=(0, -0.20, 0, 10, 0, 0), spine=(12, -4, 0), head=(0, 0, 0),
      armR=((0.30, -0.40, 0.87), (-0.10, -0.15, 0.98)), blade=(-0.45, 0.0, 0.89), footR=foot(BFR, dz=0.85)),
    K(24, root=(0, 0.75, 0), hips=(0.03, -0.22, 0, 12, 24, 0), spine=(14, 46, 4), head=(0, -40, 0),
      armR=((0.80, -0.35, 0.48), (0.75, -0.20, 0.63)), blade=(0.92, -0.10, 0.38), footR=foot(BFR, dz=1.0),
      footL=foot(BFL, dz=0.2, pitch=30)),
    K(31, spine=(14, 54, 4), blade=(0.88, -0.25, -0.40), footL=foot(BFL, dz=0.3, pitch=30)),
    K(50, root=(0, 0.80, 0), footL=foot(BFL, dz=0.80), footR=foot(BFR, dz=0.80), **BOSS_REST),
])
clip("Boss_Overhead", 60, hit=(27, 32), move=0.8, base=BOSS, keys=[
    K(0),
    K(18, root=(0, 0.0, 0), hips=(0, -0.04, 0, -8, 6, 0), spine=(-18, 8, 0), head=(8, 0, 0),
      armR=((0.40, 0.80, -0.10), (0.0, 0.85, -0.52)), blade=(-0.10, 0.30, -0.95), footL=foot(BFL, dy=0.12, dz=0.2)),
    K(27, root=(0, 0.60, 0), hips=(0, -0.12, 0, 10, 0, 0), spine=(10, 0, 0), head=(0, 0, 0),
      armR=((0.28, 0.45, 0.85), (-0.05, 0.60, 0.80)), blade=(-0.08, 0.90, 0.43), footL=foot(BFL, dz=0.80)),
    K(31, root=(0, 0.80, 0), hips=(0, -0.34, 0, 24, 0, 0), spine=(36, -4, 0), head=(-20, 0, 0),
      armR=((0.20, -0.55, 0.81), (-0.05, -0.65, 0.76)), blade=(-0.05, -0.80, 0.60), footL=foot(BFL, dz=0.95),
      footR=foot(BFR, dz=0.3, pitch=35)),
    K(42, hips=(0, -0.35, 0, 24, 0, 0), spine=(37, -4, 0), footR=foot(BFR, dz=0.35, pitch=35)),
    K(60, root=(0, 0.80, 0), footL=foot(BFL, dz=0.80), footR=foot(BFR, dz=0.80), **BOSS_REST),
])
clip("Boss_Thrust", 50, hit=(20, 26), move=1.3, base=BOSS, keys=[
    K(0),
    K(14, root=(0, -0.05, 0), hips=(0.04, -0.18, 0, 6, 34, 0), spine=(8, 30, 0), head=(-4, -60, 0),
      armR=((0.55, -0.45, -0.70), (-0.10, -0.05, 0.99)), blade=(-0.10, 0.02, 0.99), footR=foot(BFR, dz=-0.15)),
    K(21, root=(0, 0.95, 0), hips=(0, -0.26, 0, 16, -20, 0), spine=(16, -30, 0), head=(-12, 50, 0),
      armR=((0.25, -0.15, 0.95), (0.02, -0.05, 0.99)), blade=(0.0, -0.03, 1.0), footL=foot(BFL, dz=1.25),
      footR=foot(BFR, dz=0.2, pitch=40)),
    K(28, root=(0, 1.25, 0), hips=(0, -0.28, 0, 16, -22, 0), spine=(17, -32, 0), footL=foot(BFL, dz=1.45),
      footR=foot(BFR, dz=0.5, pitch=40)),
    K(50, root=(0, 1.30, 0), footL=foot(BFL, dz=1.30), footR=foot(BFR, dz=1.30), **BOSS_REST),
])
clip("Boss_Leap", 70, hit=(36, 41), move=3.2, base=BOSS, aoe=True, keys=[
    K(0),
    K(14, hips=(0, -0.40, 0, 24, 0, 0), spine=(20, 0, 0), head=(-20, 0, 0),
      armR=((0.35, -0.60, -0.70), (0.10, -0.85, -0.50)), blade=(0.15, -0.35, -0.92)),
    K(24, root=(0, 1.30, 0), hips=(0, 0.75, 0, -6, 0, 0), spine=(-22, 0, 0), head=(10, 0, 0),
      armR=((0.40, 0.80, -0.05), (0.0, 0.85, -0.52)), blade=(-0.10, 0.25, -0.96),
      footL=foot(BFL, dy=0.85, dz=1.25, pitch=40), footR=foot(BFR, dy=0.70, dz=1.05, pitch=45)),
    K(32, root=(0, 2.70, 0), hips=(0, 0.45, 0, 10, 0, 0), spine=(6, 0, 0), head=(0, 0, 0),
      armR=((0.28, 0.50, 0.82), (-0.05, 0.62, 0.78)), blade=(-0.08, 0.92, 0.38),
      footL=foot(BFL, dy=0.45, dz=2.95, pitch=20), footR=foot(BFR, dy=0.55, dz=2.55, pitch=40)),
    K(37, root=(0, 3.15, 0), hips=(0, -0.42, 0, 26, 0, 0), spine=(38, -4, 0), head=(-22, 0, 0),
      armR=((0.20, -0.58, 0.79), (-0.05, -0.68, 0.73)), blade=(-0.05, -0.84, 0.54), footL=foot(BFL, dz=3.30),
      footR=foot(BFR, dz=2.95)),
    K(50, hips=(0, -0.44, 0, 26, 0, 0), spine=(39, -4, 0)),
    K(70, root=(0, 3.20, 0), footL=foot(BFL, dz=3.20), footR=foot(BFR, dz=3.20), **BOSS_REST),
])
clip("Boss_Roar", 80, base=BOSS, keys=[
    K(0),
    K(16, hips=(0, -0.22, 0, 14, 0, 0), spine=(24, 0, 0), head=(14, 0, 0), twoHand=1.0),
    K(28, hips=(0, -0.02, 0, -10, 0, 0), spine=(-24, 0, 0), head=(-26, 0, 0), twoHand=0.0,
      armR=((0.80, 0.10, -0.20), (0.75, -0.55, 0.35)), blade=(0.70, -0.65, 0.30),
      armL=((-0.85, 0.05, -0.15), (-0.70, 0.60, 0.40))),
    K(58, hips=(0, -0.03, 0, -11, 0, 0), spine=(-26, 0, 0), head=(-28, 0, 0), twoHand=0.0,
      armR=((0.82, 0.12, -0.22), (0.75, -0.55, 0.35)), blade=(0.70, -0.65, 0.30),
      armL=((-0.87, 0.07, -0.17), (-0.70, 0.60, 0.40))),
    K(80, twoHand=1.0, **BOSS_REST),
])
BOSS_KNEEL = dict(hips=(0.02, -0.50, -0.05, 14, 0, 0), spine=(26, 0, 0), head=(34, 0, 0),
                  footL=foot(BFL, dz=0.0), footR=(0.16, 0.13, -0.50, 78, 10), toeR=60.0, kneeR=(0.1, -1.0, 0.25),
                  armR=((0.15, -0.55, 0.82), (-0.30, 0.45, 0.84)), blade=(0.0, -1.0, 0.05))
clip("Boss_Kneel", 90, fn=breathe(dict(BOSS, **BOSS_KNEEL), 0.5, 4.5), loop=True, base=BOSS)
clip("Boss_Rise", 84, base=BOSS, keys=[
    K(0, **BOSS_KNEEL),
    K(24, **dict(BOSS_KNEEL, head=(-6, 0, 0), spine=(18, 0, 0))),
    K(60, toeR=0.0, kneeR=(0.0, 0.25, 1.0), footR=BFR, footL=BFL, hips=(0, -0.10, 0, 8, 6, 0), spine=(10, 4, 0),
      head=(-4, 0, 0), armR=((0.25, -0.75, 0.60), (-0.25, 0.10, 0.96)), blade=(-0.30, 0.70, 0.65)),
    K(84, **BOSS_REST),
])
clip("Boss_Stagger", 70, move=-0.5, base=BOSS, keys=[
    K(0),
    K(8, root=(0, -0.25, 0), hips=(0.03, -0.16, 0, -14, 14, 3), spine=(-22, 18, 6), head=(18, -14, 0),
      blade=(0.30, -0.55, 0.78), footR=foot(BFR, dz=-0.45)),
    K(20, root=(0, -0.48, 0), hips=(0, -0.48, 0, 22, 4, 0), spine=(28, 0, 0), head=(20, 0, 0),
      armR=((0.20, -0.70, 0.68), (-0.25, 0.15, 0.95)), blade=(0.0, -0.98, 0.20), footR=foot(BFR, dz=-0.70),
      footL=foot(BFL, dz=-0.40)),
    K(50, root=(0, -0.50, 0), hips=(0, -0.50, 0, 24, 4, 0), spine=(30, 0, 0)),
    K(70, root=(0, -0.50, 0), footR=foot(BFR, dz=-0.50), footL=foot(BFL, dz=-0.50), **BOSS_REST),
])
clip("Boss_Death", 100, base=BOSS, keys=[
    K(0),
    K(14, hips=(0.02, -0.14, -0.10, -12, 8, 0), spine=(-20, 10, 0), head=(20, 0, 0), twoHand=1.0),
    K(36, hips=(0, -0.52, 0.0, 16, 4, 0), spine=(26, 0, 0), head=(24, 0, 0), twoHand=0.0,
      footR=foot(BFR, dz=-0.25, pitch=60), footL=foot(BFL, dz=-0.40, pitch=60), fkR=0.0, fkL=0.0,
      armR=((0.25, -0.80, 0.55), (-0.10, -0.20, 0.97)), blade=(0.0, -0.99, 0.10),
      armL=((-0.30, -0.92, 0.20), (-0.20, -0.90, 0.38))),
    K(60, hips=(0, -0.54, 0.02, 20, 4, 0), spine=(34, 0, 0), head=(30, 0, 0), fkR=0.0, fkL=0.0),
    K(70, hips=(0, -0.58, 0.12, 36, 4, 0), fkR=1.0, fkL=1.0,
      legR=((0.12, -0.55, 0.82), (0.05, -0.75, -0.65)), legL=((-0.12, -0.55, 0.82), (-0.05, -0.75, -0.65))),
    K(84, **{k: v for k, v in DEAD.items() if k != "shield"}),
    K(100, **{k: v for k, v in DEAD.items() if k != "shield"}),
])


def build(rig_ob, only=None):
    rig = Rig(rig_ob)
    for name, c in CLIPS.items():
        if only and name not in only:
            continue
        base = c["base"]
        if c["fn"]:
            fn = c["fn"]
        else:
            keys = list(c["keys"])
            fn = (lambda keys, base: lambda t: sample(keys, base, t))(keys, base)
        bake(rig, name, c["length"], fn, FPS)
    path = "/Users/admin/Downloads/elden_fable/elden_fable/Assets/Resources/anim_meta.json"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w") as f:
        json.dump({"clips": [dict(name=k, **v) for k, v in META.items()]}, f, indent=1)
    print("baked", len(CLIPS) if not only else len(only), "clips")
