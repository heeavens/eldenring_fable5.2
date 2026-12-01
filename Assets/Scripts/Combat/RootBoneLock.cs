using UnityEngine;

namespace Ashfall
{
    /// <summary>
    /// Pins the skeleton's root-motion bone to its rest pose after animation. The clips' forward travel is
    /// already applied to the body as root motion; without this the bone would replay it on top and the
    /// model would run ahead of its collider and snap back every cycle.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RootBoneLock : MonoBehaviour
    {
        public Transform rootBone;
        Vector3 restPosition;
        Quaternion restRotation;

        void Awake()
        {
            if (rootBone == null) rootBone = TransformUtil.FindDeep(transform, "Root");
            if (rootBone == null) { enabled = false; return; }
            restPosition = rootBone.localPosition;
            restRotation = rootBone.localRotation;
        }

        void LateUpdate()
        {
            rootBone.localPosition = restPosition;
            rootBone.localRotation = restRotation;
        }
    }
}
