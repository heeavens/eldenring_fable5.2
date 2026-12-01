"""Downloads CC0 Poly Haven textures/models and packs HDRP mask maps.

Texture sets land in Assets/Art/Textures/<set>/ as <set>_diff.jpg, <set>_nor.jpg (OpenGL), <set>_mask.png
(R metal, G AO, B height, A smoothness). Model sources land in SourceArt/polyhaven/<id>/ for Blender.
"""
import json, os, sys, urllib.request, concurrent.futures, threading
from PIL import Image

ROOT = "/Users/admin/Downloads/elden_fable/elden_fable"
TEX = os.path.join(ROOT, "Assets/Art/Textures")
SRC = os.path.join(ROOT, "SourceArt/polyhaven")
UA = {"User-Agent": "asset-fetch/1.0"}
LOCK = threading.Lock()

TEXTURES = """castle_wall_slates medieval_blocks_03 stone_brick_wall_001 rock_wall_08 cobblestone_floor_08
monastery_stone_floor stone_tiles mossy_cobblestone medieval_wood dark_wooden_planks weathered_brown_planks
wood_planks_dirt roof_slates_03 forrest_ground_01 sparse_grass forest_leaves_02 rocky_trail mud_forest rock_face
mossy_rock lichen_rock metal_plate_02 brown_leather leather_red_02 rough_linen poly_wool_herringbone hessian_230
velour_velvet bark_willow pine_bark aerial_grass_rock""".split()

MODELS_2K = """large_castle_door large_iron_gate gothic_statue GothicCabinet_01 boulder_01 rock_face_01 rock_face_02
rock_moss_set_01 rock_moss_set_02 namaqualand_boulder_03 namaqualand_boulder_04 namaqualand_cliff_01 mountainside
dead_tree_trunk tree_stump_01 stone_fire_pit treasure_chest WoodenTable_01 wooden_table_02 wine_barrel_01
Chandelier_03""".split()
MODELS_1K = """Barrel_01 wooden_crate_01 wooden_crate_02 wooden_bucket_01 wooden_lantern_01 Lantern_01
lantern_chandelier_01 brass_candleholders wooden_candlestick WoodenChair_01 wooden_stool_01 marble_bust_01
brass_goblets jug_01 ceramic_vase_01 kite_shield antique_estoc dry_branches_medium_01 fern_02 shrub_03 shrub_04
weed_plant_02 nettle_plant""".split()
EXTRA_MAPS = {"jacaranda_tree": ["leaves_diff", "leaves_alpha", "leaves_nor_gl", "leaves_arm"],
              "tree_small_02": []}


def get(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for attempt in range(3):
        try:
            data = urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120).read()
            with open(path + ".part", "wb") as f:
                f.write(data)
            os.replace(path + ".part", path)
            return path
        except Exception as e:
            err = e
    print("FAILED", url, err, flush=True)
    return None


def api(kind, name):
    cache = os.path.join(SRC, "_api", "%s_%s.json" % (kind, name))
    if not os.path.exists(cache):
        get("https://api.polyhaven.com/%s/%s" % (kind, name), cache)
    return json.load(open(cache))


def pack_mask(arm_path, disp_path, out_path, rough_path=None, ao_path=None):
    if os.path.exists(out_path):
        return
    if arm_path and os.path.exists(arm_path):
        arm = Image.open(arm_path).convert("RGB")
        ao, rough, metal = arm.split()
    else:
        rough = Image.open(rough_path).convert("L")
        ao = Image.open(ao_path).convert("L").resize(rough.size) if ao_path and os.path.exists(ao_path) else Image.new("L", rough.size, 255)
        metal = Image.new("L", rough.size, 0)
    smooth = rough.point(lambda v: 255 - v)
    if disp_path and os.path.exists(disp_path):
        height = Image.open(disp_path).convert("L").resize(rough.size)
    else:
        height = Image.new("L", rough.size, 128)
    Image.merge("RGBA", (metal, ao, height, smooth)).save(out_path, compress_level=3)


def texture_set(name, res="2k"):
    files = api("files", name)
    info = api("info", name)
    d = os.path.join(TEX, name)
    raw = os.path.join(SRC, "_raw", name)

    def url(key, fmt="jpg"):
        try:
            return files[key][res][fmt]["url"]
        except KeyError:
            return None
    diff = get(url("Diffuse"), os.path.join(d, name + "_diff.jpg")) if url("Diffuse") else None
    nor = get(url("nor_gl"), os.path.join(d, name + "_nor.jpg")) if url("nor_gl") else None
    arm = get(url("arm"), os.path.join(raw, "arm.jpg")) if url("arm") else None
    rough = ao = None
    if not arm:
        rough = get(url("Rough"), os.path.join(raw, "rough.jpg")) if url("Rough") else None
        ao = get(url("AO"), os.path.join(raw, "ao.jpg")) if url("AO") else None
    disp = get(url("Displacement"), os.path.join(raw, "disp.jpg")) if url("Displacement") else None
    if arm or rough:
        pack_mask(arm, disp, os.path.join(d, name + "_mask.png"), rough, ao)
    dims = info.get("dimensions") or [1000, 1000]
    with LOCK:
        MANIFEST[name] = {"size": round(dims[0] / 1000.0, 3), "alpha": False, "tiling": True}
    print("tex", name, flush=True)


