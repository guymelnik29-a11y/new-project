using System;

namespace BadAmbulance.Driving
{
    /// <summary>
    /// Asks the real ground once per wheel per physics frame and treats the answer as a flat slope until the next frame.
    /// This is what lets the driving run 480 steps a second with only four Unity ray casts per frame.
    /// </summary>
    public class HeldGround : IGround
    {
        readonly IGround source;
        readonly GroundHit[] hit = new GroundHit[4];
        readonly Vec3d[] at = new Vec3d[4];
        readonly bool[] fresh = new bool[4];

        public HeldGround(IGround source) { this.source = source; }

        public void NewFrame() { Array.Clear(fresh, 0, fresh.Length); }

        public GroundHit Under(int wheel, Vec3d point)
        {
            if (!fresh[wheel])
            {
                hit[wheel] = source.Under(wheel, point);
                at[wheel] = point;
                fresh[wheel] = true;
            }
            GroundHit g = hit[wheel];
            Vec3d moved = point - at[wheel];
            g.height -= (g.normal.x * moved.x + g.normal.z * moved.z) / g.normal.y;
            return g;
        }
    }
}
