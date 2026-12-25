using System;
using System.Collections.Generic;
using BadAmbulance.Driving;
using Unity.Netcode;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// The ambulance in the world. The computer of whoever drives works out the driving, and the host does it when
    /// nobody sits behind the wheel. Everyone else sees the result.
    /// Unity handles collisions; <see cref="VehicleSim"/> handles springs, tyres, engine and brakes.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Ambulance : NetworkBehaviour
    {
        const float BumpEvery = 0.4f; // seconds
        const float BumpAt = 1.9f;    // times the wheel's normal load
        const float CrashAt = 1.0f;   // m/s of sudden speed change

        [Tooltip("Front left, front right, rear left, rear right")]
        [SerializeField] Transform[] wheels = new Transform[4];
        [SerializeField] Seat[] seats = Array.Empty<Seat>();
        [SerializeField] RearDoors doors;
        [SerializeField] Transform stretcherPlace;

        Rigidbody body;
        VehicleSim sim;
        HeldGround ground;
        float lastBump, rolled;
        Vector3 lastPosition;
        bool takingOver;

        readonly NetworkVariable<float> steerAngle = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public static IReadOnlyList<Ambulance> All => all;
        static readonly List<Ambulance> all = new();

        public Seat[] Seats => seats;
        public RearDoors Doors => doors;
        public Transform StretcherPlace => stretcherPlace;
        public Rigidbody Body => body;
        public VehicleSim Sim => sim;

        /// <summary>km/h, forwards positive. Correct on every computer.</summary>
        public float SpeedKmh { get; private set; }

        /// <summary>
        /// Only on the host. A wheel hit something: how hard (1 = the weight on the wheel doubled) and how fast we were.
        /// The rules decide from this whether a door flies open or something else breaks.
        /// </summary>
        public event Action<float, float> Bumped;

        /// <summary>Only on the host. A collision, with the sudden speed change in m/s.</summary>
        public event Action<float> Crashed;

        void Awake()
        {
            VehicleSpec spec = VehicleSpec.Ambulance();
            ground = new HeldGround(new RayGround(this));
            sim = new VehicleSim(spec, ground);

            body = GetComponent<Rigidbody>();
            body.mass = (float)spec.mass;
            body.automaticCenterOfMass = false;
            body.centerOfMass = new Vector3(0, (float)spec.cgHeight, 0);
            body.automaticInertiaTensor = false;
            body.inertiaTensor = new Vector3((float)spec.inertia.x, (float)spec.inertia.y, (float)spec.inertia.z);
            body.inertiaTensorRotation = Quaternion.identity;
            body.useGravity = false; // the simulation adds it
            body.linearDamping = body.angularDamping = 0;
            body.maxAngularVelocity = 20;
            body.sleepThreshold = 0;
            for (int i = 0; i < seats.Length; i++) seats[i].Bind(this, i);
        }

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            lastPosition = transform.position;
        }

        public override void OnNetworkDespawn() { all.Remove(this); }

        public override void OnGainedOwnership() { takingOver = true; }

        /// <summary>Another computer was driving until now. Go on at the speed the vehicle already had.</summary>
        void TakeOver()
        {
            takingOver = false;
            body.linearVelocity = transform.forward * (SpeedKmh / 3.6f);
            sim.ResetDrive();
            ReadBody();
            if (Mathf.Abs(SpeedKmh) > 5) sim.SetRolling(SpeedKmh, SpeedKmh > 0 ? GearFor(SpeedKmh) : 1);
        }

        static int GearFor(float kmh) => kmh < 15 ? 1 : kmh < 30 ? 2 : kmh < 45 ? 3 : kmh < 60 ? 4 : 5;

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            Player me = Player.Local;
            bool driving = me != null && me.Vehicle == this && me.Seat.IsDriver;
            Vector2 move = driving ? Controls.Move : Vector2.zero;
            sim.input = new DriveInput
            {
                steer = move.x,
                throttle = Mathf.Max(0, move.y),
                brake = Mathf.Max(0, -move.y),
                handbrake = driving && Controls.Handbrake,
            };
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || body.isKinematic) return;
            if (takingOver) TakeOver();
            ReadBody();
            ground.NewFrame();
            int steps = Mathf.Max(1, Mathf.RoundToInt(Time.fixedDeltaTime / (float)VehicleSim.StepTime));
            for (int i = 0; i < steps; i++) sim.Step(VehicleSim.StepTime);

            RigidState s = sim.body;
            if (!s.velocity.IsFinite || !s.spin.IsFinite) { sim.ResetDrive(); return; }
            body.linearVelocity = ToUnity(UnityAxes.Mirror(s.velocity));
            body.angularVelocity = ToUnity(UnityAxes.MirrorSpin(s.ToWorld(s.spin)));

            float steer = (float)sim.SteerAngle;
            if (Mathf.Abs(steer - steerAngle.Value) > 0.01f) steerAngle.Value = steer;
            LookForBump();
        }

        void ReadBody()
        {
            RigidState s = sim.body;
            s.position = UnityAxes.Mirror(FromUnity(body.worldCenterOfMass));
            s.velocity = UnityAxes.Mirror(FromUnity(body.linearVelocity));
            Quaternion q = body.rotation;
            double x = q.x, y = q.y, z = q.z, w = q.w;
            UnityAxes.MirrorRotation(ref x, ref y, ref z, ref w);
            s.SetRotation(x, y, z, w);
            s.spin = s.ToLocal(UnityAxes.MirrorSpin(FromUnity(body.angularVelocity)));
        }

        void LookForBump()
        {
            if (Time.fixedTime - lastBump < BumpEvery) return;
            double most = 0;
            foreach (Wheel w in sim.wheels) most = Math.Max(most, w.load / (w.mass * VehicleSim.Gravity));
            if (most < BumpAt || Math.Abs(sim.SpeedKmh) < 5) return;
            lastBump = Time.fixedTime;
            BumpRpc((float)most - 1, (float)Math.Abs(sim.SpeedKmh));
        }

        void OnCollisionEnter(Collision hit)
        {
            if (!IsSpawned || !IsOwner) return;
            float change = hit.impulse.magnitude / body.mass;
            if (change > CrashAt) CrashRpc(change);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void BumpRpc(float strength, float kmh) => Bumped?.Invoke(strength, kmh);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void CrashRpc(float change) => Crashed?.Invoke(change);

        void LateUpdate()
        {
            float forward = Vector3.Dot(transform.position - lastPosition, transform.forward);
            lastPosition = transform.position;
            if (IsOwner) SpeedKmh = (float)sim.SpeedKmh;
            else if (Time.deltaTime > 0) SpeedKmh = Mathf.Lerp(SpeedKmh, forward / Time.deltaTime * 3.6f, 1 - Mathf.Exp(-10 * Time.deltaTime));
            rolled += forward / (float)sim.spec.wheelRadius;

            for (int i = 0; i < 4; i++)
            {
                if (wheels[i] == null) continue;
                Wheel w = sim.wheels[i];
                float radius = (float)sim.spec.wheelRadius;
                float lift = IsOwner ? (float)(w.travel - w.sag) : 0;
                float steer = !w.front ? 0 : IsOwner ? (float)w.steer : steerAngle.Value;
                float spin = IsOwner ? (float)w.angle : rolled;
                wheels[i].localPosition = new Vector3(-(float)w.x, radius + lift, (float)w.z);
                wheels[i].localRotation = Quaternion.Euler(0, -steer * Mathf.Rad2Deg, 0) * Quaternion.Euler(spin * Mathf.Rad2Deg % 360, 0, 0);
            }
        }

        static Vec3d FromUnity(Vector3 v) => new(v.x, v.y, v.z);
        static Vector3 ToUnity(Vec3d v) => new((float)v.x, (float)v.y, (float)v.z);

        /// <summary>The ground of the Unity scene. Things that can move do not count as ground.</summary>
        class RayGround : IGround
        {
            const float Above = 0.4f, Length = 3;
            readonly Ambulance owner;
            readonly RaycastHit[] hits = new RaycastHit[16];

            public RayGround(Ambulance owner) { this.owner = owner; }

            public GroundHit Under(int wheel, Vec3d point)
            {
                Vector3 from = ToUnity(UnityAxes.Mirror(point)) + Vector3.up * Above;
                int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, Length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                int best = -1;
                for (int i = 0; i < n; i++)
                {
                    Collider c = hits[i].collider;
                    if (c.attachedRigidbody != null || c is CharacterController || c.transform.IsChildOf(owner.transform)) continue;
                    if (best < 0 || hits[i].distance < hits[best].distance) best = i;
                }
                if (best < 0 || hits[best].normal.y < 0.2f) return GroundHit.Nothing;
                hits[best].collider.TryGetComponent(out GroundSurface made);
                return new GroundHit
                {
                    height = hits[best].point.y,
                    normal = UnityAxes.Mirror(FromUnity(hits[best].normal)).Normalized,
                    surface = made != null ? made.surface : Surface.Asphalt,
                };
            }
        }
    }
}
