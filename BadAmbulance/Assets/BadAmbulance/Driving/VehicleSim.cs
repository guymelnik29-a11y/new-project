using System;

namespace BadAmbulance.Driving
{
    public struct DriveInput
    {
        public double steer;    // -1 left .. +1 right
        public double throttle; // 0..1
        public double brake;    // 0..1, held at a standstill it reverses
        public bool handbrake;
    }

    public class Wheel
    {
        public double x, z, side, antiRoll;
        public bool front, driven;
        public double mass, stiffness, damping, sag; // mass = its share of the vehicle

        public double spin, angle, steer; // rad/s, rad, rad
        public double travel, load, grip;
        public double slip, brakeSlip, driveSlip; // 1 = at the limit of grip
        public bool grounded, locked;
        public Surface surface;
        internal double ux, uy; // how far the tyre carcass is bent
        internal Vec3d normal, at;
        internal double rate;
    }

    /// <summary>
    /// A road vehicle: a rigid body on four sprung wheels, with real tyres, engine, automatic gearbox and brakes.
    /// Knows nothing about Unity. Same maths and same numbers as ambulance-physics/vehicle.js, and checked against it.
    /// </summary>
    public class VehicleSim
    {
        public const double Gravity = 9.81;
        /// <summary>One physics step. The tyres need it this short.</summary>
        public const double StepTime = 1.0 / 480;

        const double AirDensity = 1.225, TyreC = 1.4, Rpm = 30 / Math.PI;
        static readonly double TyreB = Math.Tan(Math.PI / (2 * TyreC));

        public readonly VehicleSpec spec;
        public readonly RigidState body;
        public readonly Wheel[] wheels = new Wheel[4]; // front left, front right, rear left, rear right
        public IGround ground;
        public DriveInput input;
        public Vec3d wind;
        public double maxKmh;
        public double gripScale = 1; // for example 0.5 in an earthquake
        public bool abs = true, stability = true, autoHold = true;

        double steer, shiftTime, sinceShift, engine, traction, reverseHold, leanAccel;
        readonly double converter, wheelbase;
        readonly int drivenCount;
        readonly double[] escBrake = new double[4], escEase = new double[2];

        /// <summary>-1 is reverse, 1 is first gear.</summary>
        public int Gear { get; private set; }
        public double SpeedKmh => Vec3d.Dot(body.velocity, body.Forward) * 3.6;
        public double EngineRpm => engine * Rpm;
        /// <summary>Angle of the front wheels in radians, positive to the left.</summary>
        public double SteerAngle => steer;
        public bool Flipped => body.Up.y < 0.35;

        /// <summary>0 = gripping, 1 = at the limit, above 1 = sliding. For screech sound and smoke.</summary>
        public double Skid
        {
            get
            {
                if (body.velocity.Length <= 1.5) return 0;
                double most = 0;
                foreach (Wheel w in wheels) if (w.grounded) most = Math.Max(most, w.slip);
                return most;
            }
        }

        public VehicleSim(VehicleSpec spec, IGround ground)
        {
            this.spec = spec;
            this.ground = ground;
            maxKmh = spec.maxKmh;
            body = new RigidState(spec.mass, spec.inertia);
            wheelbase = spec.front.z - spec.rear.z;
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                AxleSpec axle = front ? spec.front : spec.rear;
                double side = (i & 1) == 0 ? 1 : -1, share = (front ? -spec.rear.z : spec.front.z) / wheelbase;
                double m = spec.mass * share / 2, turn = 2 * Math.PI * axle.hz, k = m * (turn * turn);
                bool driven = spec.drive == DrivenWheels.All || front == (spec.drive == DrivenWheels.Front);
                if (driven) drivenCount++;
                wheels[i] = new Wheel
                {
                    x = side * axle.track / 2, z = axle.z, side = side, front = front, driven = driven, antiRoll = axle.antiRoll,
                    mass = m, stiffness = k, damping = 2 * axle.damping * Math.Sqrt(k * m), sag = m * Gravity / k,
                };
            }
            double stall = spec.peakRpm * 0.0606; // the converter stalls at about 58% of peak-power rpm
            converter = Torque(spec.peakRpm * 0.58) / (stall * stall);
            PlaceAt(0, 0, 0);
        }