def model(name, res):
    files = api("files", name)
    g = files["gltf"][res]["gltf"]
    d = os.path.join(SRC, name)
    get(g["url"], os.path.join(d, name + ".gltf"))
    sets = {}
    for rel, meta in g.get("include", {}).items():
        p = get(meta["url"], os.path.join(d, rel))
        if rel.startswith("textures/") and p:
            base = os.path.basename(rel)
            for tag in ("_diff_", "_nor_gl_", "_arm_", "_rough_", "_metal_", "_ao_", "_alpha_", "_emission_"):
                if tag in base:
                    sets.setdefault(base.split(tag)[0], {})[tag.strip("_")] = p
    for key in EXTRA_MAPS.get(name, []):
        if key in files and res in files[key]:
            fmt = "png" if "alpha" in key else "jpg"
            p = get(files[key][res][fmt]["url"], os.path.join(d, "textures", "%s_%s_%s.%s" % (name, key, res, fmt)))
            part, kind = key.split("_", 1)
            sets.setdefault("%s_%s" % (name, part), {})[kind] = p
    # Leaf alpha maps are separate files; fetch them for any part that has one.
    for key in files:
        if key.endswith("_alpha") or key == "alpha":
            part = key[:-6].strip("_")
            sname = name + ("_" + part if part else "")
            if sname in sets and "alpha" not in sets[sname] and res in files[key]:
                sets[sname]["alpha"] = get(files[key][res]["png"]["url"],
                                           os.path.join(d, "textures", "%s_alpha_%s.png" % (sname, res)))
    for sname, maps in sets.items():
        out = os.path.join(TEX, sname)
        os.makedirs(out, exist_ok=True)
        has_alpha = False
        if "diff" in maps:
            dst = os.path.join(out, sname + "_diff." + ("png" if "alpha" in maps else "jpg"))
            if not os.path.exists(dst):
                img = Image.open(maps["diff"])
                if "alpha" in maps and maps["alpha"]:
                    a = Image.open(maps["alpha"]).convert("L").resize(img.size)
                    img = img.convert("RGB")
                    img.putalpha(a)
                    img.save(dst, compress_level=3)
                else:
                    img.convert("RGB").save(dst, quality=92)
            has_alpha = "alpha" in maps
        if "nor_gl" in maps:
            dst = os.path.join(out, sname + "_nor.jpg")
            if not os.path.exists(dst):
                Image.open(maps["nor_gl"]).convert("RGB").save(dst, quality=92)
        if "arm" in maps or "rough" in maps:
            pack_mask(maps.get("arm"), None, os.path.join(out, sname + "_mask.png"), maps.get("rough"), maps.get("ao"))
        with LOCK:
            MANIFEST[sname] = {"size": 1.0, "alpha": has_alpha, "tiling": False}
    print("model", name, list(sets), flush=True)


def leaves_only(name, res="2k"):
    """Only the leaf atlas of a tree asset, for the procedural tree generator."""
    files = api("files", name)
    d = os.path.join(SRC, name, "textures")
    maps = {}
    for key, kind, fmt in (("leaves_diff", "diff", "jpg"), ("leaves_alpha", "alpha", "png"),
                           ("leaves_nor_gl", "nor_gl", "jpg"), ("leaves_arm", "arm", "jpg")):
        if key in files and res in files[key]:
            maps[kind] = get(files[key][res][fmt]["url"], os.path.join(d, "%s_%s.%s" % (name, key, fmt)))
    sname = name + "_leaves"
    out = os.path.join(TEX, sname)
    os.makedirs(out, exist_ok=True)
    dst = os.path.join(out, sname + "_diff.png")
    if not os.path.exists(dst) and "diff" in maps:
        img = Image.open(maps["diff"]).convert("RGB")
        if maps.get("alpha"):
            img.putalpha(Image.open(maps["alpha"]).convert("L").resize(img.size))
        img.save(dst, compress_level=3)
    if "nor_gl" in maps and not os.path.exists(os.path.join(out, sname + "_nor.jpg")):
        Image.open(maps["nor_gl"]).convert("RGB").save(os.path.join(out, sname + "_nor.jpg"), quality=92)
    if "arm" in maps:
        pack_mask(maps["arm"], None, os.path.join(out, sname + "_mask.png"))
    with LOCK:
        MANIFEST[sname] = {"size": 1.0, "alpha": True, "tiling": False}
    print("leaves", name, list(maps), flush=True)


MANIFEST = {}
if __name__ == "__main__":
    mpath = os.path.join(TEX, "sets.json")
    if os.path.exists(mpath):
        MANIFEST.update({s["name"]: {k: v for k, v in s.items() if k != "name"} for s in json.load(open(mpath))["sets"]})
    jobs = [(texture_set, (t,)) for t in TEXTURES]
    jobs += [(model, (m, "2k")) for m in MODELS_2K] + [(model, (m, "1k")) for m in MODELS_1K]
    jobs += [(leaves_only, ("jacaranda_tree",)), (leaves_only, ("tree_small_02",)), (leaves_only, ("island_tree_02",))]

    def run(job):
        try:
            job[0](*job[1])
        except Exception as e:
            print("ERROR", job[1], repr(e), flush=True)
    with concurrent.futures.ThreadPoolExecutor(6) as ex:
        list(ex.map(run, jobs))
    os.makedirs(TEX, exist_ok=True)
    json.dump({"sets": [dict(name=k, **v) for k, v in sorted(MANIFEST.items())]}, open(mpath, "w"), indent=1)
    print("DONE", len(MANIFEST), "sets", flush=True)
