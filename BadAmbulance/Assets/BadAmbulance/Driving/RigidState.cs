using System;

namespace BadAmbulance.Driving
{
    /// <summary>A rigid body: position of the centre of mass, rotation and speeds.</summary>
    public class RigidState
    {
        public readonly double mass;
        public readonly Vec3d inertia; // about the body's own X, Y, Z

        public Vec3d position, velocity; // world
        public Vec3d spin;               // rad/s, body frame
        public double qx, qy, qz, qw = 1;

        public Vec3d Left { get; private set; }
        public Vec3d Up { get; private set; }
        public Vec3d Forward { get; private set; }

        Vec3d force, torque; // world, body frame

        public RigidState(double mass, Vec3d inertia)
        {
            this.mass = mass;
            this.inertia = inertia;
            UpdateAxes();
        }

        public void SetRotation(double x, double y, double z, double w)
        {
            double l = Math.Sqrt(x * x + y * y + z * z + w * w);
            qx = x / l; qy = y / l; qz = z / l; qw = w / l;
            UpdateAxes();
        }

        /// <summary>Stands upright on the ground, facing <paramref name="yaw"/> (0 = +Z).</summary>
        public void StandOn(GroundHit g, double x, double z, double yaw, double height)
        {
            Vec3d n = g.normal;
            double a = Math.Acos(Math.Max(-1, Math.Min(1, n.y))), l = Math.Sqrt(n.x * n.x + n.z * n.z);
            if (l == 0) l = 1;
            double s = Math.Sin(a / 2), tx = n.z / l * s, tz = -n.x / l * s, tw = Math.Cos(a / 2);
            double sy = Math.Sin(yaw / 2), cy = Math.Cos(yaw / 2);
            qx = tx * cy - tz * sy; qy = tw * sy; qz = tz * cy + tx * sy; qw = tw * cy;
            UpdateAxes();
            position = new Vec3d(x + n.x * height, g.height + n.y * height, z + n.z * height);
        }

        void UpdateAxes()
        {
            double x = qx, y = qy, z = qz, w = qw;
            Left = new Vec3d(1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w));
            Up = new Vec3d(2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w));
            Forward = new Vec3d(2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y));
        }

        public Vec3d ToWorld(Vec3d v) => Left * v.x + Up * v.y + Forward * v.z;
        public Vec3d ToLocal(Vec3d v) => new Vec3d(Vec3d.Dot(v, Left), Vec3d.Dot(v, Up), Vec3d.Dot(v, Forward));

        /// <summary>Velocity of the point at world offset <paramref name="r"/> from the centre of mass.</summary>
        public Vec3d VelocityAt(Vec3d r) => velocity + Vec3d.Cross(ToWorld(spin), r);

        public void AddForce(Vec3d f) { force += f; }

        public void AddForce(Vec3d f, Vec3d r)
        {
            force += f;
            torque += ToLocal(Vec3d.Cross(r, f));
        }

        public void Integrate(double dt)
        {
            velocity += force * (dt / mass);
            Vec3d i = inertia, gyro = Vec3d.Cross(spin, new Vec3d(i.x * spin.x, i.y * spin.y, i.z * spin.z));
            spin += new Vec3d((torque.x - gyro.x) / i.x * dt, (torque.y - gyro.y) / i.y * dt, (torque.z - gyro.z) / i.z * dt);
            Move(dt);
            force = torque = default;
        }

        /// <summary>Moves at the current speeds, without forces.</summary>
        public void Move(double dt)
        {
            position += velocity * dt;
            double h = dt / 2, x = qx, y = qy, z = qz, s = qw;
            SetRotation(
                x + h * (s * spin.x + y * spin.z - z * spin.y),
                y + h * (s * spin.y + z * spin.x - x * spin.z),
                z + h * (s * spin.z + x * spin.y - y * spin.x),
                s - h * (x * spin.x + y * spin.y + z * spin.z));
        }
    }
}