        /// <summary>Puts the vehicle, stopped, on the ground at a place.</summary>
        public void PlaceAt(double x, double z, double yaw, double fromHeight = 1e5)
        {
            body.StandOn(ground.Under(0, new Vec3d(x, fromHeight, z)), x, z, yaw, spec.cgHeight);
            body.velocity = body.spin = default;
            ResetDrive();
        }

        /// <summary>Stops the engine, gearbox and wheels from remembering what they did before a jump to another place.</summary>
        public void ResetDrive()
        {
            steer = shiftTime = reverseHold = leanAccel = 0;
            Gear = 1;
            sinceShift = 1;
            engine = spec.idleRpm / Rpm;
            traction = 1;
            foreach (Wheel w in wheels)
            {
                w.spin = w.steer = w.ux = w.uy = w.slip = w.brakeSlip = w.driveSlip = 0;
                w.travel = w.sag;
                w.load = w.grip = w.mass * Gravity;
                w.locked = w.grounded = true;
            }
        }

        /// <summary>Starts at a speed, as if it had been driving. For tests and for cars that appear on the road.</summary>
        public void SetRolling(double kmh, int gear)
        {
            body.velocity = body.Forward * (kmh / 3.6);
            Gear = gear;
            foreach (Wheel w in wheels) { w.spin = kmh / 3.6 / spec.wheelRadius; w.locked = false; }
        }

        public void Step(double dt)
        {
            RigidState b = body;
            Vec3d before = b.velocity;
            double v = Vec3d.Dot(b.velocity, b.Forward), speed = Math.Abs(v);

            // Pedals. Holding the brake at a standstill selects reverse, holding the gas selects drive.
            double gas = Pedal(input.throttle), brake = Pedal(input.brake);
            if (Gear > 0 && brake > 0.1 && gas < 0.05 && speed < 0.4)
            {
                if ((reverseHold += dt) > 0.35) { Gear = -1; reverseHold = 0; }
            }
            else if (Gear < 0 && gas > 0.05 && speed < 0.6) Gear = 1;
            else reverseHold = 0;
            if (Gear < 0) { double t = gas; gas = brake; brake = t; }
            if (brake > 0.3) gas = 0; // both pedals: the brake wins
            if (autoHold && gas < 0.02 && speed < 0.6) brake = Math.Max(brake, 1 - speed);
            double limit = (Gear < 0 ? spec.reverseKmh : maxKmh) / 3.6;
            gas *= Clamp((limit * 1.02 - speed) / 1.2, 0, 1);

            UpdateSteering(dt, speed);
            UpdateSuspension();
            double drive = UpdateDrivetrain(dt, gas, v);
            UpdateStability(v);

            double lowFront = Math.Min(wheels[0].grip, wheels[1].grip), lowRear = Math.Min(wheels[2].grip, wheels[3].grip);
            double geared = Ratio();
            for (int i = 0; i < 4; i++)
            {
                Wheel w = wheels[i];
                double torque = brake * (w.front ? spec.brakeFront : spec.brakeRear);
                // ABS holds each wheel just short of its peak grip.
                // When one side is slippery the other is held back, so braking does not spin the vehicle.
                double hold = w.front ? Math.Min(w.grip, 2 * lowFront + 0.1 * w.load) : lowRear;
                if (abs && speed > 1.5) torque = Math.Min(torque * escEase[i & 1], hold * spec.wheelRadius * Clamp(0.95 + 0.8 * (0.95 - w.brakeSlip), 0, 1.7));
                torque += escBrake[i];
                if (stability && w.driveSlip > 1) torque += Math.Min(3000, (w.driveSlip - 1) * 6000) * (spec.mass / 3900);
                if (input.handbrake && !w.front) torque = Math.Max(torque, spec.brakeHand);
                Tyre(dt, w, w.driven ? drive / drivenCount : 0, torque, w.driven ? 0.05 * geared * geared / drivenCount : 0);
            }

            // Air. Wind pushes the tall flat sides hard.
            Vec3d air = b.ToLocal(b.velocity - wind);
            double q = -0.5 * AirDensity * air.Length;
            b.AddForce(b.ToWorld(new Vec3d(q * spec.dragSide * air.x, q * spec.dragTop * air.y, q * spec.dragFront * air.z)), b.Up * spec.dragHeight);
            b.AddForce(new Vec3d(0, -spec.mass * Gravity, 0));

            b.Integrate(dt);
            double lean = Vec3d.Dot(b.velocity - before, b.Left) / dt;
            leanAccel += (lean - leanAccel) * Math.Min(1, dt * 12);
        }

