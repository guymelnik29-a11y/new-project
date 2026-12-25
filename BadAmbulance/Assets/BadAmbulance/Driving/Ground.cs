namespace BadAmbulance.Driving
{
    public enum Surface { Asphalt, Wet, Gravel, Grass, Sand, Mud, Snow, Ice }

    /// <summary>What a wheel stands on.</summary>
    public struct GroundHit
    {
        public double height; // of the ground straight under the asked point
        public Vec3d normal;  // unit length
        public Surface surface;

        public static readonly GroundHit Flat = new GroundHit { height = 0, normal = Vec3d.Up, surface = Surface.Asphalt };
        public static readonly GroundHit Nothing = new GroundHit { height = -1e6, normal = Vec3d.Up, surface = Surface.Asphalt };
    }

    public interface IGround
    {
        /// <summary>Ground under <paramref name="point"/>, which belongs to wheel <paramref name="wheel"/>.</summary>
        GroundHit Under(int wheel, Vec3d point);
    }

    public struct SurfaceGrip
    {
        public double mu;   // peak grip
        public double roll; // rolling resistance multiplier
        public double soft; // loose ground slides more gradually

        static readonly SurfaceGrip[] Table =
        {
            new SurfaceGrip { mu = 1.0, roll = 1, soft = 1 },      // Asphalt
            new SurfaceGrip { mu = 0.7, roll = 1.1, soft = 1 },    // Wet
            new SurfaceGrip { mu = 0.6, roll = 2.5, soft = 1.8 },  // Gravel
            new SurfaceGrip { mu = 0.5, roll = 4, soft = 1.6 },    // Grass
            new SurfaceGrip { mu = 0.45, roll = 9, soft = 2.2 },   // Sand
            new SurfaceGrip { mu = 0.38, roll = 7, soft = 2 },     // Mud
            new SurfaceGrip { mu = 0.34, roll = 3, soft = 1.5 },   // Snow
            new SurfaceGrip { mu = 0.12, roll = 1, soft = 1 },     // Ice
        };

        public static SurfaceGrip Of(Surface s) => Table[(int)s];
    }
}
