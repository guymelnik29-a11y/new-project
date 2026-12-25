using BadAmbulance.Driving;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>Put on a ground object to say what it is made of. Ground without it counts as dry asphalt.</summary>
    public class GroundSurface : MonoBehaviour
    {
        public Surface surface = Surface.Asphalt;
    }
}
