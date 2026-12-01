using System.Collections.Generic;
using UnityEngine;

namespace Ashfall
{
    /// <summary>
    /// Sweeps a capsule along the weapon between frames while a hit window is open, so fast swings
    /// cannot tunnel through targets. Each target is hit once per swing.
    /// </summary>
    public class WeaponHitbox : MonoBehaviour
    {
        public Transform socket;
        public float length = 1.0f;
        public float radius = 0.16f;
        public float baseOffset = 0.1f;

        CombatActor owner;
        DamageInfo template;
        bool active;
        Vector3 prevBase, prevTip;
        readonly HashSet<object> alreadyHit = new HashSet<object>();
        static readonly Collider[] buffer = new Collider[24];

        public bool Active { get { return active; } }
        public Vector3 Tip { get { return socket != null ? socket.position + socket.up * length * socket.lossyScale.y : transform.position; } }
        public Vector3 Base { get { return socket != null ? socket.position + socket.up * baseOffset * socket.lossyScale.y : transform.position; } }

        void Awake() { owner = GetComponent<CombatActor>(); }

        public void Begin(DamageInfo info)
        {
            template = info;
            active = true;
            alreadyHit.Clear();
            prevBase = Base;
            prevTip = Tip;
        }

        public void End() { active = false; }

        void LateUpdate()
        {
            if (!active || socket == null) return;
            Vector3 b = Base, t = Tip;
            const int steps = 4;
            float r = radius * socket.lossyScale.y;
            for (int i = 1; i <= steps; i++)
            {
                float f = i / (float)steps;
                Sweep(Vector3.Lerp(prevBase, b, f), Vector3.Lerp(prevTip, t, f), r);
            }
            prevBase = b;
            prevTip = t;
        }

        void Sweep(Vector3 a, Vector3 b, float r)
        {
            int n = Physics.OverlapCapsuleNonAlloc(a, b, r, buffer, Layers.CharacterMask | Layers.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = buffer[i];
                var target = col.GetComponentInParent<IHittable>();
                if (target == null || ReferenceEquals(target, owner) || alreadyHit.Contains(target)) continue;
                alreadyHit.Add(target);
                var info = template;
                Vector3 mid = (a + b) * 0.5f;
                info.point = col.ClosestPoint(mid);
                if ((info.point - mid).sqrMagnitude < 0.0001f) info.point = col.bounds.ClosestPoint(mid);
                info.direction = (b - a).normalized;
                if (target.Hit(info) && owner != null) owner.OnHitLanded(target, info);
            }
        }
    }
}