        void UpdateSteering(double dt, double speed)
        {
            // A driver never throws full lock on at speed: allow what the tyres can use and a little more.
            double max = Math.Min(spec.steerLock, wheelbase * 7.8 * spec.tyreMu / Math.Max(speed * speed, 1) + 0.07);
            double wanted = double.IsFinite(input.steer) ? Clamp(input.steer, -1, 1) : 0;
            double target = -wanted * max;
            bool back = Math.Abs(target) < Math.Abs(steer) || target * steer < 0;
            double step = (back ? spec.steerCentreRate : spec.steerRate) * dt;
            steer += Clamp(target - steer, -step, step);
            // Ackermann: the inner wheel turns tighter.
            double t = Math.Tan(steer);
            for (int i = 0; i < 2; i++) wheels[i].steer = Math.Atan(t / (1 - t * wheels[i].x / wheelbase));
        }

        void UpdateSuspension()
        {
            RigidState b = body;
            for (int i = 0; i < 4; i++)
            {
                Wheel w = wheels[i];
                Vec3d r = b.ToWorld(new Vec3d(w.x, -(spec.cgHeight + w.sag), w.z)); // tyre bottom at full droop
                Vec3d p = b.position + r;
                GroundHit g = ground.Under(i, new Vec3d(p.x, p.y + 0.35, p.z));
                double lean = Vec3d.Dot(b.Up, g.normal);
                double travel = lean > 0.25 ? (g.height - p.y) * g.normal.y / lean : 0;
                w.grounded = travel > 0;
                w.travel = Clamp(travel, 0, w.sag + spec.travel);
                w.surface = g.surface;
                w.normal = g.normal;
                w.at = r + b.Up * travel;
                w.rate = w.grounded ? -Vec3d.Dot(b.VelocityAt(w.at), g.normal) / lean : 0;
                w.load = w.grounded ? travel : 0; // the unclamped travel, until the second pass turns it into newtons
            }
            for (int i = 0; i < 4; i += 2)
            {
                double left = wheels[i].load, right = wheels[i + 1].load;
                Support(wheels[i], left, right);
                Support(wheels[i + 1], right, left);
            }
        }

        void Support(Wheel w, double travel, double other)
        {
            if (!w.grounded) { w.load = 0; return; }
            double over = travel - (w.sag + spec.travel * 0.75);
            double f = w.stiffness * travel + w.damping * w.rate * (w.rate > 0 ? 0.8 : 1.25) + w.antiRoll * (travel - other);
            if (over > 0) f += w.stiffness * 30 * over + w.damping * 4 * Math.Max(0, w.rate); // bump stop
            w.load = Clamp(f, 0, w.mass * Gravity * 8);
            body.AddForce(w.normal * w.load, w.at);
        }

