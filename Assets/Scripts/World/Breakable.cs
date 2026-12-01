using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Crates and barrels: one solid blow scatters them.</summary>
    public class Breakable : MonoBehaviour, IHittable
    {
        public string lootItem = "";
        [Range(0f, 1f)] public float lootChance = 0.3f;
        bool broken;

        public bool Hit(DamageInfo info)
        {
            if (broken) return false;
            broken = true;
            var b = GetComponentInChildren<Renderer>();
            Vector3 c = b != null ? b.bounds.center : transform.position;
            Fx.Spawn("wood", c, info.direction);
            Sfx.Play("break", c);
            if (!string.IsNullOrEmpty(lootItem) && Random.value < lootChance) Pickup.Spawn(lootItem, 1, c);
            gameObject.SetActive(false);
            return true;
        }
    }
}
