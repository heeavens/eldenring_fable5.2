using System.Collections.Generic;
using Ashfall;
using UnityEditor;
using UnityEngine;

// Interactables, fixtures, props, trees and rocks as prefabs under Assets/Prefabs/World.
public static class WorldPrefabs
{
    public const string Dir = "Assets/Prefabs/World/";
    const string PropModels = "Assets/Art/Models/Props/";
    const string EnvModels = "Assets/Art/Models/Environment/";

    static void EnsureFolder(string path)
    {
        path = path.TrimEnd('/');
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    static GameObject Model(string path, Transform parent = null)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (src == null) { Debug.LogWarning("Missing model " + path); return new GameObject("Missing"); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    static GameObject Save(GameObject go, string name, string dir = Dir)
    {
        EnsureFolder(dir);
        go.name = name;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, dir + name + ".prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    static Bounds RenderBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.5f);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static BoxCollider FitBox(GameObject go, float shrink = 0.92f)
    {
        var b = RenderBounds(go);
        var box = go.AddComponent<BoxCollider>();
        box.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = b.size * shrink;
        Vector3 ls = go.transform.lossyScale;
        box.size = new Vector3(s.x / ls.x, s.y / ls.y, s.z / ls.z);
        return box;
    }

    // ------------------------------------------------------------ fire
    public static GameObject Flame(Transform parent, Vector3 localPos, float scale, float lumen, float range, bool shadows, bool sound)
    {
        var root = new GameObject("Flame");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;

        var fire = new GameObject("Fire");
        fire.transform.SetParent(root.transform, false);
        fire.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = fire.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * scale, 1.1f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.55f * scale, 0.95f * scale);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        main.startColor = new Color(1f, 0.82f, 0.55f, 1f);
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission;
        em.rateOverTime = 20f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 7f;
        sh.radius = 0.11f * scale;
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = 4;
        sheet.numTilesY = 4;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.18f), 0.5f), new GradientColorKey(new Color(0.5f, 0.1f, 0.03f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.7f, 1f, 0.35f));
        var r = fire.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = SceneBuilder.FxFlame();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var embers = new GameObject("Embers");
        embers.transform.SetParent(root.transform, false);
        embers.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var es = embers.AddComponent<ParticleSystem>();
        var emain = es.main;
        emain.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
        emain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * scale, 1.7f * scale);
        emain.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        emain.startColor = new Color(1f, 0.6f, 0.2f, 1f);
        emain.maxParticles = 40;
        emain.simulationSpace = ParticleSystemSimulationSpace.World;
        var eem = es.emission;
        eem.rateOverTime = 5f * scale;
        var esh = es.shape;
        esh.shapeType = ParticleSystemShapeType.Cone;
        esh.angle = 16f;
        esh.radius = 0.14f * scale;
        var en = es.noise;
        en.enabled = true;
        en.strength = 0.5f;
        en.frequency = 0.8f;
        var ecol = es.colorOverLifetime;
        ecol.enabled = true;
        var eg = new Gradient();
        eg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        ecol.color = eg;
        var er = embers.GetComponent<ParticleSystemRenderer>();
        er.sharedMaterial = SceneBuilder.FxAdditive();
        er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var light = SceneBuilder.PointLight(root.transform, new Vector3(0f, 0.35f * scale, 0f), new Color(1f, 0.62f, 0.3f), lumen, range, shadows);
        var flicker = light.gameObject.AddComponent<FlameFlicker>();
        flicker.target = light;
        if (sound)
        {
            var loop = root.AddComponent<LoopEmitter>();
            loop.clipId = "fire_loop";
            loop.volume = 0.5f;
        }
        return root;
    }

    static GameObject Glow(Transform parent, Color color, float lumen, float range, float rate)
    {
        var root = new GameObject("Glow");
        root.transform.SetParent(parent, false);
        root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = root.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
        main.startColor = color;
        main.maxParticles = 40;
        var em = ps.emission;
        em.rateOverTime = rate;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.25f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = root.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = SceneBuilder.FxAdditive();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SceneBuilder.PointLight(root.transform, Vector3.zero, color, lumen, range, false);
        return root;
    }

    // ------------------------------------------------------------ build
    public static string BuildAll()
    {
        int count = 0;
        // Wayfire.
        var w = new GameObject("Wayfire");
        Model(PropModels + "stone_fire_pit.fbx", w.transform);
        var wf = w.AddComponent<Wayfire>();
        wf.radius = 3.2f;
        wf.flame = Flame(w.transform, new Vector3(0f, 0.3f, 0f), 1.5f, 16000f, 20f, true, true);
        var spawn = new GameObject("Spawn").transform;
        spawn.SetParent(w.transform, false);
        spawn.localPosition = new Vector3(0f, 0f, -1.9f);
        wf.spawn = spawn;
        var wc = w.AddComponent<CapsuleCollider>();
        wc.radius = 0.7f;
        wc.height = 0.9f;
        wc.center = new Vector3(0f, 0.3f, 0f);
        Save(w, "Wayfire"); count++;

        // Brazier and wall torch.
        var b = new GameObject("Brazier");
        Model(PropModels + "Fixture_Brazier.fbx", b.transform);
        Flame(b.transform, new Vector3(0f, 1.3f, 0f), 1.0f, 18000f, 18f, false, true);
        var bc = b.AddComponent<CapsuleCollider>();
        bc.radius = 0.45f;
        bc.height = 1.4f;
        bc.center = new Vector3(0f, 0.7f, 0f);
        Save(b, "Brazier"); count++;

        var t = new GameObject("Torch");
        Model(PropModels + "Fixture_Sconce.fbx", t.transform);
        Flame(t.transform, new Vector3(0f, 0.52f, 0.35f), 0.42f, 8400f, 13.5f, false, false);
        Save(t, "Torch"); count++;

        // Chandelier on a chain.
        var c = new GameObject("Chandelier");
        var cm = Model(PropModels + "Chandelier_03.fbx", c.transform);
        cm.transform.localScale = Vector3.one * 3f;
        var chain = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(chain.GetComponent<Collider>());
        chain.name = "Chain";
        chain.transform.SetParent(c.transform, false);
        chain.transform.localPosition = new Vector3(0f, 3.1f + 6f, 0f);
        chain.transform.localScale = new Vector3(0.05f, 6f, 0.05f);
        chain.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetPipeline.MaterialRoot + "/Env_Iron.mat");
        var cl = SceneBuilder.PointLight(c.transform, new Vector3(0f, 1.4f, 0f), new Color(1f, 0.72f, 0.42f), 48000f, 36f, false);
        cl.gameObject.AddComponent<FlameFlicker>().amount = 0.08f;
        Save(c, "Chandelier"); count++;

        // Chest.
        var ch = Model(PropModels + "treasure_chest.fbx");
        var chest = ch.AddComponent<Chest>();
        chest.lid = TransformUtil.FindDeep(ch.transform, "Lid");
        chest.radius = 2.2f;
        FitBox(ch);
        Save(ch, "Chest"); count++;

        // Pickup and ember remnant live in Resources so gameplay can spawn them.
        var p = new GameObject("Pickup");
        p.AddComponent<Pickup>().radius = 2.0f;
        Glow(p.transform, new Color(0.75f, 0.85f, 1f), 260f, 4.5f, 8f);
        Save(p, "Pickup", "Assets/Resources/Prefabs/"); count++;
        var rem = new GameObject("EmberRemnant");
        rem.AddComponent<EmberRemnant>().radius = 2.4f;
        Glow(rem.transform, new Color(1f, 0.6f, 0.2f), 900f, 7f, 16f);
        Save(rem, "EmberRemnant", "Assets/Resources/Prefabs/"); count++;

        // Inner door (key-locked, doubles as the arena seal) and the reliquary gate.
        var d = new GameObject("Door_Inner");
        var dm = Model(PropModels + "large_castle_door.fbx", d.transform);
        dm.transform.localScale = Vector3.one * 3f;
        var gate = d.AddComponent<Gate>();
        gate.leaves = new[] { TransformUtil.FindDeep(d.transform, "Leaf_L"), TransformUtil.FindDeep(d.transform, "Leaf_R") };
        gate.openOffset = Vector3.zero;
        gate.openEuler = new Vector3(0f, 100f, 0f);
        gate.seconds = 2.6f;
        var blocker = new GameObject("Blocker");
        blocker.transform.SetParent(d.transform, false);
        var bb = blocker.AddComponent<BoxCollider>();
        bb.center = new Vector3(0f, 4.5f, 0f);
        bb.size = new Vector3(6.4f, 9f, 0.7f);
        gate.blocker = bb;
        var ld = d.AddComponent<LockedDoor>();
        ld.gate = gate;
        ld.radius = 4.5f;
        Save(d, "Door_Inner"); count++;

        var rg = new GameObject("Gate_Reward");
        var rm = Model(PropModels + "large_iron_gate.fbx", rg.transform);
        rm.transform.localScale = new Vector3(3.05f, 3.05f, 1.9f);
        var gate2 = rg.AddComponent<Gate>();
        gate2.leaves = new[] { TransformUtil.FindDeep(rg.transform, "Leaf_L"), TransformUtil.FindDeep(rg.transform, "Leaf_R") };
        gate2.openOffset = Vector3.zero;
        gate2.openEuler = new Vector3(0f, 95f, 0f);
        var blocker2 = new GameObject("Blocker");
        blocker2.transform.SetParent(rg.transform, false);
        var bb2 = blocker2.AddComponent<BoxCollider>();
        bb2.center = new Vector3(0f, 2.8f, 0f);
        bb2.size = new Vector3(9.2f, 5.6f, 0.5f);
        gate2.blocker = bb2;
        Save(rg, "Gate_Reward"); count++;

        // Plain props.
        var breakable = new HashSet<string> { "Barrel_01", "wooden_crate_01", "wooden_crate_02", "wooden_bucket_01", "wine_barrel_01" };
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models/Props" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith("Fixture_") && name != "Fixture_Menhir") continue;
            if (name == "treasure_chest" || name == "large_castle_door" || name == "large_iron_gate" || name == "stone_fire_pit") continue;
            var go = Model(path);
            var size = RenderBounds(go).size;
            if (size.magnitude > 0.5f) FitBox(go);
            if (breakable.Contains(name))
            {
                var br = go.AddComponent<Breakable>();
                br.lootItem = name.Contains("crate") ? "mat_iron" : "herb_moorwort";
                br.lootChance = 0.25f;
            }
            Save(go, "Prop_" + name); count++;
        }

        // Rocks, trees, plants.
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models/Environment" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name == "Castle") continue;
            var go = Model(path);
            bool tree = name.StartsWith("Tree_");
            bool plant = name.StartsWith("Grass_") || name.StartsWith("fern") || name.StartsWith("shrub") || name.StartsWith("nettle") || name.StartsWith("weed") || name.StartsWith("dry_");
            if (tree)
            {
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = 0.4f;
                cap.height = 6f;
                cap.center = new Vector3(0f, 3f, 0f);
            }
            else if (!plant)
            {
                // Collide against the coarsest LOD rather than the visual mesh.
                MeshFilter last = null;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                    if (last == null || mf.sharedMesh.triangles.Length < last.sharedMesh.triangles.Length) last = mf;
                if (last != null)
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = last.sharedMesh;
                }
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                if (plant && name.StartsWith("Grass_")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, plant ? 0 : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            Save(go, "Env_" + name); count++;
        }
        AssetDatabase.SaveAssets();
        return "world prefabs: " + count;
    }
}
