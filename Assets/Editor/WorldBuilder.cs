using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Ashfall;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// Generates the open world: terrain, foliage, the castle with its gameplay markers, and lighting.
public static partial class SceneBuilder
{
    const float Size = 1024f, MaxHeight = 220f, H0 = 60f;
    const int Res = 1025;
    static readonly Vector3 Gate = new Vector3(512f, H0, 640f);
    static readonly Vector2[] Road =
    {
        new Vector2(512, 150), new Vector2(505, 220), new Vector2(478, 300), new Vector2(470, 345), new Vector2(496, 420),
        new Vector2(528, 480), new Vector2(520, 540), new Vector2(512, 562), new Vector2(512, 582)
    };
    static Terrain terrain;
    static System.Random rng;

    static float Fbm(float x, float z, float freq, int octaves, float seed)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += (Mathf.PerlinNoise(x * freq + seed, z * freq + seed * 1.7f) - 0.5f) * 2f * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return sum / norm;
    }

    static float RoundRect(float x, float z, float hx, float hz, float r)
    {
        float dx = Mathf.Abs(x) - (hx - r), dz = Mathf.Abs(z) - (hz - r);
        float outside = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dz, 0f)).magnitude;
        return outside + Mathf.Min(Mathf.Max(dx, dz), 0f) - r;
    }

    static float RoadDistance(float x, float z)
    {
        float best = float.MaxValue;
        var p = new Vector2(x, z);
        for (int i = 0; i < Road.Length - 1; i++)
        {
            Vector2 a = Road[i], b = Road[i + 1], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    /// <summary>Signed distance to the castle plateau (negative inside).</summary>
    static float PlateauDistance(float x, float z) { return RoundRect(x - Gate.x, z - Gate.z - 90f, 78f, 112f, 22f); }

    static float RavineMask(float x, float z)
    {
        float nz = z - Gate.z, nx = Mathf.Abs(x - Gate.x);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-60f, -48f, nz)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-23f, -13f, nz)))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f, 190f, nx)));
    }

    static float HeightAt(float x, float z)
    {
        float baseH = Mathf.Lerp(26f, 52f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(220f, 540f, z)));
        baseH += Fbm(x, z, 0.006f, 4, 11.3f) * 11f + Fbm(x, z, 0.03f, 3, 4.1f) * 1.3f;
        float pd = PlateauDistance(x, z);
        // The land falls away north of the gate line so the castle crowns a promontory.
        baseH -= 24f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(610f, 760f, z)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 60f, pd));
        float edge = Mathf.Min(Mathf.Min(x, Size - x), Mathf.Min(z, Size - z));
        float m = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 0f, edge));
        baseH += m * m * 120f + m * Fbm(x, z, 0.012f, 4, 31f) * 34f;
        float h = Mathf.Lerp(baseH, H0 - 0.6f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 26f, pd)));
        float approach = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 64f, Vector2.Distance(new Vector2(x, z), new Vector2(Gate.x, Gate.z - 82f))));
        h = Mathf.Lerp(h, H0 - 0.6f, approach);
        h -= RavineMask(x, z) * (24f + Fbm(x, z, 0.05f, 2, 9f) * 3f);
        float road = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 9f, RoadDistance(x, z)));
        h -= road * 0.25f;
        // The causeway deck sits at H0; ramp the land up to it so it can be walked and ridden onto.
        if (z <= Gate.z - 60.5f)
        {
            float across = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 24f, Mathf.Abs(x - Gate.x)));
            float along = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(528f, 574f, z));
            h = Mathf.Max(h, Mathf.Lerp(h, H0 - 0.03f, across * along));
        }
        return Mathf.Clamp(h, 1f, MaxHeight - 1f);
    }

    static TerrainLayer Layer(string set, float tile, float smooth)
    {
        string path = SettingsDir + "Layer_" + set + ".terrainlayer";
        var tl = Load<TerrainLayer>(path);
        if (tl == null)
        {
            tl = new TerrainLayer();
            AssetDatabase.CreateAsset(tl, path);
        }
        tl.diffuseTexture = Load<Texture2D>("Assets/Art/Textures/" + set + "/" + set + "_diff.jpg");
        tl.normalMapTexture = Load<Texture2D>("Assets/Art/Textures/" + set + "/" + set + "_nor.jpg");
        tl.maskMapTexture = Load<Texture2D>("Assets/Art/Textures/" + set + "/" + set + "_mask.png");
        tl.tileSize = new Vector2(tile, tile);
        tl.smoothness = smooth;
        tl.metallic = 0f;
        tl.normalScale = 1f;
        EditorUtility.SetDirty(tl);
        return tl;
    }

    static float GroundY(float x, float z) { return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y; }

    static float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

    static void BuildTerrain()
    {
        // Reuse the asset in place: replacing it mid-build can leave the scene pointing at an empty one.
        var td = Load<TerrainData>(SettingsDir + "Terrain_Moor.asset");
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, SettingsDir + "Terrain_Moor.asset");
        }
        td.heightmapResolution = Res;
        td.size = new Vector3(Size, MaxHeight, Size);
        var h = new float[Res, Res];
        float step = Size / (Res - 1);
        for (int z = 0; z < Res; z++)
            for (int x = 0; x < Res; x++)
                h[z, x] = HeightAt(x * step, z * step) / MaxHeight;
        td.SetHeights(0, 0, h);

        td.terrainLayers = new[]
        {
            Layer("forrest_ground_01", 3f, 0.25f), Layer("sparse_grass", 3f, 0.2f), Layer("rocky_trail", 3f, 0.3f),
            Layer("lichen_rock", 5f, 0.35f), Layer("forest_leaves_02", 4f, 0.3f), Layer("mud_forest", 3.5f, 0.45f)
        };
        const int A = 1024;
        td.alphamapResolution = A;
        var alpha = new float[A, A, 6];
        var grassMask = new float[A, A];
        for (int z = 0; z < A; z++)
        {
            for (int x = 0; x < A; x++)
            {
                float wx = (x + 0.5f) / A * Size, wz = (z + 0.5f) / A * Size;
                int hx = Mathf.Clamp(Mathf.RoundToInt(wx / step), 1, Res - 2), hz = Mathf.Clamp(Mathf.RoundToInt(wz / step), 1, Res - 2);
                float dhx = (h[hz, hx + 1] - h[hz, hx - 1]) * MaxHeight / (2f * step);
                float dhz = (h[hz + 1, hx] - h[hz - 1, hx]) * MaxHeight / (2f * step);
                float slope = Mathf.Atan(Mathf.Sqrt(dhx * dhx + dhz * dhz)) * Mathf.Rad2Deg;
                float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(27f, 40f, slope + Fbm(wx, wz, 0.08f, 2, 2f) * 5f));
                float road = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.6f, 4.8f, RoadDistance(wx, wz) + Fbm(wx, wz, 0.2f, 2, 5f) * 1.2f));
                float forest = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.3f, Fbm(wx, wz, 0.008f, 3, 77f)));
                float moss = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.1f, 0.25f, Fbm(wx, wz, 0.02f, 3, 19f)));
                float mud = RavineMask(wx, wz) * 0.8f + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.5f, Fbm(wx, wz, 0.015f, 2, 51f))) * 0.5f;
                float ground = (1f - rock) * (1f - road);
                float leaves = ground * forest * 0.75f;
                float mudW = ground * (1f - forest) * Mathf.Clamp01(mud);
                float grass = Mathf.Max(0f, ground - leaves - mudW);
                alpha[z, x, 0] = grass * (1f - moss);
                alpha[z, x, 1] = grass * moss;
                alpha[z, x, 2] = (1f - rock) * road;
                alpha[z, x, 3] = rock;
                alpha[z, x, 4] = leaves;
                alpha[z, x, 5] = mudW;
                bool keepClear = PlateauDistance(wx, wz) < 3f || RavineMask(wx, wz) > 0.3f;
                grassMask[z, x] = keepClear ? 0f : grass * (1f - road) * Mathf.Clamp01(1.2f - slope / 26f);
            }
        }
        td.SetAlphamaps(0, 0, alpha);

        // Grass as instanced detail meshes.
        td.SetDetailResolution(A, 32);
        td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        var protos = new List<DetailPrototype>();
        foreach (var name in new[] { "Grass_A", "Grass_B", "Grass_C" })
        {
            protos.Add(new DetailPrototype
            {
                usePrototypeMesh = true, prototype = Load<GameObject>(WorldPrefabs.Dir + "Env_" + name + ".prefab"), renderMode = DetailRenderMode.VertexLit,
                useInstancing = true, minWidth = 1.0f, maxWidth = 1.6f, minHeight = 0.7f, maxHeight = 1.25f, noiseSpread = 0.4f,
                healthyColor = Color.white, dryColor = new Color(0.9f, 0.85f, 0.7f), useDensityScaling = true
            });
        }
        td.detailPrototypes = protos.ToArray();
        for (int layer = 0; layer < 3; layer++)
        {
            var map = new int[A, A];
            for (int z = 0; z < A; z++)
            {
                for (int x = 0; x < A; x++)
                {
                    float g = grassMask[z, x];
                    if (g < 0.35f) continue;
                    float n = Mathf.PerlinNoise(x * 0.03f + layer * 37f, z * 0.03f + layer * 11f);
                    float chance = layer == 0 ? 0.85f * g : layer == 1 ? Mathf.Clamp01((n - 0.5f) * 3f) * 0.7f * g : 0.55f * g;
                    map[z, x] = (rng.NextDouble() < chance ? 1 : 0) + (layer == 0 && rng.NextDouble() < chance * 0.8f ? 1 : 0);
                }
            }
            td.SetDetailLayer(0, 0, layer, map);
        }

        // Trees.
        var treeNames = new[] { "Tree_A", "Tree_B", "Tree_C", "Tree_Dead" };
        td.treePrototypes = treeNames.Select(n => new TreePrototype { prefab = Load<GameObject>(WorldPrefabs.Dir + "Env_" + n + ".prefab") }).ToArray();
        var trees = new List<TreeInstance>();
        int attempts = 0;
        while (trees.Count < 620 && attempts++ < 40000)
        {
            float wx = Rand(40f, Size - 40f), wz = Rand(40f, Size - 40f);
            float forest = Fbm(wx, wz, 0.008f, 3, 77f);
            if (forest < 0.05f && rng.NextDouble() > 0.035) continue;
            if (RoadDistance(wx, wz) < 7f || PlateauDistance(wx, wz) < 14f || RavineMask(wx, wz) > 0.05f) continue;
            if (Vector2.Distance(new Vector2(wx, wz), new Vector2(Gate.x, Gate.z - 80f)) < 34f) continue;
            float e = 2f;
            float sl = Mathf.Abs(HeightAt(wx + e, wz) - HeightAt(wx - e, wz)) + Mathf.Abs(HeightAt(wx, wz + e) - HeightAt(wx, wz - e));
            if (sl > 2.6f || HeightAt(wx, wz) > 95f) continue;
            int proto = rng.NextDouble() < 0.12 ? 3 : rng.Next(0, 3);
            float s = Rand(0.8f, 1.35f);
            trees.Add(new TreeInstance
            {
                position = new Vector3(wx / Size, 0f, wz / Size), prototypeIndex = proto, widthScale = s, heightScale = s * Rand(0.9f, 1.15f),
                rotation = Rand(0f, 6.28f), color = Color.white, lightmapColor = Color.white
            });
        }
        td.SetTreeInstances(trees.ToArray(), true);
        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssets();

        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        terrain = go.GetComponent<Terrain>();
        string matPath = AssetPipeline.MaterialRoot + "/Terrain_Moor.mat";
        var mat = Load<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("HDRP/TerrainLit"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.SetFloat("_EnableHeightBlend", 1f);
        mat.SetFloat("_HeightTransition", 0.12f);
        mat.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
        terrain.materialTemplate = mat;
        terrain.detailObjectDistance = 58f;
        terrain.detailObjectDensity = 1f;
        terrain.treeDistance = 900f;
        terrain.treeBillboardDistance = 3000f;
        terrain.heightmapPixelError = 4f;
        terrain.basemapDistance = 400f;
        terrain.drawInstanced = true;
        terrain.shadowCastingMode = ShadowCastingMode.On;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.ReflectionProbeStatic);
    }

    static GameObject Place(string prefab, float x, float z, float yaw, float scale = 1f, float sink = 0f, Transform parent = null, float tilt = 0f)
    {
        var go = Spawn(WorldPrefabs.Dir + prefab + ".prefab", new Vector3(x, GroundY(x, z) - sink, z), yaw, parent);
        if (go == null) return null;
        go.transform.localScale = Vector3.one * scale;
        if (tilt > 0f) go.transform.rotation = Quaternion.Euler(Rand(-tilt, tilt), yaw, Rand(-tilt, tilt));
        return go;
    }

    static void BuildRocks(Transform root)
    {
        string[] small = { "Env_rock_moss_set_01_a", "Env_rock_moss_set_01_b", "Env_rock_moss_set_01_c", "Env_rock_moss_set_01_d", "Env_rock_moss_set_02_a",
            "Env_rock_moss_set_02_c", "Env_rock_moss_set_02_e", "Env_boulder_01", "Env_namaqualand_boulder_03", "Env_namaqualand_boulder_04" };
        string[] cliffs = { "Env_rock_face_01", "Env_rock_face_02", "Env_namaqualand_cliff_01" };
        // Scattered boulders across the moor.
        int placed = 0, attempts = 0;
        while (placed < 150 && attempts++ < 6000)
        {
            float x = Rand(60f, Size - 60f), z = Rand(60f, Size - 60f);
            if (RoadDistance(x, z) < 5f || PlateauDistance(x, z) < 6f) continue;
            if (Fbm(x, z, 0.015f, 2, 140f) < 0.0f && rng.NextDouble() > 0.3) continue;
            Place(small[rng.Next(small.Length)], x, z, Rand(0f, 360f), Rand(0.6f, 2.2f), Rand(0.15f, 0.6f), root, 14f);
            placed++;
        }
        // Cliff faces lining both lips of the ravine.
        for (float x = Gate.x - 150f; x <= Gate.x + 150f; x += Rand(9f, 14f))
        {
            if (Mathf.Abs(x - Gate.x) < 9f) continue;
            foreach (int side in new[] { -1, 1 })
            {
                float z = Gate.z + (side < 0 ? -55f : -11f) + Rand(-2f, 2f);
                var c = Place(cliffs[rng.Next(cliffs.Length)], x, z + side * -6f, side < 0 ? Rand(-20f, 20f) : 180f + Rand(-20f, 20f), Rand(1.6f, 2.6f), Rand(6f, 10f), root, 8f);
            }
        }
        // Crags around the promontory.
        for (int i = 0; i < 64; i++)
        {
            float a = i / 64f * Mathf.PI * 2f + Rand(-0.04f, 0.04f);
            float cx = Gate.x + Mathf.Cos(a) * 96f, cz = Gate.z + 90f + Mathf.Sin(a) * 132f;
            if (cz < Gate.z + 6f) continue;
            // Walk outward until just past the plateau lip.
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 p = new Vector2(cx, cz);
            for (int k = 0; k < 40 && PlateauDistance(p.x, p.y) < 10f; k++) p += dir * 2f;
            for (int k = 0; k < 40 && PlateauDistance(p.x, p.y) > 14f; k++) p -= dir * 2f;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + Rand(-25f, 25f);
            Place(cliffs[rng.Next(cliffs.Length)], p.x, p.y, yaw, Rand(2.0f, 3.4f), Rand(4f, 9f), root, 10f);
            if (i % 2 == 0) Place(small[rng.Next(small.Length)], p.x + dir.x * 9f, p.y + dir.y * 9f, Rand(0f, 360f), Rand(1.5f, 3f), 0.8f, root, 20f);
        }
        // Distant mountain shoulders.
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            float x = Size / 2f + Mathf.Cos(a) * 440f, z = Size / 2f + Mathf.Sin(a) * 440f;
            Place("Env_mountainside", Mathf.Clamp(x, 30f, Size - 30f), Mathf.Clamp(z, 30f, Size - 30f), Rand(0f, 360f), Rand(5f, 8f), Rand(8f, 16f), root);
        }
        // Undergrowth near the road.
        string[] plants = { "Env_fern_02_a", "Env_fern_02_b", "Env_fern_02_c", "Env_fern_02_d", "Env_shrub_03", "Env_shrub_04", "Env_nettle_plant", "Env_dry_branches_medium_01", "Env_weed_plant_02" };
        placed = 0; attempts = 0;
        while (placed < 420 && attempts++ < 12000)
        {
            float x = Rand(250f, 780f), z = Rand(100f, 620f);
            float rd = RoadDistance(x, z);
            if (rd < 3f || rd > 70f || PlateauDistance(x, z) < 4f || RavineMask(x, z) > 0.2f) continue;
            string name = plants[rng.Next(plants.Length)];
            float s = name.Contains("shrub") ? Rand(2.2f, 3.6f) : name.Contains("fern") ? Rand(0.9f, 1.6f) : Rand(1f, 1.8f);
            Place(name, x, z, Rand(0f, 360f), s, 0.03f, root);
            placed++;
        }
    }

    // ------------------------------------------------------------ castle and markers
    static Transform Trigger(string name, Vector3 pos, float yaw, Vector3 size, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        go.layer = Layers.Interact;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        return go.transform;
    }

    static void BuildCastle(Transform root, Wayfire[] firstWayfire)
    {
        var src = Load<GameObject>("Assets/Art/Models/Environment/Castle.fbx");
        var castle = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(castle, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        castle.name = "Caer Varrow";
        castle.transform.SetParent(root, false);
        castle.transform.position = Gate;
        var markers = new List<Transform>();
        foreach (Transform child in castle.transform)
        {
            if (child.name.StartsWith("MK_")) { markers.Add(child); continue; }
            var mf = child.GetComponent<MeshFilter>();
            if (mf == null) continue;
            if (child.name.EndsWith("_COL"))
            {
                Object.DestroyImmediate(child.GetComponent<MeshRenderer>());
                child.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            else
            {
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                var mr = child.GetComponent<MeshRenderer>();
                mr.receiveGI = ReceiveGI.LightProbes;
                mr.shadowCastingMode = ShadowCastingMode.TwoSided;
            }
        }

        var actors = new GameObject("Garrison").transform;
        actors.SetParent(root, false);
        var dressing = new GameObject("Dressing").transform;
        dressing.SetParent(root, false);
        var logic = new GameObject("Logic").transform;
        logic.SetParent(root, false);
        BossAI boss = null;
        Gate innerDoor = null, rewardGate = null;
        Transform bossTrigger = null;
        var shots = new List<Transform>();
        int shadowBudget = 6;

        foreach (var mk in markers.OrderBy(m => m.name))
        {
            string name = Regex.Replace(mk.name.Substring(3), @"\.\d+$", "");
            int us = name.IndexOf('_');
            string kind = us < 0 ? name : name.Substring(0, us);
            string arg = us < 0 ? "" : name.Substring(us + 1);
            Vector3 pos = mk.position;
            float yaw = mk.eulerAngles.y;
            Vector3 scale = mk.localScale;
            switch (kind)
            {
                case "Brazier": Spawn(WorldPrefabs.Dir + "Brazier.prefab", pos, yaw, dressing); break;
                case "Torch": Spawn(WorldPrefabs.Dir + "Torch.prefab", pos, yaw, dressing); break;
                case "Chandelier": Spawn(WorldPrefabs.Dir + "Chandelier.prefab", pos, yaw, dressing); break;
                case "Prop": Spawn(WorldPrefabs.Dir + "Prop_" + arg + ".prefab", pos, yaw, dressing); break;
                case "Wayfire":
                {
                    Vector3 p = pos;
                    if (Mathf.Abs(p.y - H0) < 0.5f && PlateauDistance(p.x, p.z) > 0f) p.y = GroundY(p.x, p.z);
                    var w = Spawn(WorldPrefabs.Dir + "Wayfire.prefab", p, yaw, logic).GetComponent<Wayfire>();
                    w.siteName = arg;
                    break;
                }
                case "Soldier": case "Spearman": case "Guard": case "Captain":
                    Spawn("Assets/Prefabs/Enemy_" + kind + ".prefab", pos + Vector3.up * 0.1f, yaw, actors);
                    break;
                case "Boss":
                    boss = Spawn("Assets/Prefabs/Boss_Warden.prefab", pos + Vector3.up * 0.1f, yaw, actors).GetComponent<BossAI>();
                    break;
                case "Door":
                {
                    var d = Spawn(WorldPrefabs.Dir + "Door_Inner.prefab", pos, yaw, logic);
                    innerDoor = d.GetComponent<Gate>();
                    break;
                }
                case "Gate":
                    rewardGate = Spawn(WorldPrefabs.Dir + "Gate_Reward.prefab", pos, yaw, logic).GetComponent<Gate>();
                    break;
                case "Trigger": bossTrigger = Trigger("BossArena", pos, yaw, scale, logic); break;
                case "CamShot":
                {
                    var s = new GameObject("CamShot").transform;
                    s.SetParent(logic, false);
                    s.position = pos;
                    shots.Add(s);
                    break;
                }
                case "Area": Trigger("Area " + arg, pos, yaw, scale, logic).gameObject.AddComponent<AreaTrigger>().areaName = arg; break;
                case "Interior":
                {
                    var t = Trigger("Keep Interior", pos, yaw, scale, logic);
                    t.gameObject.AddComponent<AreaTrigger>().interior = true;
                    var v = t.gameObject.AddComponent<Volume>();
                    v.isGlobal = false;
                    v.blendDistance = 5f;
                    v.priority = 10f;
                    v.sharedProfile = BuildProfile("Volume_Interior", true);
                    break;
                }
                case "NoMount": Trigger("NoMount", pos, yaw, scale, logic).gameObject.AddComponent<NoMountZone>(); break;
                case "Chest":
                {
                    var c = Spawn(WorldPrefabs.Dir + "Chest.prefab", pos, yaw, logic).GetComponent<Chest>();
                    c.items = arg.Split('+');
                    c.counts = c.items.Select(i => i == "ember_shard" ? 2 : i == "herb_moorwort" ? 3 : 1).ToArray();
                    break;
                }
                case "Pickup":
                {
                    var p = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Assets/Resources/Prefabs/Pickup.prefab"));
                    p.transform.SetParent(logic, false);
                    p.transform.position = pos;
                    p.GetComponent<Pickup>().itemId = arg;
                    break;
                }
            }
            Object.DestroyImmediate(mk.gameObject);
        }

        if (boss != null && bossTrigger != null)
        {
            var arena = bossTrigger.gameObject.AddComponent<BossArena>();
            arena.boss = boss;
            arena.seals = innerDoor != null ? new[] { innerDoor } : new Gate[0];
            arena.rewards = rewardGate != null ? new[] { rewardGate } : new Gate[0];
            foreach (var s in shots) s.rotation = Quaternion.LookRotation(boss.transform.position + Vector3.up * 2.6f - s.position);
            arena.shots = shots.ToArray();
            boss.arena = arena;
            var socket = TransformUtil.FindDeep(boss.transform, "Weapon.R");
            if (socket != null)
            {
                var fx = new GameObject("PhaseTwoFx");
                fx.transform.SetParent(socket, false);
                WorldPrefabs.Flame(fx.transform, new Vector3(0f, 0.45f, 0f), 0.5f, 1800f, 9f, false, false);
                WorldPrefabs.Flame(fx.transform, new Vector3(0f, 0.95f, 0f), 0.45f, 0f, 1f, false, false);
                fx.SetActive(false);
                boss.phaseTwoEffects = fx;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(boss);
            EditorUtility.SetDirty(boss);
        }
        // A few key fires cast shadows; the rest stay cheap.
        foreach (var w in logic.GetComponentsInChildren<Wayfire>(true))
        {
            foreach (var l in w.GetComponentsInChildren<Light>(true))
            {
                if (shadowBudget-- <= 0) break;
                l.shadows = LightShadows.Soft;
            }
        }
        // Reflection probes for the two great rooms.
        foreach (var p in new[] { new Vector3(0f, 12f, 109f), new Vector3(0f, 13f, 154f) })
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.SetParent(logic, false);
            go.transform.position = Gate + new Vector3(p.x, p.y, p.z);
            var rp = go.AddComponent<ReflectionProbe>();
            var hd = go.AddComponent<HDAdditionalReflectionData>();
            hd.mode = ProbeSettings.Mode.Realtime;
            hd.realtimeMode = ProbeSettings.RealtimeMode.OnEnable;
            hd.influenceVolume.boxSize = new Vector3(50f, 26f, 44f);
        }
    }

    static void BuildPointsOfInterest(Transform root, PlayerController player)
    {
        var poi = new GameObject("Moor").transform;
        poi.SetParent(root, false);
        // Pilgrim's Rest: the starting shrine.
        Vector2 s = new Vector2(512f, 146f);
        for (int i = 0; i < 7; i++)
        {
            float a = i / 7f * Mathf.PI * 2f + 0.4f;
            if (i == 5) continue;
            Place("Prop_Fixture_Menhir", s.x + Mathf.Cos(a) * 7.5f, s.y + Mathf.Sin(a) * 7.5f, Rand(0f, 360f), Rand(0.9f, 1.4f), 0.3f, poi, 7f);
        }
        var start = Place("Wayfire", s.x, s.y, 0f, 1f, 0f, poi).GetComponent<Wayfire>();
        start.siteName = "Pilgrim's Rest";
        start.lit = true;
        GameManager gm = Object.FindAnyObjectByType<GameManager>();
        gm.lastWayfire = start;
        Place("Env_Tree_Dead", s.x - 9f, s.y + 4f, 40f, 1.2f, 0.2f, poi);
        PickupAt("herb_moorwort", s.x + 5f, s.y + 6f, poi);

        // Levy camp beside the road.
        Vector2 c = new Vector2(458f, 336f);
        Place("Brazier", c.x, c.y, 0f, 1f, 0f, poi);
        var cp = new[] { new Vector2(3.5f, 1.5f), new Vector2(-3f, 2.5f), new Vector2(1f, -4f), new Vector2(-4.5f, -2f) };
        string[] kinds = { "Enemy_Soldier", "Enemy_Soldier", "Enemy_Spearman", "Enemy_Soldier" };
        for (int i = 0; i < cp.Length; i++)
        {
            Vector2 p = c + cp[i];
            Spawn("Assets/Prefabs/" + kinds[i] + ".prefab", new Vector3(p.x, GroundY(p.x, p.y) + 0.1f, p.y), Mathf.Atan2(-cp[i].x, -cp[i].y) * Mathf.Rad2Deg, poi);
        }
        Place("Prop_wooden_crate_02", c.x + 6f, c.y - 3f, 20f, 1f, 0f, poi);
        Place("Prop_wooden_crate_01", c.x + 6.4f, c.y - 1.6f, 70f, 1f, 0f, poi);
        Place("Prop_Barrel_01", c.x - 6f, c.y + 4f, 0f, 1f, 0f, poi);
        Place("Prop_Barrel_01", c.x - 6.8f, c.y + 5.1f, 30f, 1f, 0f, poi);
        Place("Prop_wooden_table_02", c.x + 2f, c.y + 6f, 15f, 1f, 0f, poi);
        Place("Prop_wooden_stool_01", c.x + 0.6f, c.y + 6.4f, 0f, 1f, 0f, poi);
        var chest = Place("Chest", c.x - 2f, c.y - 7f, 20f, 1f, 0f, poi).GetComponent<Chest>();
        chest.items = new[] { "ember_shard", "herb_moorwort", "sword_wayfarer" };
        chest.counts = new[] { 2, 3, 1 };

        // Standing stones on the eastern rise, watched by an Oathguard.
        Vector2 r = new Vector2(640f, 402f);
        for (int i = 0; i < 9; i++)
        {
            float a = i / 9f * Mathf.PI * 2f;
            Place("Prop_Fixture_Menhir", r.x + Mathf.Cos(a) * 10f, r.y + Mathf.Sin(a) * 10f, Rand(0f, 360f), Rand(1.1f, 1.7f), 0.3f, poi, 9f);
        }
        Spawn("Assets/Prefabs/Enemy_Guard.prefab", new Vector3(r.x, GroundY(r.x, r.y) + 0.1f, r.y - 3f), 200f, poi);
        var chest2 = Place("Chest", r.x, r.y + 1.5f, 180f, 1f, 0f, poi).GetComponent<Chest>();
        chest2.items = new[] { "charm_wind", "ember_shard" };
        chest2.counts = new[] { 1, 1 };

        // Road wardens and scattered finds.
        Spawn("Assets/Prefabs/Enemy_Spearman.prefab", new Vector3(499f, GroundY(499f, 418f) + 0.1f, 418f), 190f, poi);
        Spawn("Assets/Prefabs/Enemy_Soldier.prefab", new Vector3(526f, GroundY(526f, 486f) + 0.1f, 486f), 200f, poi);
        Spawn("Assets/Prefabs/Enemy_Soldier.prefab", new Vector3(531f, GroundY(531f, 489f) + 0.1f, 489f), 170f, poi);
        PickupAt("herb_moorwort", 482f, 262f, poi);
        PickupAt("ember_shard", 541f, 452f, poi);
        PickupAt("tonic_gale", 430f, 410f, poi);
        PickupAt("herb_moorwort", 566f, 530f, poi);
        PickupAt("mat_coin", 600f, 300f, poi);

        var area = Trigger("Area Varrow Causeway", new Vector3(Gate.x, GroundY(Gate.x, Gate.z - 84f) + 3f, Gate.z - 84f), 0f, new Vector3(40f, 10f, 14f), poi);
        area.gameObject.AddComponent<AreaTrigger>().areaName = "Varrow Causeway";
    }

    static void PickupAt(string item, float x, float z, Transform parent)
    {
        var p = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Assets/Resources/Prefabs/Pickup.prefab"));
        p.transform.SetParent(parent, false);
        p.transform.position = new Vector3(x, GroundY(x, z) + 0.5f, z);
        p.GetComponent<Pickup>().itemId = item;
    }

    public static string BuildNavMesh()
    {
        Physics.SyncTransforms();
        var bounds = new Bounds(new Vector3(512f, 70f, 480f), new Vector3(620f, 160f, 800f));
        var sources = new List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(bounds, 1 << Layers.Default, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByID(0);
        var data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        AssetDatabase.DeleteAsset(SettingsDir + "NavMesh.asset");
        AssetDatabase.CreateAsset(data, SettingsDir + "NavMesh.asset");
        var holder = GameObject.Find("NavMesh");
        if (holder == null) holder = new GameObject("NavMesh");
        var loader = holder.GetComponent<NavMeshLoader>();
        if (loader == null) loader = holder.AddComponent<NavMeshLoader>();
        loader.data = data;
        return "navmesh sources: " + sources.Count;
    }

    public static string BuildWorld()
    {
        rng = new System.Random(20261115);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildSun(27f, 38f, 70000f);
        BuildGlobalVolume(BuildProfile("Volume_Outdoor", false));
        BuildTerrain();
        var world = new GameObject("World").transform;
        var rocks = new GameObject("Rocks").transform;
        rocks.SetParent(world, false);
        BuildRocks(rocks);

        float sx = 512f, sz = 138f;
        var player = BuildSystems(new Vector3(sx, GroundY(sx, sz) + 0.1f, sz), 0f);
        BuildHorse(new Vector3(sx + 7f, GroundY(sx + 7f, sz + 3f) + 0.1f, sz + 3f), 300f);
        BuildCastle(world, null);
        BuildPointsOfInterest(world, player);
        string nav = BuildNavMesh();
        ProbeBaker.Setup();
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/AshenMoor.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/AshenMoor.unity", true) };
        return "world saved; " + nav + "; trees " + terrain.terrainData.treeInstanceCount;
    }
}
