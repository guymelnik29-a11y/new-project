// Checks the C# driving code. Run from this folder:
//   node traces.mjs > traces.json && dotnet run
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using BadAmbulance.Driving;

class FuncGround : IGround
{
    readonly Func<double, double, GroundHit> at;
    public FuncGround(Func<double, double, GroundHit> at) { this.at = at; }
    public GroundHit Under(int wheel, Vec3d p) => at(p.x, p.z);
}

/// <summary>What Unity gives us: one ray per wheel per physics frame, treated as a flat plane until the next frame.</summary>
class PlanePerFrame : IGround
{
    readonly IGround real;
    readonly GroundHit[] hit = new GroundHit[4];
    readonly Vec3d[] at = new Vec3d[4];
    readonly bool[] fresh = new bool[4];
    public PlanePerFrame(IGround real) { this.real = real; }
    public void NewFrame() { Array.Clear(fresh, 0, 4); }
    public GroundHit Under(int i, Vec3d p)
    {
        if (!fresh[i]) { hit[i] = real.Under(i, p); at[i] = p; fresh[i] = true; }
        GroundHit g = hit[i];
        g.height -= (g.normal.x * (p.x - at[i].x) + g.normal.z * (p.z - at[i].z)) / g.normal.y;
        return g;
    }
}

static class Program
{
    static int failed;

    static void Check(string name, double value, double lo, double hi, string unit)
    {
        bool ok = value >= lo && value <= hi;
        if (!ok) failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: {value:G4} {unit} (allowed {lo} to {hi})");
    }

    static GroundHit Flat(Surface s) => new GroundHit { normal = Vec3d.Up, surface = s };

    static IGround Ground(string name)
    {
        switch (name)
        {
            case "asphalt": return new FuncGround((x, z) => Flat(Surface.Asphalt));
            case "wet": return new FuncGround((x, z) => Flat(Surface.Wet));
            case "snow": return new FuncGround((x, z) => Flat(Surface.Snow));
            case "split": return new FuncGround((x, z) => Flat(x > 0 ? Surface.Ice : Surface.Asphalt));
            case "hill": return new FuncGround((x, z) => new GroundHit { height = z * Math.Tan(0.2), normal = new Vec3d(0, Math.Cos(0.2), -Math.Sin(0.2)) });
            case "bumps":
                return new FuncGround((x, z) =>
                {
                    double k = 2 * Math.PI / 12, d = 0.06 * k * Math.Cos(k * z), l = Math.Sqrt(1 + d * d);
                    return new GroundHit { height = 0.06 * Math.Sin(k * z), normal = new Vec3d(0, 1 / l, -d / l) };
                });
            default: throw new ArgumentException(name);
        }
    }

    static double[] Numbers(JsonElement e) => e.EnumerateArray().Select(v => v.GetDouble()).ToArray();

    static VehicleSim Start(JsonElement c, IGround ground)
    {
        var sim = new VehicleSim(VehicleSpec.Ambulance(), ground);
        double[] wind = Numbers(c.GetProperty("wind"));
        sim.wind = new Vec3d(wind[0], wind[1], wind[2]);
        if (c.GetProperty("from").ValueKind == JsonValueKind.Array)
        {
            double[] from = Numbers(c.GetProperty("from"));
            sim.SetRolling(from[0], (int)from[1]);
        }
        return sim;
    }

    static DriveInput Input(JsonElement p) => new DriveInput
    {
        steer = p.GetProperty("steer").GetDouble(), throttle = p.GetProperty("throttle").GetDouble(),
        brake = p.GetProperty("brake").GetDouble(), handbrake = p.GetProperty("handbrake").GetBoolean(),
    };

    /// <summary>The way Unity will run it: a few short steps per physics frame, then Unity moves the body with the final speeds.</summary>
    static void UnityFrame(VehicleSim sim, PlanePerFrame ground, int steps)
    {
        RigidState b = sim.body;
        Vec3d p = b.position;
        double x = b.qx, y = b.qy, z = b.qz, w = b.qw;
        ground.NewFrame();
        for (int i = 0; i < steps; i++) sim.Step(VehicleSim.StepTime);
        Vec3d spin = b.ToWorld(b.spin);
        b.position = p;
        b.SetRotation(x, y, z, w);
        b.spin = b.ToLocal(spin);
        b.Move(steps * VehicleSim.StepTime);
        b.spin = b.ToLocal(spin);
    }

