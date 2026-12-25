using System;

namespace BadAmbulance.Driving
{
    [Serializable]
    public class AxleSpec
    {
        public double z, track;       // metres from the centre of mass, metres between the wheels
        public double hz, damping;    // spring frequency, share of critical damping
        public double antiRoll;       // N per metre of difference between left and right
    }

    public enum DrivenWheels { All, Front, Rear }

    /// <summary>Every number that describes a road vehicle. SI units unless the name says otherwise.</summary>
    [Serializable]
    public class VehicleSpec
    {
        public double maxKmh, reverseKmh;
        public double mass;
        public Vec3d inertia; // pitch, yaw, roll
        public double length, width, height, clearance;
        public double cgHeight;
        public AxleSpec front, rear;
        public double travel; // upwards from rest
        public double wheelRadius, wheelInertia;
        public double tyreMu, slipX, slipY, relaxX, relaxY, loadSense, rolling;
        public double steerLock, steerRate, steerCentreRate; // rad, rad/s
        public double[] torqueRpm, torqueNm;
        public double idleRpm, peakRpm, engineInertia, engineDrag;
        public double[] gears;
        public double reverseGear, finalDrive;
        public DrivenWheels drive;
        public double brakeFront, brakeRear, brakeHand; // Nm per wheel
        public double dragFront, dragSide, dragTop, dragHeight;
        public double leanLimit; // sideways m/s2 where the stability system steps in

        /// <summary>A loaded long box ambulance. <see cref="maxKmh"/> is the number to change to make it slower or faster.</summary>
        public static VehicleSpec Ambulance() => new VehicleSpec
        {
            maxKmh = 90, reverseKmh = 18,
            mass = 3900, inertia = new Vec3d(12500, 13000, 3000),
            length = 6.6, width = 2.05, height = 2.75, clearance = 0.3,
            cgHeight = 0.95,
            front = new AxleSpec { z = 2.0, track = 1.71, hz = 1.35, damping = 0.33, antiRoll = 38000 },
            rear = new AxleSpec { z = -1.665, track = 1.71, hz = 1.65, damping = 0.33, antiRoll = 14000 },
            travel = 0.2,
            wheelRadius = 0.345, wheelInertia = 1.6,
            tyreMu = 0.89, slipX = 0.11, slipY = 0.15, relaxX = 0.28, relaxY = 0.45, loadSense = 0.09, rolling = 0.012,
            steerLock = 0.62, steerRate = 0.75, steerCentreRate = 1.1,
            torqueRpm = new double[] { 600, 1000, 1400, 2400, 3000, 3800, 4300, 4700 },
            torqueNm = new double[] { 180, 270, 360, 360, 340, 302, 230, 0 },
            idleRpm = 750, peakRpm = 3800, engineInertia = 0.35, engineDrag = 0.012,
            gears = new[] { 4.38, 2.86, 1.92, 1.37, 1.0, 0.82, 0.73 },
            reverseGear = 3.42, finalDrive = 3.92,
            drive = DrivenWheels.All, // so it can climb in snow and sand
            brakeFront = 4300, brakeRear = 2700, brakeHand = 3600,
            dragFront = 2.6, dragSide = 11, dragTop = 18, dragHeight = 0.45,
            leanLimit = 6.4,
        };
    }
}
