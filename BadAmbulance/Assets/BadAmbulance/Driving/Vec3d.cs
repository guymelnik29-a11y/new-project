using System;

namespace BadAmbulance.Driving
{
    /// <summary>
    /// Double-precision vector. The simulation uses +Y up, +Z forward, +X LEFT.
    /// Unity uses +X right, so <see cref="UnityAxes"/> converts at the edge and nowhere else.
    /// </summary>
    public struct Vec3d
    {
        public double x, y, z;

        public Vec3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }

        public static readonly Vec3d Up = new Vec3d(0, 1, 0);

        public static Vec3d operator +(Vec3d a, Vec3d b) => new Vec3d(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vec3d operator -(Vec3d a, Vec3d b) => new Vec3d(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vec3d operator *(Vec3d a, double s) => new Vec3d(a.x * s, a.y * s, a.z * s);

        public static double Dot(Vec3d a, Vec3d b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vec3d Cross(Vec3d a, Vec3d b) => new Vec3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

        public double Length => Math.Sqrt(x * x + y * y + z * z);

        public Vec3d Normalized
        {
            get { double l = Length; return l > 0 ? this * (1 / l) : this; }
        }

        public bool IsFinite => double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z);
    }

    /// <summary>Converts between the simulation's axes and Unity's. Mirroring X is its own inverse.</summary>
    public static class UnityAxes
    {
        /// <summary>Positions, velocities and normals.</summary>
        public static Vec3d Mirror(Vec3d v) => new Vec3d(-v.x, v.y, v.z);

        /// <summary>Angular velocity in world space: a rotation axis mirrors the other way round.</summary>
        public static Vec3d MirrorSpin(Vec3d w) => new Vec3d(w.x, -w.y, -w.z);

        public static void MirrorRotation(ref double x, ref double y, ref double z, ref double w) { y = -y; z = -z; }
    }
}
