using UnityEditor;
using UnityEngine;

// Builds the Cinderbrand: the longsword mesh with a heated, emissive edge, trailing flames and a hand light.
public static class ShowcaseAssets
{
    const string PropsDir = "Assets/Resources/Props/";
    const float BladeStart = 0.12f, BladeEnd = 0.92f;

    public static string BuildCinderSword()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(PropsDir + "Sword_Long.prefab");
        if (source == null) return "Sword_Long prefab missing";
        var go = Object.Instantiate(source);
        go.name = "Sword_Cinder";

        var renderer = go.GetComponentInChildren<MeshRenderer>();
        var mats = renderer.sharedMaterials;
        for (int i = 0; i < mats.Length; i++)
            if (mats[i] != null && mats[i].name.StartsWith("Wpn_Steel")) mats[i] = CinderSteel(mats[i]);
        renderer.sharedMaterials = mats;

        var fx = new GameObject("CinderFx").transform;
        fx.SetParent(go.transform, false);
        Embers(fx, "Embers", SceneBuilder.FxAdditive(), 26f, 0.5f, 1.3f, 0.018f, 0.045f, -0.18f, new Color(1f, 0.55f, 0.18f, 1f));
        Embers(fx, "Flames", SceneBuilder.FxFlame(), 48f, 0.18f, 0.34f, 0.05f, 0.11f, -0.35f, new Color(1f, 0.46f, 0.14f, 0.85f));
        var light = SceneBuilder.PointLight(fx, new Vector3(0f, (BladeStart + BladeEnd) * 0.5f, 0f), new Color(1f, 0.5f, 0.2f), 2600f, 4.5f, false);
        light.name = "BladeLight";

        string path = PropsDir + "Sword_Cinder.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        return path;
    }

    static Material CinderSteel(Material steel)
    {
        string path = AssetPipeline.MaterialRoot + "/Wpn_CinderSteel.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(steel);
            AssetDatabase.CreateAsset(m, path);
        }
        m.CopyPropertiesFromMaterial(steel);
        m.SetColor("_BaseColor", new Color(0.16f, 0.12f, 0.1f, 1f));
        m.SetFloat("_Metallic", 0.85f);
        m.SetFloat("_Smoothness", 0.55f);
        // Exposure weight 0 keeps the glow readable in both the sunlit moor and the dark keep.
        m.SetFloat("_UseEmissiveIntensity", 0f);
        m.SetColor("_EmissiveColor", new Color(1f, 0.26f, 0.035f) * 1.5f);
        m.SetFloat("_EmissiveExposureWeight", 0f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Embers(Transform parent, string name, Material mat, float rate, float lifeMin, float lifeMax,
        float sizeMin, float sizeMax, float gravity, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, (BladeStart + BladeEnd) * 0.5f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        // World space so a swing leaves a trail of fire behind the edge.
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = color;
        main.gravityModifier = gravity;
        main.maxParticles = 300;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = ps.emission;
        em.rateOverTime = rate;
        em.rateOverDistance = rate * 0.35f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.035f, BladeEnd - BladeStart, 0.01f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.55f, 0.3f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 1.2f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }
}
