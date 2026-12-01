using System.Collections.Generic;
using System.Linq;
using Ashfall;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds animator controllers and gameplay prefabs from the imported models.
public static class PrefabBuilder
{
    const string CharDir = "Assets/Art/Models/Characters/";
    const string PrefabDir = "Assets/Prefabs/";
    const string PropDir = "Assets/Resources/Props/";

    static Avatar AnimationAvatar(string fbx)
    {
        return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
    }

    static Dictionary<string, AnimationClip> Clips(string fbx)
    {
        var d = new Dictionary<string, AnimationClip>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
        {
            var c = o as AnimationClip;
            if (c != null && !c.name.StartsWith("__")) d[c.name] = c;
        }
        return d;
    }

    static void EnsureFolder(string path)
    {
        path = path.TrimEnd('/');
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    public static void EnsureLayers()
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        string[] names = { "Character", "Interact", "NoCamera" };
        for (int i = 0; i < names.Length; i++) layers.GetArrayElementAtIndex(8 + i).stringValue = names[i];
        tm.ApplyModifiedPropertiesWithoutUndo();
    }

    static BlendTree Tree(AnimatorController c, string name, string param, BlendTreeType type = BlendTreeType.Simple1D)
    {
        var t = new BlendTree { name = name, blendParameter = param, blendType = type, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(t, c);
        return t;
    }

    static string TempPath(string name)
    {
        string path = "Assets/Animation/_build_" + name + ".controller";
        AssetDatabase.DeleteAsset(path);
        return path;
    }

    // Replaces the controller file in place: prefabs and scenes keep referencing the same GUID.
    static void Promote(string name)
    {
        string tmp = "Assets/Animation/_build_" + name + ".controller";
        string final = "Assets/Animation/" + name + ".controller";
        if (!System.IO.File.Exists(tmp)) return;
        System.IO.File.Copy(tmp, final, true);
        AssetDatabase.DeleteAsset(tmp);
        AssetDatabase.ImportAsset(final, ImportAssetOptions.ForceUpdate);
    }

    // ------------------------------------------------------------ controllers
    public static string BuildControllers()
    {
        EnsureFolder("Assets/Animation");
        var clips = Clips(CharDir + "Humanoid_Anims.fbx");
        var hero = AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + "Char_Hero.fbx");

        var mask = new AvatarMask { name = "LeftArmMask" };
        var paths = new List<string> { "" };
        foreach (var t in hero.GetComponentsInChildren<Transform>(true))
            if (t != hero.transform) paths.Add(AnimationUtility.CalculateTransformPath(t, hero.transform));
        mask.transformCount = paths.Count;
        for (int i = 0; i < paths.Count; i++)
        {
            mask.SetTransformPath(i, paths[i]);
            mask.SetTransformActive(i, paths[i].Contains("Shoulder.L"));
        }
        AssetDatabase.DeleteAsset("Assets/Animation/LeftArmMask.mask");
        AssetDatabase.CreateAsset(mask, "Assets/Animation/LeftArmMask.mask");

        // Humanoid: shared by the player and every human-sized enemy.
        var c = AnimatorController.CreateAnimatorControllerAtPath(TempPath("Humanoid"));
        foreach (var p in new[] { "Speed", "MoveX", "MoveZ", "CrouchSpeed" }) c.AddParameter(p, AnimatorControllerParameterType.Float);
        var sm = c.layers[0].stateMachine;
        var loco = Tree(c, "Loco", "Speed");
        loco.AddChild(clips["Idle"], 0f);
        loco.AddChild(clips["Walk_F"], 1.3f);
        loco.AddChild(clips["Jog_F"], 3.7f);
        loco.AddChild(clips["Sprint_F"], 6.2f);
        var locoState = sm.AddState("Loco");
        locoState.motion = loco;
        sm.defaultState = locoState;
        var strafe = Tree(c, "Strafe", "MoveX", BlendTreeType.FreeformCartesian2D);
        strafe.blendParameterY = "MoveZ";
        strafe.AddChild(clips["Idle"], Vector2.zero);
        var dirs = new Dictionary<string, Vector2>
        {
            { "F", new Vector2(0, 1) }, { "FR", new Vector2(0.707f, 0.707f) }, { "R", new Vector2(1, 0) }, { "BR", new Vector2(0.707f, -0.707f) },
            { "B", new Vector2(0, -1) }, { "BL", new Vector2(-0.707f, -0.707f) }, { "L", new Vector2(-1, 0) }, { "FL", new Vector2(-0.707f, 0.707f) }
        };
        foreach (var kv in dirs) strafe.AddChild(clips["Strafe_" + kv.Key], kv.Value);
        sm.AddState("Strafe").motion = strafe;
        var crouch = Tree(c, "Crouch", "CrouchSpeed");
        crouch.AddChild(clips["Crouch_Idle"], 0f);
        crouch.AddChild(clips["Crouch_Walk"], 1.25f);
        sm.AddState("Crouch").motion = crouch;
        var inTrees = new HashSet<string> { "Idle", "Walk_F", "Jog_F", "Sprint_F", "Crouch_Idle", "Crouch_Walk" };
        foreach (var kv in clips.OrderBy(k => k.Key))
        {
            if (inTrees.Contains(kv.Key) || kv.Key.StartsWith("Strafe_") || kv.Key.StartsWith("Boss_")) continue;
            sm.AddState(kv.Key).motion = kv.Value;
        }
        var guard = new AnimatorControllerLayer
        {
            name = "Guard", defaultWeight = 0f, avatarMask = mask, blendingMode = AnimatorLayerBlendingMode.Override,
            stateMachine = new AnimatorStateMachine { name = "Guard", hideFlags = HideFlags.HideInHierarchy }
        };
        AssetDatabase.AddObjectToAsset(guard.stateMachine, c);
        var block = guard.stateMachine.AddState("Block_Idle");
        block.motion = clips["Block_Idle"];
        guard.stateMachine.defaultState = block;
        c.AddLayer(guard);

        // Boss.
        var b = AnimatorController.CreateAnimatorControllerAtPath(TempPath("Boss"));
        foreach (var p in new[] { "Speed", "MoveX", "MoveZ" }) b.AddParameter(p, AnimatorControllerParameterType.Float);
        var bsm = b.layers[0].stateMachine;
        var bloco = Tree(b, "Loco", "Speed");
        bloco.AddChild(clips["Boss_Idle"], 0f);
        bloco.AddChild(clips["Boss_Walk"], 1.25f);
        var bl = bsm.AddState("Loco");
        bl.motion = bloco;
        bsm.defaultState = bl;
        foreach (var kv in clips.OrderBy(k => k.Key))
            if (kv.Key.StartsWith("Boss_") && kv.Key != "Boss_Idle" && kv.Key != "Boss_Walk") bsm.AddState(kv.Key).motion = kv.Value;

        // Horse.
        int horseClips = 0;
        if (System.IO.File.Exists("Assets/Art/Models/Creatures/Horse_Anims.fbx"))
        {
            var hc = Clips("Assets/Art/Models/Creatures/Horse_Anims.fbx");
            horseClips = hc.Count;
            var h = AnimatorController.CreateAnimatorControllerAtPath(TempPath("Horse"));
            h.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var hl = Tree(h, "Loco", "Speed");
            hl.AddChild(hc["Horse_Idle"], 0f);
            hl.AddChild(hc["Horse_Walk"], 1.8f);
            hl.AddChild(hc["Horse_Trot"], 4.4f);
            hl.AddChild(hc["Horse_Canter"], 7.6f);
            hl.AddChild(hc["Horse_Gallop"], 12.2f);
            var hs = h.layers[0].stateMachine.AddState("Loco");
            hs.motion = hl;
            h.layers[0].stateMachine.defaultState = hs;
        }
        AssetDatabase.SaveAssets();
        foreach (var name in new[] { "Humanoid", "Boss", "Horse" }) Promote(name);
        AssetDatabase.Refresh();
        return "controllers built: " + clips.Count + " humanoid clips, " + horseClips + " horse clips";
    }

