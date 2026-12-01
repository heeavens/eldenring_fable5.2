"""Rebuilds and exports humanoid characters, weapons and the shared animation set."""
import bpy, sys, importlib, os
sys.path.insert(0, "/Users/admin/Downloads/elden_fable/elden_fable/SourceArt/scripts")
import lib, build_humanoid, build_weapons, anim_lib, anim_humanoid


def run():
    for m in (lib, build_humanoid, build_weapons, anim_lib, anim_humanoid):
        importlib.reload(m)
    arm, chars = build_humanoid.build_all()
    wp = build_weapons.build_all()
    out = os.path.join(lib.EXPORT, "Characters")
    # Meshes first, in rest pose and without animation data.
    for key, ob in chars.items():
        lib.export_fbx(os.path.join(out, "Char_%s.fbx" % key.capitalize()), [arm, ob], anim=False)
    for name, ob in wp.items():
        loc = ob.location.copy()
        ob.location = (0, 0, 0)
        lib.export_fbx(os.path.join(lib.EXPORT, "Weapons", name + ".fbx"), [ob], static=True)
        ob.location = loc
    anim_humanoid.build(arm)
    lib.export_fbx(os.path.join(out, "Humanoid_Anims.fbx"), [arm], anim=True)
    for k, o in chars.items():
        o.hide_set(k != "hero")
    build_weapons.attach_preview(arm, wp["Sword_Long"], wp["Shield_Heater"])
    arm.animation_data.action = bpy.data.actions["Idle"]
    bpy.ops.wm.save_mainfile()
    return arm, chars, wp
