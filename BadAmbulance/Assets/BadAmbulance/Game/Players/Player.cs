using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// One of the four medics. Every player moves their own medic, so walking feels instant on a slow connection.
    /// Sitting down goes through the host, so two players can never take the same seat.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the ambulance, before the things in our hands
    [RequireComponent(typeof(CharacterController))]
    public class Player : NetworkBehaviour
    {
        public static readonly string[] Names = { "BIBI", "ZIGGY", "PEACH", "NOODLE" };
        public static readonly Color[] Colours =
        {
            new Color32(0xe4, 0x57, 0x2e, 255), new Color32(0x2f, 0x7f, 0xd1, 255),
            new Color32(0x3f, 0xa6, 0x6b, 255), new Color32(0xf2, 0xb1, 0x34, 255),
        };

        /// <summary>The medic on this computer, or null.</summary>
        public static Player Local { get; private set; }
        public static IReadOnlyList<Player> All => all;
        static readonly List<Player> all = new();

        /// <summary>Which seat a medic sits in.</summary>
        public struct Place : INetworkSerializeByMemcpy, IEquatable<Place>
        {
            public ulong vehicle; // 0 = on foot
            public int seat;
            public bool Equals(Place o) => vehicle == o.vehicle && seat == o.seat;
        }

        [SerializeField] Transform head;  // the camera sits here
        [SerializeField] Transform hand;  // things in the hand sit here
        [SerializeField] GameObject[] hiddenFromSelf = new GameObject[0];
        [SerializeField] CharacterLook look;
        [Header("Metres per second")]
        [SerializeField] float walkSpeed = 3.4f;
        [SerializeField] float runSpeed = 5.4f;
        [SerializeField] float reach = 2.6f;
        [Header("Eye height in metres")]
        [SerializeField] float standingEyes = 1.5f;
        [SerializeField] float sittingEyes = 1.1f;

        readonly NetworkVariable<byte> character = new();
        readonly NetworkVariable<Place> place = new();
        readonly NetworkVariable<float> pitch = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        CharacterController controller;
        NetworkTransform net;
        Vector3 fall;
        float lookYaw, lookPitch; // in a seat the yaw is relative to the seat
        readonly RaycastHit[] hits = new RaycastHit[24];

        public int Character => character.Value;
        public string Name => Names[Character];
        public Transform Head => head;
        public Transform Hand => hand;
        public CharacterController Body => controller;
        public Ambulance Vehicle { get; private set; }
        public Seat Seat { get; private set; }
        /// <summary>What this medic holds, or null.</summary>
        public Holdable Held { get; internal set; }
        /// <summary>The stretcher this medic pushes, or null.</summary>
        public Stretcher Pushing { get; internal set; }
        /// <summary>What E would work on now. Only on this medic's own computer.</summary>
        public IUsable Target { get; private set; }
        /// <summary>A click asks for this, with what the medic aims at. The rules hook in here on the host.</summary>
        public static event Action<Player, Holdable, NetworkObject> UsedOnHost;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            net = GetComponent<NetworkTransform>();
        }

        /// <summary>Host only, before spawning.</summary>
        public void SetCharacter(int index) { character.Value = (byte)index; }

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            controller.enabled = IsOwner;
            if (IsOwner)
            {
                Local = this;
                lookYaw = transform.eulerAngles.y;
                foreach (GameObject g in hiddenFromSelf) g.SetActive(false);
            }
            place.OnValueChanged += OnPlaceChanged;
            if (look != null) look.Show(Character);
            SetPlace(place.Value);
        }

        public override void OnNetworkDespawn()
        {
            place.OnValueChanged -= OnPlaceChanged;
            all.Remove(this);
            if (Local == this) Local = null;
        }

        // ---- Seats ----

        internal void AskToSit(Seat seat) => SitRpc(seat.Vehicle, seat.Index);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SitRpc(NetworkBehaviourReference vehicle, int index)
        {
            if (Seat != null || Pushing != null || !vehicle.TryGet(out Ambulance a) || index < 0 || index >= a.Seats.Length) return;
            Seat seat = a.Seats[index];
            if (seat.Occupant != null || (seat.transform.position - transform.position).sqrMagnitude > 5 * 5) return;
            if (!NetworkObject.TrySetParent(a.NetworkObject)) return;
            place.Value = new Place { vehicle = a.NetworkObjectId, seat = index };
            if (seat.IsDriver) a.NetworkObject.ChangeOwnership(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void StandUpRpc()
        {
            if (Seat == null) return;
            if (Seat.IsDriver) Vehicle.NetworkObject.RemoveOwnership();
            NetworkObject.TrySetParent((NetworkObject)null);
            place.Value = default;
        }

        void OnPlaceChanged(Place before, Place now) => SetPlace(now);

        void SetPlace(Place p)
        {
            Seat left = Seat;
            Seat = null;
            Vehicle = null;
            if (p.vehicle != 0 && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(p.vehicle, out NetworkObject o) && o.TryGetComponent(out Ambulance a))
            {
                Vehicle = a;
                Seat = a.Seats[p.seat];
            }
            if (look != null) look.Sit(Seat != null);
            head.localPosition = new Vector3(0, Seat != null ? sittingEyes : standingEyes, 0);
            if (!IsOwner) return;
            fall = Vector3.zero;
            if (Seat != null)
            {
                controller.enabled = false;
                lookYaw = 0;
            }
            else if (left != null)
            {
                leaving = left;
                lookYaw = head.eulerAngles.y;
            }
        }

        Seat leaving;

        /// <summary>Steps out once the host has taken us off the vehicle, so the place is in world space again.</summary>
        void FinishLeaving()
        {
            if (transform.parent != null) return;
            Vector3 spot = leaving.transform.position + Vector3.up * 2.5f; // nothing free: climb out on top
            foreach (Transform e in leaving.Exits)
            {
                if (Blocked(e.position)) continue;
                spot = e.position;
                break;
            }
            leaving = null;
            net.Teleport(spot, Quaternion.Euler(0, lookYaw, 0), transform.localScale);
            controller.enabled = true;
        }

        /// <summary>Stand somewhere else at once, unless something is in the way. Only on this medic's own computer.</summary>
        internal void StepTo(Vector3 feet, float yaw)
        {
            if (Blocked(feet)) return;
            controller.enabled = false;
            lookYaw = yaw;
            net.Teleport(feet, Quaternion.Euler(0, yaw, 0), transform.localScale);
            controller.enabled = true;
        }

        bool Blocked(Vector3 feet)
        {
            float r = controller.radius;
            return Physics.CheckCapsule(feet + Vector3.up * (r + 0.1f), feet + Vector3.up * (controller.height - r), r * 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        // ---- Every frame ----

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            if (leaving != null) { FinishLeaving(); return; }
            LookAround();
            if (Seat == null && controller.enabled) Walk();
            FindTarget();
            Hands();
        }

        void LookAround()
        {
            Vector2 d = Controls.Look;
            lookYaw += d.x;
            lookPitch = Mathf.Clamp(lookPitch - d.y, -80, 80);
            if (Seat != null) lookYaw = Mathf.Clamp(Mathf.DeltaAngle(0, lookYaw), -130, 130);
            else transform.rotation = Quaternion.Euler(0, lookYaw, 0);
            if (Mathf.Abs(pitch.Value - lookPitch) > 1) pitch.Value = lookPitch;
        }

        void Walk()
        {
            Vector2 m = Controls.Move;
            float speed = Pushing != null ? walkSpeed * 0.85f : Held != null && Held.Heavy ? walkSpeed * 0.6f : Controls.Run ? runSpeed : walkSpeed;
            Vector3 v = transform.rotation * new Vector3(m.x, 0, m.y) * speed;
            fall.y = controller.isGrounded ? -2 : fall.y + Physics.gravity.y * Time.deltaTime;
            controller.Move((v + fall) * Time.deltaTime);
            if (transform.position.y < -30) net.Teleport(Level.Current.PlayerStart(Character).position, transform.rotation, transform.localScale); // fell out of the world
        }

        void FindTarget()
        {
            Target = null;
            if (!Controls.Enabled) return;
            Transform eye = head;
            int n = Physics.SphereCastNonAlloc(eye.position, 0.12f, eye.forward, hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c.transform.IsChildOf(transform) || hits[i].distance >= nearest) continue;
                var usable = c.GetComponentInParent<IUsable>();
                if (usable == null && c.isTrigger) continue;
                if (usable is Holdable h && h == Held) continue;
                nearest = hits[i].distance; // a wall in front hides what is behind it
                Target = usable != null && usable.ActionFor(this) != null ? usable : null;
            }
        }

        void Hands()
        {
            if (Controls.ActPressed)
            {
                if (Pushing != null) Pushing.LetGoOrLoad();
                else if (Target != null && !(Seat != null && Seat.IsDriver)) Target.Act(this);
                else if (Seat != null) StandUpRpc();
            }
            if (Held == null) return;
            if (Controls.ThrowPressed) Held.Throw(head.forward);
            else if (Controls.UsePressed) UseRpc(Aimed());
        }

        NetworkObjectReference Aimed()
        {
            if (Physics.SphereCast(head.position, 0.12f, head.forward, out RaycastHit hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var o = hit.collider.GetComponentInParent<NetworkObject>();
                if (o != null && o != NetworkObject) return o;
            }
            return NetworkObject; // nothing in reach: used on oneself
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void UseRpc(NetworkObjectReference on)
        {
            if (Held != null && on.TryGet(out NetworkObject target)) UsedOnHost?.Invoke(this, Held, target);
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            if (Seat == null && place.Value.vehicle != 0) SetPlace(place.Value); // joined late: the ambulance arrived after us
            if (Seat != null) // everyone puts a sitting medic exactly on the seat, so nobody lags behind the ambulance
            {
                transform.SetPositionAndRotation(Seat.transform.position, Seat.transform.rotation);
                head.localRotation = Quaternion.Euler(IsOwner ? lookPitch : pitch.Value, IsOwner ? lookYaw : 0, 0);
            }
            else head.localRotation = Quaternion.Euler(IsOwner ? lookPitch : pitch.Value, 0, 0);
            if (IsOwner && Camera.main != null) Camera.main.transform.SetPositionAndRotation(head.position, head.rotation);
        }
    }
}