    // ------------------------------------------------------------ props
    public static string BuildProps()
    {
        EnsureFolder(PropDir);
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models/Weapons" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.SaveAsPrefabAsset(inst, PropDir + model.name + ".prefab");
            Object.DestroyImmediate(inst);
            n++;
        }
        return "props: " + n;
    }

    // ------------------------------------------------------------ characters
    static GameObject NewCharacter(string model, string controller, float scale)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(CharDir + model + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.transform.localScale = Vector3.one * scale;
        var anim = go.GetComponent<Animator>();
        if (anim == null) anim = go.AddComponent<Animator>();
        anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/" + controller + ".controller");
        anim.applyRootMotion = true;
        // The avatar from the animation file knows the root-motion bone; the mesh-only file's avatar does not,
        // which would let the Root bone's own translation play on top of the extracted root motion.
        var motionAvatar = AnimationAvatar(CharDir + "Humanoid_Anims.fbx");
        if (motionAvatar != null) anim.avatar = motionAvatar;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var cc = go.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.34f;
        cc.center = new Vector3(0, 0.92f, 0);
        cc.stepOffset = 0.35f;
        cc.slopeLimit = 50f;
        cc.skinWidth = 0.04f;
        go.AddComponent<WeaponHitbox>();
        go.AddComponent<RootBoneLock>().rootBone = TransformUtil.FindDeep(go.transform, "Root");
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.updateWhenOffscreen = false;
            var bounds = smr.localBounds;
            bounds.Expand(1.2f);
            smr.localBounds = bounds;
        }
        TransformUtil.SetLayerRecursive(go, Layers.Character);
        AddSprings(go, scale);
        return go;
    }

    static void AddSprings(GameObject go, float scale)
    {
        var roots = new List<Transform>();
        foreach (var n in new[] { "CapeL1", "CapeM1", "CapeR1", "TabF1", "TabB1" })
        {
            var t = TransformUtil.FindDeep(go.transform, n);
            if (t != null) roots.Add(t);
        }
        if (roots.Count == 0) return;
        var sp = go.AddComponent<SpringBoneChain>();
        sp.roots = roots.ToArray();
        sp.damping = 0.14f;
        sp.stiffness = 0.05f;
        sp.gravity = 12f;
        var cols = new List<Transform>();
        var radii = new List<float>();
        foreach (var kv in new Dictionary<string, float> { { "Hips", 0.24f }, { "Spine", 0.22f }, { "LowerLeg.L", 0.2f }, { "LowerLeg.R", 0.2f }, { "UpperLeg.L", 0.17f }, { "UpperLeg.R", 0.17f } })
        {
            var t = TransformUtil.FindDeep(go.transform, kv.Key);
            if (t == null) continue;
            cols.Add(t);
            radii.Add(kv.Value);
        }
        sp.colliders = cols.ToArray();
        sp.colliderRadii = radii.ToArray();
    }

    static void Save(GameObject go, string name)
    {
        EnsureFolder(PrefabDir);
        go.name = name;
        PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + name + ".prefab");
        Object.DestroyImmediate(go);
    }

    static EnemyAI.Move M(string clip, float min, float max, float dmg, float poise, float weight = 1f, float speed = 1f, bool heavy = false, float cooldown = 0f, string follow = "")
    {
        return new EnemyAI.Move { clip = clip, minRange = min, maxRange = max, damage = dmg, poise = poise, weight = weight, speed = speed, heavy = heavy, cooldown = cooldown, followUp = follow };
    }

    public static string BuildCharacters()
    {
        EnsureLayers();
        // Player.
        var p = NewCharacter("Char_Hero", "Humanoid", 1f);
        p.tag = "Player";
        var pc = p.AddComponent<PlayerController>();
        pc.displayName = "Pilgrim";
        pc.maxPoise = 34f;
        var hb = p.GetComponent<WeaponHitbox>();
        hb.radius = 0.17f;
        Save(p, "Player");

        // Levy soldier, sword and round shield.
        var s = NewCharacter("Char_Soldier", "Humanoid", 1f);
        var ai = s.AddComponent<EnemyAI>();
        Configure(ai, "Varrow Levy", 250f, 26f, 60f, 0.05f, 140, new[] { "herb_moorwort", "mat_iron", "mat_coin" }, 0.4f);
        ai.weaponModel = "Sword_Wayfarer";
        ai.shieldModel = "Shield_Round";
        ai.guardStability = 0.4f;
        ai.blockChance = 0.35f;
        ai.aggression = 0.45f;
        ai.moves = new[]
        {
            M("Attack_L1", 0f, 2.7f, 1f, 18f, 1f, 0.92f, false, 0f, "Attack_L2"),
            M("Attack_L2", 0f, 2.7f, 1f, 18f, 0.4f, 0.92f),
            M("Attack_L3", 0f, 2.9f, 1.3f, 26f, 0.6f, 0.88f),
            M("Attack_Run", 2.6f, 5.5f, 1.2f, 24f, 1f, 0.95f, false, 5f)
        };
        s.GetComponent<WeaponHitbox>().length = 0.9f;
        Save(s, "Enemy_Soldier");

        // Levy spearman.
        s = NewCharacter("Char_Soldier", "Humanoid", 1f);
        ai = s.AddComponent<EnemyAI>();
        Configure(ai, "Varrow Pikeman", 220f, 22f, 70f, 0.05f, 160, new[] { "herb_moorwort", "mat_iron" }, 0.4f);
        ai.weaponModel = "Spear";
        ai.hasShield = false;
        ai.blockChance = 0f;
        ai.preferredRange = 3.2f;
        ai.aggression = 0.55f;
        ai.moves = new[]
        {
            M("Attack_Run", 1.8f, 5.2f, 1.15f, 24f, 1f, 0.9f),
            M("Attack_L3", 0f, 2.6f, 1.2f, 24f, 0.5f, 0.85f)
        };
        var shb = s.GetComponent<WeaponHitbox>();
        shb.length = 1.4f;
        shb.baseOffset = 0.5f;
        Save(s, "Enemy_Spearman");

        // Oathguard and the captain who carries the key.
        for (int v = 0; v < 2; v++)
        {
            var g = NewCharacter("Char_Guard", "Humanoid", 1.14f);
            ai = g.AddComponent<EnemyAI>();
            bool captain = v == 1;
            Configure(ai, captain ? "Oathguard Captain" : "Oathguard", captain ? 980f : 620f, captain ? 70f : 55f, captain ? 118f : 104f, 0.2f,
                captain ? 2400 : 520, captain ? new[] { "key_gate" } : new[] { "ember_shard", "tonic_gale", "mat_iron" }, captain ? 1f : 0.5f);
            ai.weaponModel = "Sword_Long";
            ai.shieldModel = "Shield_Heater";
            ai.guardStability = 0.7f;
            ai.blockChance = 0.6f;
            ai.aggression = captain ? 0.75f : 0.6f;
            ai.respawns = !captain;
            ai.sightRange = 26f;
            ai.moves = new[]
            {
                M("Attack_L1", 0f, 3.0f, 1f, 30f, 1f, 1f, false, 0f, "Attack_L2"),
                M("Attack_L2", 0f, 3.0f, 1f, 30f, 0.4f, 1f, false, 0f, "Attack_L3"),
                M("Attack_L3", 0f, 3.2f, 1.3f, 40f, 0.5f, 0.95f),
                M("Attack_Heavy", 0f, 3.6f, 1.7f, 70f, 0.5f, 0.9f, true, 7f),
                M("Attack_Run", 3f, 6.5f, 1.25f, 36f, 0.9f, 1f, false, 5f)
            };
            g.GetComponent<WeaponHitbox>().length = 1.0f;
            Save(g, captain ? "Enemy_Captain" : "Enemy_Guard");
        }

        // The Warden.
        var bossGo = NewCharacter("Char_Boss", "Boss", 1.9f);
        var boss = bossGo.AddComponent<BossAI>();
        Configure(boss, "Varrow, the Oathbound Warden", 5200f, 170f, 150f, 0.25f, 12000, new string[0], 0f);
        boss.weaponModel = "Sword_Great";
        boss.hasShield = false;
        boss.blockChance = 0f;
        boss.canStrafe = false;
        boss.walkSpeed = 1.25f;
        boss.runSpeed = 1.25f;
        boss.turnSpeed = 200f;
        boss.trackSpeed = 150f;
        boss.aggression = 0.6f;
        boss.engageRange = 60f;
        boss.leash = 200f;
        boss.preferredRange = 4f;
        boss.moves = new[]
        {
            M("Boss_Sweep_R", 0f, 5.6f, 1f, 60f, 1.2f, 1f, true, 0f, "Boss_Sweep_L"),
            M("Boss_Sweep_L", 0f, 5.6f, 1f, 60f, 0.5f, 1f, true),
            M("Boss_Overhead", 0f, 6.0f, 1.35f, 80f, 0.9f, 1f, true, 3f),
            M("Boss_Thrust", 4.5f, 10f, 1.2f, 60f, 1f, 1f, true, 5f),
            M("Boss_Leap", 8f, 18f, 1.5f, 90f, 1.2f, 1f, true, 9f)
        };
        var bh = bossGo.GetComponent<WeaponHitbox>();
        bh.length = 1.45f;
        bh.radius = 0.2f;
        Save(bossGo, "Boss_Warden");
        AssetDatabase.SaveAssets();
        return "characters built";
    }

    static void Configure(EnemyAI ai, string name, float hp, float poise, float damage, float defense, int embers, string[] loot, float lootChance)
    {
        ai.displayName = name;
        ai.maxHealth = hp;
        ai.maxPoise = poise;
        ai.weaponDamage = damage;
        ai.defense = defense;
        ai.embers = embers;
        ai.loot = loot;
        ai.lootChance = lootChance;
    }

    public static string BuildHorse()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Creatures/Horse.fbx");
        if (src == null) return "no horse model";
        var root = new GameObject("Horse");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var anim = model.GetComponent<Animator>();
        if (anim == null) anim = model.AddComponent<Animator>();
        anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/Horse.controller");
        anim.applyRootMotion = true;
        var horseAvatar = AnimationAvatar("Assets/Art/Models/Creatures/Horse_Anims.fbx");
        if (horseAvatar != null) anim.avatar = horseAvatar;
        var cc = root.AddComponent<CharacterController>();
        cc.height = 1.9f;
        cc.radius = 0.55f;
        cc.center = new Vector3(0, 1.0f, 0);
        cc.stepOffset = 0.45f;
        cc.slopeLimit = 48f;
        var hc = root.AddComponent<HorseController>();
        hc.animator = anim;
        hc.model = model.transform;
        model.AddComponent<RootBoneLock>().rootBone = TransformUtil.FindDeep(model.transform, "Root");
        var relay = model.AddComponent<RootMotionRelay>();
        relay.horse = hc;
        var seatBone = TransformUtil.FindDeep(model.transform, "Seat");
        var seat = new GameObject("SeatSocket").transform;
        seat.SetParent(seatBone, false);
        seat.position = seatBone.position;
        seat.rotation = root.transform.rotation;
        hc.seat = seat;
        var interact = root.AddComponent<HorseInteract>();
        interact.horse = hc;
        interact.radius = 2.6f;
        var sp = model.AddComponent<SpringBoneChain>();
        var roots = new List<Transform>();
        foreach (var n in new[] { "Tail1", "Mane1A", "Mane2A", "Mane3A" })
        {
            var t = TransformUtil.FindDeep(model.transform, n);
            if (t != null) roots.Add(t);
        }
        sp.roots = roots.ToArray();
        sp.damping = 0.1f;
        sp.stiffness = 0.12f;
        sp.gravity = 10f;
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var bounds = smr.localBounds;
            bounds.Expand(1.5f);
            smr.localBounds = bounds;
        }
        TransformUtil.SetLayerRecursive(root, Layers.Character);
        string info = "horse built, seat height " + seatBone.position.y.ToString("0.00");
        Save(root, "Horse");
        return info;
    }

    /// <summary>Drops stale Animator overrides on prefab instances in the open scene.</summary>
    public static string RepairSceneAnimators()
    {
        int n = 0;
        foreach (var a in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(a)) continue;
            PrefabUtility.RevertObjectOverride(a, InteractionMode.AutomatedAction);
            if (a.runtimeAnimatorController != null) n++;
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        return "scene animators with controllers: " + n;
    }

    public static string BuildAll()
    {
        string r = BuildControllers() + "\n" + BuildProps() + "\n" + BuildCharacters() + "\n" + BuildHorse();
        // Prefabs whose bytes did not change are not rewritten, so refresh their cached controller links.
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.StartsWith("Assets/Prefabs/World")) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
        return r + "\n" + RepairSceneAnimators();
    }
}
