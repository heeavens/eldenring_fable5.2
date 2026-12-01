using UnityEngine;

namespace Ashfall
{
    public class HorseInteract : Interactable
    {
        public HorseController horse;
        public override string Prompt { get { return "Mount " + horse.horseName; } }
        public override Vector3 Point { get { return horse.transform.position; } }

        public override bool Available
        {
            get
            {
                var p = PlayerController.Instance;
                return horse != null && !horse.HasRider && horse.Speed < 2.5f && p != null && p.mode == PlayerController.Mode.Ground;
            }
        }

        public override void Interact(PlayerController player) { player.BeginMount(horse); }
    }
}
