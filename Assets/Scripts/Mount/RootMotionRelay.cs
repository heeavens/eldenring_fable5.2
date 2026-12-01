using UnityEngine;

namespace Ashfall
{
    /// <summary>Sits beside an Animator on a child model and hands its root motion to the horse body.</summary>
    [RequireComponent(typeof(Animator))]
    public class RootMotionRelay : MonoBehaviour
    {
        public HorseController horse;
        Animator animator;

        void Awake() { animator = GetComponent<Animator>(); }

        void OnAnimatorMove()
        {
            if (horse != null) horse.ApplyRootMotion(animator.deltaPosition);
        }
    }
}