        double Ratio() => (Gear < 0 ? -spec.reverseGear : spec.gears[Gear - 1]) * spec.finalDrive;
        double RpmIn(int gear, double v) => Math.Max(0, v) / spec.wheelRadius * spec.gears[gear - 1] * spec.finalDrive * Rpm;

        /// <summary>Engine, torque converter and automatic gearbox. Returns the torque at the driven wheels.</summary>
        double UpdateDrivetrain(double dt, double gas, double v)
        {
            double axle = 0, spinning = 0;
            foreach (Wheel w in wheels) if (w.driven) { axle += w.spin / drivenCount; spinning += w.driveSlip / drivenCount; }
            double ratio = Ratio(), turbine = axle * ratio;

            // Shift on road speed, not wheelspin.
            sinceShift += dt;
            shiftTime = Math.Max(0, shiftTime - dt);
            if (Gear > 0 && sinceShift > 0.7)
            {
                int next = Gear;
                if (Gear < spec.gears.Length && RpmIn(Gear, v) > spec.peakRpm * (0.5 + gas * 0.485)) next++;
                else if (Gear > 1 && RpmIn(Gear, v) < spec.peakRpm * (0.28 + gas * 0.2) && RpmIn(Gear - 1, v) < spec.peakRpm * 0.92) next--;
                if (next != Gear) { Gear = next; shiftTime = 0.22; sinceShift = 0; }
            }

            // Traction control eases the engine when the driven wheels spin.
            traction = Clamp(traction + (stability && spinning > 1.3 ? -8 : 2.5) * dt, 0.08, 1);
            double pedal = gas * traction * (shiftTime > 0 ? 0.4 : 1);

            double e = engine, rpm = e * Rpm;
            double idle = Clamp((spec.idleRpm / Rpm - e) * 6, 0, 200);
            double torque = pedal * Torque(rpm) - (1 - pedal) * (12 + spec.engineDrag * rpm) + idle;
            double sr = turbine / Math.Max(e, 1);
            double pump = converter * e * e * Clamp((1 - sr) * 7, -0.5, 1);
            engine = Math.Max(30, e + (torque - pump) / spec.engineInertia * dt);
            double boost = sr < 0.85 ? 2 - Clamp(sr, 0, 1) / 0.85 : 1;
            return pump * boost * ratio * 0.93;
        }

        /// <summary>Brakes single wheels, or eases the brakes on one side, to stop a spin or a rollover.</summary>
        void UpdateStability(double v)
        {
            escBrake[0] = escBrake[1] = escBrake[2] = escBrake[3] = 0;
            escEase[0] = escEase[1] = 1;
            if (!stability || v < 3) return;
            double yaw = body.ToWorld(body.spin).y, mu = 0, size = spec.mass / 3900;
            foreach (Wheel w in wheels) mu = Math.Max(mu, SurfaceGrip.Of(w.surface).mu);
            double most = 0.85 * mu * spec.tyreMu * gripScale * Gravity / v;
            double want = Clamp(v * steer / (wheelbase + 0.0045 * v * v), -most, most);
            double err = yaw - want; // positive: turning further left than asked
            double spin = Math.Abs(err) - 0.06;
            if (spin > 0)
            {
                escBrake[err > 0 ? 1 : 0] += Math.Min(3800, spin * 16000) * size;
                escEase[err > 0 ? 0 : 1] = Clamp(1 - spin * 6, 0.1, 1);
            }
            double lean = Math.Abs(leanAccel) - spec.leanLimit;
            if (lean > 0)
            {
                escBrake[leanAccel > 0 ? 1 : 0] += Math.Min(4200, lean * 4000) * size;
                traction = Math.Min(traction, 0.3);
            }
        }

