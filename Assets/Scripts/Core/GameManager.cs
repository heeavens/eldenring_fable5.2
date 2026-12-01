using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Contract between gameplay and the uGUI layer. Implemented by GameHud.</summary>
    public interface IGameUI
    {
        bool AnyMenuOpen { get; }
        void SetPrompt(string text);
        void Toast(string text, Sprite icon);
        void Banner(string title, string subtitle, Color color, float seconds);
        void AreaTitle(string name);
        void SetBoss(CombatActor boss, string title);
        void SetLockTarget(CombatActor target);
        void FadeScreen(float alpha, float seconds);
        void DamageFlash(float strength);
        void OpenInventory();
        void OpenRest(Wayfire wayfire);
        void OpenPause();
        void CloseMenus();
    }

    public static class GameUI
    {
        public static IGameUI Hud;
        public static bool MenuOpen { get { return Hud != null && Hud.AnyMenuOpen; } }
        public static void Prompt(string text) { if (Hud != null) Hud.SetPrompt(text); }
        public static void Toast(string text, Sprite icon = null) { if (Hud != null) Hud.Toast(text, icon); }
        public static void Banner(string title, string sub, Color color, float seconds = 4f) { if (Hud != null) Hud.Banner(title, sub, color, seconds); }
        public static void AreaTitle(string name) { if (Hud != null) Hud.AreaTitle(name); }
        public static void Boss(CombatActor boss, string title) { if (Hud != null) Hud.SetBoss(boss, title); }
        public static void LockTarget(CombatActor t) { if (Hud != null) Hud.SetLockTarget(t); }
        public static void Fade(float alpha, float seconds) { if (Hud != null) Hud.FadeScreen(alpha, seconds); }
        public static void DamageFlash(float s) { if (Hud != null) Hud.DamageFlash(s); }
    }

    /// <summary>Effect and sound facades; managers register handlers so gameplay never depends on them existing.</summary>
    public static class Fx
    {
        public static Action<string, Vector3, Vector3> Handler;
        public static void Spawn(string id, Vector3 position, Vector3 direction) { if (Handler != null) Handler(id, position, direction); }
    }

    public static class Sfx
    {
        public static Action<string, Vector3, float> Handler;
        public static void Play(string id, Vector3 position, float volume = 1f) { if (Handler != null) Handler(id, position, volume); }
    }

    public abstract class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();
        public float radius = 2.4f;
        public abstract string Prompt { get; }
        public virtual bool Available { get { return true; } }
        public virtual Vector3 Point { get { return transform.position; } }
        public abstract void Interact(PlayerController player);
        protected virtual void OnEnable() { All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public PlayerController player;
        public HorseController horse;
        public Wayfire lastWayfire;
        public Transform startPoint;

        [Header("Progression")]
        public int embers;
        public int level = 1;
        public int vigor = 10, endurance = 10, strength = 10;

        /// <summary>Set while a cutscene holds the camera; gameplay input is ignored.</summary>
        public static bool Cinematic;
        public bool Paused { get; private set; }
        public bool Respawning { get; private set; }
        public float PlayTime { get; private set; }
        public EmberRemnant remnant;
        public event Action Rested;

        void Awake()
        {
            Instance = this;
            Cinematic = false;
        }

        void Start()
        {
            GraphicsOptions.Load();
            // The equipped longsword sits in the bag too, so it can be swapped back after trying the Cinderbrand.
            if (player != null)
            {
                player.inventory.Add("sword_long");
                player.inventory.Add("sword_cinder");
            }
            ApplyStats(true);
            SetCursor(false);
            GameUI.Fade(1f, 0f);
            GameUI.Fade(0f, 2.5f);
            StartCoroutine(Intro());
        }

        IEnumerator Intro()
        {
            yield return new WaitForSeconds(2.2f);
            GameUI.AreaTitle("The Ashen Moor");
        }

        void Update()
        {
            GameInput.Poll();
            PlayTime += Time.unscaledDeltaTime;
            bool menu = GameUI.MenuOpen;
            GameInput.Enabled = !menu && !Respawning && !Cinematic;
            if (!menu && !Respawning && player != null && !player.isDead)
            {
                if (GameInput.PausePressed && GameUI.Hud != null) GameUI.Hud.OpenPause();
                else if (GameInput.InventoryPressed && GameUI.Hud != null) GameUI.Hud.OpenInventory();
                else if (GameInput.TeleportIndex >= 0) Showcase.Request(GameInput.TeleportIndex);
            }
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            SetCursor(paused);
        }

        public static void SetCursor(bool visible)
        {
            Cursor.visible = visible;
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
        }

        // ------------------------------------------------------------ progression
        public int LevelCost { get { return Mathf.RoundToInt(420f * Mathf.Pow(1.12f, level - 1) + 60f * (level - 1)); } }

        public int Attribute(string name)
        {
            switch (name)
            {
                case "vigor": return vigor;
                case "endurance": return endurance;
                default: return strength;
            }
        }

        public bool TryLevel(string attribute)
        {
            int cost = LevelCost;
            if (embers < cost) return false;
            embers -= cost;
            level++;
            if (attribute == "vigor") vigor++;
            else if (attribute == "endurance") endurance++;
            else strength++;
            ApplyStats(false);
            Sfx.Play("level_up", player.transform.position);
            return true;
        }

        public float MaxHealthFor(int vig) { return 420f + 32f * (vig - 10); }
        public float MaxStaminaFor(int end) { return 96f + 3.5f * (end - 10); }
        public float DamageScaleFor(int str) { return 1f + 0.04f * (str - 10); }

        public void ApplyStats(bool refill)
        {
            if (player == null) return;
            var inv = player.inventory;
            float hpRatio = player.maxHealth > 0 ? player.health / player.maxHealth : 1f;
            player.maxHealth = MaxHealthFor(vigor) * (1f + inv.TalismanBonus("vigor"));
            player.maxStamina = MaxStaminaFor(endurance) * (1f + inv.TalismanBonus("endurance"));
            var weapon = ItemDatabase.Get(inv.weaponId);
            player.weaponDamage = (weapon != null ? weapon.damage : 40f) * DamageScaleFor(strength);
            var shield = ItemDatabase.Get(inv.shieldId);
            player.hasShield = shield != null;
            player.guardStability = shield != null ? shield.guardStability : 0.2f;
            player.guardAbsorb = shield != null ? shield.guardAbsorb : 0.5f;
            player.health = refill ? player.maxHealth : Mathf.Min(player.maxHealth, hpRatio * player.maxHealth);
            if (refill) player.stamina = player.maxStamina;
        }

        public void AddEmbers(int amount)
        {
            embers += amount;
        }

        // ------------------------------------------------------------ rest / death
        public void Rest(Wayfire wayfire)
        {
            bool firstVisit = lastWayfire != wayfire;
            lastWayfire = wayfire;
            player.health = player.maxHealth;
            player.stamina = player.maxStamina;
            player.inventory.flaskCharges = player.inventory.flaskMax;
            player.inventory.NotifyChanged();
            EnemyAI.ResetAll();
            if (Rested != null) Rested();
            if (firstVisit) GameUI.Toast("Wayfire kindled: " + wayfire.siteName);
        }

        public void OnPlayerDied()
        {
            if (!Respawning) StartCoroutine(RespawnRoutine());
        }

        IEnumerator RespawnRoutine()
        {
            Respawning = true;
            Vector3 deathPos = player.transform.position;
            yield return new WaitForSeconds(1.6f);
            GameUI.Banner("ASHES TO ASHES", "", new Color(0.62f, 0.12f, 0.08f), 3.6f);
            Sfx.Play("death_toll", deathPos);
            yield return new WaitForSeconds(2.6f);
            GameUI.Fade(1f, 1.0f);
            yield return new WaitForSeconds(1.3f);

            if (embers > 0)
            {
                if (remnant != null) Destroy(remnant.gameObject);
                remnant = EmberRemnant.Create(deathPos, embers);
                embers = 0;
            }
            GameUI.Boss(null, null);
            EnemyAI.ResetAll();
            if (horse != null) horse.Dismiss();
            Vector3 pos = lastWayfire != null ? lastWayfire.SpawnPoint : (startPoint != null ? startPoint.position : player.transform.position);
            Quaternion rot = lastWayfire != null ? lastWayfire.SpawnRotation : (startPoint != null ? startPoint.rotation : Quaternion.identity);
            player.Respawn(pos, rot);
            player.inventory.flaskCharges = player.inventory.flaskMax;
            ApplyStats(true);
            if (Rested != null) Rested();
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.SnapBehind();
            yield return new WaitForSeconds(0.6f);
            GameUI.Fade(0f, 1.6f);
            Respawning = false;
        }
    }
}
