using System.Collections;
using UnityEngine;

namespace Ashfall
{
    public class AreaTrigger : MonoBehaviour
    {
        public string areaName = "";
        public bool interior;
        float lastShown = -999f;

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerController>() == null) return;
            if (interior) AudioManager.InteriorBlend = 1f;
            if (!string.IsNullOrEmpty(areaName) && Time.time - lastShown > 90f)
            {
                lastShown = Time.time;
                GameUI.AreaTitle(areaName);
            }
        }

        void OnTriggerExit(Collider other)
        {
            if (interior && other.GetComponentInParent<PlayerController>() != null) AudioManager.InteriorBlend = 0f;
        }
    }
}