        /// <summary>One tyre: slip bends the carcass, which gives grip that peaks and then lets go.</summary>
        void Tyre(double dt, Wheel w, double drive, double brake, double gearInertia)
        {
            double R = spec.wheelRadius, I = spec.wheelInertia + gearInertia, fx = 0;
            w.slip = w.brakeSlip = w.driveSlip = w.grip = 0;
            if (w.grounded && w.load > 1)
            {
                SurfaceGrip surf = SurfaceGrip.Of(w.surface);
                Vec3d n = w.normal, dir = body.Forward * Math.Cos(w.steer) + body.Left * Math.Sin(w.steer);
                Vec3d f = (dir - n * Vec3d.Dot(dir, n)).Normalized, l = Vec3d.Cross(n, f), vel = body.VelocityAt(w.at);
                double vx = Vec3d.Dot(vel, f), vy = Vec3d.Dot(vel, l), sx = vx - w.spin * R;
                double V = Math.Max(Math.Max(Math.Abs(vx), Math.Abs(w.spin * R)), Math.Abs(vy));
                w.ux = (w.ux + sx * dt) / (1 + V / spec.relaxX * dt);
                w.uy = (w.uy + vy * dt) / (1 + V / spec.relaxY * dt);
                double px = spec.slipX * surf.soft, py = spec.slipY * surf.soft;
                double kx = w.ux / spec.relaxX / px, ky = w.uy / spec.relaxY / py, slip = Math.Sqrt(kx * kx + ky * ky);
                if (V < 1 && slip > 1.5)
                {
                    double back = 1.5 / slip;
                    w.ux *= back; w.uy *= back; kx *= back; ky *= back;
                    slip = 1.5;
                }
                double mu = spec.tyreMu * surf.mu * gripScale * Clamp(1 - spec.loadSense * (w.load / (w.mass * Gravity) - 1), 0.6, 1.15);
                double max = w.grip = mu * w.load;
                double k = slip > 1e-6 ? max * GripCurve(slip) / slip : max * TyreC * TyreB;
                fx = -k * kx;
                double fy = -k * ky;
                // Near a standstill the tyre is a spring; damp it so the vehicle settles instead of rocking.
                double still = 1 - Math.Min(1, V / 1.5);
                if (still > 0 && slip < 1)
                {
                    double stiff = Math.Sqrt(max * TyreC * TyreB * w.mass / (py * spec.relaxY));
                    fy -= still * stiff * vy;
                    fx -= still * (w.locked ? stiff : 0.25 * I / (R * R * dt)) * sx;
                    double m = Math.Sqrt(fx * fx + fy * fy);
                    if (m > max) { fx *= max / m; fy *= max / m; }
                }
                body.AddForce(f * fx + l * fy, w.at);
                w.slip = slip;
                w.brakeSlip = Math.Max(0, vx >= 0 ? kx : -kx);
                w.driveSlip = Math.Max(0, Gear < 0 ? kx : -kx);
                brake += spec.rolling * surf.roll * w.load * R;
            }
            w.spin += (drive - fx * R) / I * dt;
            double stop = brake / I * dt;
            w.locked = Math.Abs(w.spin) <= stop;
            w.spin = w.locked ? 0 : w.spin - Math.Sign(w.spin) * stop;
            w.angle = (w.angle + w.spin * dt) % (Math.PI * 2);
        }

        /// <summary>Rises to 1 at the peak, then falls to 0.81 in a full slide.</summary>
        static double GripCurve(double s) => Math.Sin(TyreC * Math.Atan(TyreB * s));

        double Torque(double rpm)
        {
            double[] x = spec.torqueRpm, y = spec.torqueNm;
            if (rpm <= x[0]) return y[0];
            for (int i = 1; i < x.Length; i++) if (rpm < x[i]) return y[i - 1] + (rpm - x[i - 1]) / (x[i] - x[i - 1]) * (y[i] - y[i - 1]);
            return y[y.Length - 1];
        }

        static double Pedal(double v) => double.IsFinite(v) ? Clamp(v, 0, 1) : 0;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
