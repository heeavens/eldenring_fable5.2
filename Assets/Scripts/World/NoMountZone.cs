using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Riders are set down at the threshold; horses do not enter the keep.</summary>
    public class NoMountZone : MonoBehaviour
    {
        void OnTriggerStay(Collider other)
        {
            var horse = other.GetComponentInParent<HorseController>();
            if (horse == null || !horse.HasRider) return;
            horse.Halt();
            var p = PlayerController.Instance;
            if (p != null && p.mode == PlayerController.Mode.Mounted)
            {
                GameUI.Toast(horse.horseName + " will not enter the keep");
                p.BeginDismount();
            }
        }
    }
}