    static int Main()
    {
        JsonElement root = JsonDocument.Parse(File.ReadAllText("traces.json")).RootElement;
        int every = root.GetProperty("every").GetInt32();
        foreach (JsonElement c in root.GetProperty("cases").EnumerateArray())
        {
            string name = c.GetProperty("name").GetString();
            double[][] want = c.GetProperty("samples").EnumerateArray().Select(Numbers).ToArray();

            VehicleSim sim = Start(c, Ground(c.GetProperty("ground").GetString()));
            double worst = 0;
            int n = 0, gears = 0;
            foreach (JsonElement p in c.GetProperty("parts").EnumerateArray())
            {
                sim.input = Input(p);
                for (int i = p.GetProperty("steps").GetInt32(); i > 0; i--)
                {
                    sim.Step(VehicleSim.StepTime);
                    if (++n % every != 0) continue;
                    double[] s = want[n / every - 1];
                    RigidState b = sim.body;
                    worst = Math.Max(worst, (b.position - new Vec3d(s[0], s[1], s[2])).Length);
                    worst = Math.Max(worst, (b.velocity - new Vec3d(s[7], s[8], s[9])).Length);
                    worst = Math.Max(worst, (b.spin - new Vec3d(s[10], s[11], s[12])).Length);
                    worst = Math.Max(worst, Math.Abs(b.qx - s[3]) + Math.Abs(b.qy - s[4]) + Math.Abs(b.qz - s[5]) + Math.Abs(b.qw - s[6]));
                    if (sim.Gear != (int)s[13]) gears++;
                }
            }
            Check($"same as the original, {name}", worst + gears, 0, 1e-6, "m");

            // The same drive the way Unity runs it, at 60 physics frames a second.
            var planes = new PlanePerFrame(Ground(c.GetProperty("ground").GetString()));
            sim = Start(c, planes);
            foreach (JsonElement p in c.GetProperty("parts").EnumerateArray())
            {
                sim.input = Input(p);
                for (int i = p.GetProperty("steps").GetInt32() / 8; i > 0; i--) UnityFrame(sim, planes, 8);
            }
            double[] end = want[want.Length - 1];
            var target = new Vec3d(end[0], end[1], end[2]);
            double far = want.Max(s => new Vec3d(s[0] - want[0][0], s[1] - want[0][1], s[2] - want[0][2]).Length);
            Check($"  in Unity's 60 Hz loop, end point off by", (sim.body.position - target).Length / Math.Max(far, 1) * 100, 0, 3, $"% of {far:F0} m");
        }

        var q = new[] { 0.1, 0.2, 0.3, 0.9273618495495703 };
        var a = new RigidState(1, new Vec3d(1, 1, 1));
        a.SetRotation(q[0], q[1], q[2], q[3]);
        double mx = q[0], my = q[1], mz = q[2], mw = q[3];
        UnityAxes.MirrorRotation(ref mx, ref my, ref mz, ref mw);
        // Rotate a mirrored vector with the mirrored rotation: it must be the mirror of the rotated vector.
        Vec3d v = new Vec3d(1, 2, 3), qv = new Vec3d(mx, my, mz), m = UnityAxes.Mirror(v);
        Vec3d turned = m + Vec3d.Cross(qv, Vec3d.Cross(qv, m) + m * mw) * 2;
        Check("mirroring a rotation for Unity", (turned - UnityAxes.Mirror(a.ToWorld(v))).Length, 0, 1e-12, "");
        Vec3d w = new Vec3d(0.4, -0.7, 0.2);
        Check("mirroring a spin for Unity", (Vec3d.Cross(UnityAxes.MirrorSpin(w), m) - UnityAxes.Mirror(Vec3d.Cross(w, v))).Length, 0, 1e-12, "");

        var speed = new VehicleSim(VehicleSpec.Ambulance(), Ground("asphalt")) { input = new DriveInput { throttle = 1, steer = 0.2 } };
        for (int i = 0; i < 48000; i++) speed.Step(VehicleSim.StepTime);
        long memory = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 48000; i++) speed.Step(VehicleSim.StepTime);
        Check("time per 60 fps frame", clock.Elapsed.TotalMilliseconds / 6000, 0, 0.5, "ms");
        Check("memory garbage per frame", (GC.GetAllocatedBytesForCurrentThread() - memory) / 6000.0, 0, 0.1, "bytes");

        Console.WriteLine(failed == 0 ? "all passed" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
