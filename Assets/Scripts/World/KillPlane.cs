using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Kills anything that falls out of the world.</summary>
    public class KillPlane : MonoBehaviour
    {
        public float height = -40f;

        void Update()
        {
            var p = PlayerController.Instance;
            if (p != null && !p.isDead && p.transform.position.y < height)
                p.Hit(new DamageInfo { amount = 99999f, unblockable = true, point = p.Center, direction = Vector3.down });
        }
    }
}
