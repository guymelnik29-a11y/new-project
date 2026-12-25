using UnityEngine;

namespace BadAmbulance
{
    /// <summary>A place to sit in the ambulance. The transform is where the player's feet go, facing forwards or sideways.</summary>
    public class Seat : MonoBehaviour, IUsable
    {
        [SerializeField] bool driver;
        [Tooltip("Where to stand after getting out. The first free one is used.")]
        [SerializeField] Transform[] exits = new Transform[0];

        public bool IsDriver => driver;
        public Transform[] Exits => exits;
        public Ambulance Vehicle { get; private set; }
        public int Index { get; private set; }

        internal void Bind(Ambulance vehicle, int index) { Vehicle = vehicle; Index = index; }

        public Player Occupant
        {
            get
            {
                foreach (Player p in Player.All) if (p.Vehicle == Vehicle && p.Seat == this) return p;
                return null;
            }
        }

        public string ActionFor(Player player)
        {
            if (player.Seat != null || player.Pushing != null || Occupant != null) return null;
            return driver ? "DRIVE" : "SIT DOWN";
        }

        public void Act(Player player) => player.AskToSit(this);
    }
}
