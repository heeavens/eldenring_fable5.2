using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ashfall
{
    public enum Faction { Player, Enemy }

    public static class Layers
    {
        public const int Default = 0;
        public const int Character = 8;
        public const int Interact = 9;
        public const int NoCamera = 10;
        public static readonly int WorldMask = (1 << Default);
        public static readonly int CharacterMask = (1 << Character);
        public static readonly int CameraBlockMask = (1 << Default);
    }

    public struct DamageInfo
    {
        public float amount;
        public float poise;
        public float staminaDamage;
        public Vector3 point;
        public Vector3 direction;
        public CombatActor source;
        public bool heavy;
        public bool unblockable;
        public bool critical;
    }

    public interface IHittable
    {
        /// <summary>Returns true when the hit connected (used for hit-stop and effects).</summary>
        bool Hit(DamageInfo info);
    }

    [Serializable]
    public class ClipInfo
    {
        public string name;
        public float length;
        public bool loop;
        public float[] hit;
        public float[] iframes;
        public float[] parry;
        public float move;
        public float speed;
        public bool aoe;
        public bool HasHit { get { return hit != null && hit.Length == 2; } }
    }

    /// <summary>Clip timing exported by the Blender animation scripts; the single source for hit windows.</summary>
    public static class AnimMeta
    {
        [Serializable] class MetaFile { public ClipInfo[] clips; }
        static Dictionary<string, ClipInfo> clips;

        public static ClipInfo Get(string name)
        {
            if (clips == null) Load();
            ClipInfo c;
            if (clips.TryGetValue(name, out c)) return c;
            c = new ClipInfo { name = name, length = 1f };
            clips[name] = c;
            return c;
        }

        static void Load()
        {
            clips = new Dictionary<string, ClipInfo>();
            foreach (var file in new[] { "anim_meta", "anim_meta_horse" })
            {
                var asset = Resources.Load<TextAsset>(file);
                if (asset == null) continue;
                foreach (var c in JsonUtility.FromJson<MetaFile>(asset.text).clips) clips[c.name] = c;
            }
        }
    }

    /// <summary>Polled input for keyboard/mouse and gamepad. Poll() runs once per frame from GameManager.</summary>
    public static class GameInput
    {
        public static Vector2 Move, Look;
        public static bool SprintHeld, BlockHeld, RollPressed, RollReleased, LightPressed, HeavyPressed, ParryPressed;
        public static bool CrouchPressed, InteractPressed, UsePressed, LockPressed, WhistlePressed, InventoryPressed;
        public static bool PausePressed, NextItemPressed, PrevItemPressed, JumpPressed, AttackLeftPressed;
        public static bool MenuUp, MenuDown, MenuLeft, MenuRight, MenuConfirm, MenuCancel, MenuAlt;
        public static float RollHeldTime;
        /// <summary>0-based showcase destination picked with the number keys this frame, or -1.</summary>
        public static int TeleportIndex = -1;
        public static bool RollTap;
        public static bool UsingGamepad;
        public static bool Enabled = true;
        public static float MouseSensitivity = 0.12f;
        public static float StickSensitivity = 190f;

        public static void Poll()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            Move = Look = Vector2.zero;
            SprintHeld = BlockHeld = RollPressed = RollReleased = LightPressed = HeavyPressed = ParryPressed = false;
            CrouchPressed = InteractPressed = UsePressed = LockPressed = WhistlePressed = InventoryPressed = false;
            PausePressed = NextItemPressed = PrevItemPressed = JumpPressed = AttackLeftPressed = false;
            MenuUp = MenuDown = MenuLeft = MenuRight = MenuConfirm = MenuCancel = MenuAlt = false;
            TeleportIndex = -1;
            bool rollHeld = false;

            if (kb != null)
            {
                Vector2 m = Vector2.zero;
                if (kb.wKey.isPressed) m.y += 1;
                if (kb.sKey.isPressed) m.y -= 1;
                if (kb.dKey.isPressed) m.x += 1;
                if (kb.aKey.isPressed) m.x -= 1;
                if (m.sqrMagnitude > 0) { Move = m.normalized; UsingGamepad = false; }
                if (kb.leftAltKey.isPressed) Move *= 0.45f;
                rollHeld |= kb.spaceKey.isPressed;
                RollPressed |= kb.spaceKey.wasPressedThisFrame;
                RollReleased |= kb.spaceKey.wasReleasedThisFrame;
                bool shift = kb.leftShiftKey.isPressed;
                HeavyPressed |= kb.fKey.wasPressedThisFrame;
                ParryPressed |= kb.leftCtrlKey.wasPressedThisFrame;
                CrouchPressed |= kb.cKey.wasPressedThisFrame;
                InteractPressed |= kb.eKey.wasPressedThisFrame;
                UsePressed |= kb.rKey.wasPressedThisFrame;
                LockPressed |= kb.qKey.wasPressedThisFrame;
                WhistlePressed |= kb.vKey.wasPressedThisFrame;
                InventoryPressed |= kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame;
                PausePressed |= kb.escapeKey.wasPressedThisFrame;
                NextItemPressed |= kb.xKey.wasPressedThisFrame;
                PrevItemPressed |= kb.zKey.wasPressedThisFrame;
                MenuUp |= kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
                MenuDown |= kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame;
                MenuLeft |= kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame;
                MenuRight |= kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
                MenuConfirm |= kb.enterKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame;
                MenuCancel |= kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame;
                MenuAlt |= kb.rKey.wasPressedThisFrame;
                for (int i = 0; i < 8; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame) TeleportIndex = i;
                if (mouse != null)
                {
                    Look += mouse.delta.ReadValue() * MouseSensitivity;
                    if (mouse.leftButton.wasPressedThisFrame) { if (shift) HeavyPressed = true; else LightPressed = true; }
                    BlockHeld |= mouse.rightButton.isPressed;
                    AttackLeftPressed |= mouse.rightButton.wasPressedThisFrame;
                    LockPressed |= mouse.middleButton.wasPressedThisFrame;
                    float scroll = mouse.scroll.ReadValue().y;
                    if (scroll > 0.1f) NextItemPressed = true;
                    if (scroll < -0.1f) PrevItemPressed = true;
                }
            }
            if (pad != null)
            {
                Vector2 ls = pad.leftStick.ReadValue();
                if (ls.magnitude > 0.2f) { Move = Vector2.ClampMagnitude(ls, 1f); UsingGamepad = true; }
                Vector2 rs = pad.rightStick.ReadValue();
                if (rs.magnitude > 0.15f) Look += new Vector2(rs.x, rs.y) * StickSensitivity * Time.unscaledDeltaTime;
                rollHeld |= pad.buttonEast.isPressed;
                RollPressed |= pad.buttonEast.wasPressedThisFrame;
                RollReleased |= pad.buttonEast.wasReleasedThisFrame;
                LightPressed |= pad.rightShoulder.wasPressedThisFrame;
                HeavyPressed |= pad.rightTrigger.wasPressedThisFrame;
                BlockHeld |= pad.leftShoulder.isPressed;
                AttackLeftPressed |= pad.leftShoulder.wasPressedThisFrame;
                ParryPressed |= pad.leftTrigger.wasPressedThisFrame;
                CrouchPressed |= pad.leftStickButton.wasPressedThisFrame;
                InteractPressed |= pad.buttonSouth.wasPressedThisFrame;
                UsePressed |= pad.buttonWest.wasPressedThisFrame;
                LockPressed |= pad.rightStickButton.wasPressedThisFrame;
                WhistlePressed |= pad.buttonNorth.wasPressedThisFrame;
                InventoryPressed |= pad.selectButton.wasPressedThisFrame;
                PausePressed |= pad.startButton.wasPressedThisFrame;
                NextItemPressed |= pad.dpad.right.wasPressedThisFrame;
                PrevItemPressed |= pad.dpad.left.wasPressedThisFrame;
                MenuUp |= pad.dpad.up.wasPressedThisFrame;
                MenuDown |= pad.dpad.down.wasPressedThisFrame;
                MenuLeft |= pad.dpad.left.wasPressedThisFrame;
                MenuRight |= pad.dpad.right.wasPressedThisFrame;
                MenuConfirm |= pad.buttonSouth.wasPressedThisFrame;
                MenuCancel |= pad.buttonEast.wasPressedThisFrame;
                MenuAlt |= pad.buttonWest.wasPressedThisFrame;
            }
            RollTap = RollReleased && RollHeldTime < 0.28f;
            RollHeldTime = rollHeld ? RollHeldTime + Time.unscaledDeltaTime : 0f;
            SprintHeld = RollHeldTime > 0.28f;
            JumpPressed = RollPressed;
            if (!Enabled)
            {
                // Menus keep the Menu* flags; gameplay flags are cleared while a screen is open.
                Move = Look = Vector2.zero;
                SprintHeld = BlockHeld = RollPressed = RollReleased = LightPressed = HeavyPressed = ParryPressed = false;
                CrouchPressed = InteractPressed = UsePressed = LockPressed = WhistlePressed = false;
                NextItemPressed = PrevItemPressed = JumpPressed = AttackLeftPressed = RollTap = false;
                TeleportIndex = -1;
                RollHeldTime = 0f;
            }
        }
    }

    public static class TransformUtil
    {
        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++) SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

        public static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v;
        }

        public static bool GroundAt(Vector3 pos, out Vector3 hitPoint, float up = 30f, float down = 200f)
        {
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * up, Vector3.down, out hit, up + down, Layers.WorldMask, QueryTriggerInteraction.Ignore))
            {
                hitPoint = hit.point;
                return true;
            }
            hitPoint = pos;
            return false;
        }
    }
}
