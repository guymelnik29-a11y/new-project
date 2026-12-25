using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// The stretcher: push it, roll it into the ambulance, take it out again, or watch it roll out by itself.
    /// The computer of whoever pushes it moves it. The host moves it the rest of the time.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(Rigidbody))]
    public class Stretcher : NetworkBehaviour, IUsable
    {
        const float Distance = 1.45f, LoadReach = 3.2f, LoseGripAt = 2.4f, OutBy = 1.4f;

        [Tooltip("Where a patient lies")]
        [SerializeField] Transform bed;

        readonly NetworkVariable<NetworkBehaviourReference> pusher = new();
        readonly NetworkVariable<NetworkBehaviourReference> carrier = new();
        Rigidbody body;
        Collider[] solid;
        Ambulance cameOutOf; // for the medic who took it out, until they stand behind it
        Player pushedBy;
        Ambulance loadedIn;

        public Transform Bed => bed;
        /// <summary>The ambulance it stands in, or null.</summary>
        public Ambulance LoadedIn => loadedIn;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            solid = GetComponentsInChildren<Collider>();
            body.centerOfMass = new Vector3(0, 0.25f, 0); // low, so it does not tip over at every kerb
        }

        static readonly List<Stretcher> all = new();

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            pusher.OnValueChanged += OnChanged;
            carrier.OnValueChanged += OnChanged;
            Refresh();
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
            pusher.OnValueChanged -= OnChanged;
            carrier.OnValueChanged -= OnChanged;
            if (pushedBy != null) pushedBy.Pushing = null;
        }

        void OnChanged(NetworkBehaviourReference before, NetworkBehaviourReference now) => Refresh();

        void Refresh()
        {
            Player before = pushedBy;
            pushedBy = pusher.Value.TryGet(out Player p) ? p : null;
            if (before != pushedBy)
            {
                if (before != null && before.Pushing == this) before.Pushing = null;
                if (pushedBy != null) pushedBy.Pushing = this;
                foreach (Collider c in solid)
                {
                    if (before != null) Physics.IgnoreCollision(c, before.Body, false);
                    if (pushedBy != null) Physics.IgnoreCollision(c, pushedBy.Body, true);
                }
            }

            Ambulance was = loadedIn;
            loadedIn = carrier.Value.TryGet(out Ambulance a) ? a : null;
            if (was != loadedIn)
            {
                // Inside, it moves with the ambulance and hits nothing, but can still be looked at and taken out.
                foreach (Collider c in solid) c.isTrigger = loadedIn != null;
                if (HasAuthority) body.isKinematic = loadedIn != null;
                if (loadedIn == null && HasAuthority) PlaceBehind(was);
                cameOutOf = loadedIn == null ? was : null;
            }
            if (cameOutOf != null && pushedBy != null)
            {
                if (pushedBy.IsOwner) pushedBy.StepTo(BehindDoors(cameOutOf, OutBy + Distance), cameOutOf.transform.eulerAngles.y);
                cameOutOf = null;
            }
        }

        public string ActionFor(Player player)
        {
            if (pushedBy != null || player.Pushing != null || player.Seat != null || (player.Held != null && player.Held.Heavy)) return null;
            if (loadedIn != null) return loadedIn.Doors.IsOpen ? "TAKE OUT THE STRETCHER" : null;
            return "PUSH THE STRETCHER";
        }

        public void Act(Player player) => GrabRpc(player);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void GrabRpc(NetworkBehaviourReference who, RpcParams from = default)
        {
            if (!who.TryGet(out Player p) || p.OwnerClientId != from.Receive.SenderClientId || ActionFor(p) == null) return;
            if ((p.transform.position - transform.position).sqrMagnitude > 5 * 5) return;
            if (loadedIn != null) TakeOut();
            pusher.Value = p;
            NetworkObject.ChangeOwnership(p.OwnerClientId);
        }

        /// <summary>E while pushing: into the ambulance if its open back is close, otherwise let go.</summary>
        internal void LetGoOrLoad() => LetGo(NearestOpenBack());

        void LetGo(Ambulance into)
        {
            if (Time.time < nextAsk) return; // the host has not answered yet
            nextAsk = Time.time + 0.5f;
            LetGoRpc(into, body.linearVelocity);
        }

        float nextAsk;

        /// <summary>The ambulance this could be rolled into right now, or null.</summary>
        public Ambulance NearestOpenBack()
        {
            foreach (Ambulance a in Ambulance.All)
            {
                if (a.Doors.IsOpen && (a.Doors.transform.position - transform.position).sqrMagnitude < LoadReach * LoadReach) return a;
            }
            return null;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void LetGoRpc(NetworkBehaviourReference into, Vector3 speed)
        {
            pusher.Value = default(NetworkBehaviourReference);
            NetworkObject.RemoveOwnership();
            if (into.TryGet(out Ambulance a) && a.Doors.IsOpen && FreePlaceIn(a)) Load(a);
            else nudge = Vector3.ClampMagnitude(speed, 6);
        }

        Vector3? nudge; // speed to go on with once the host moves it again

        static bool FreePlaceIn(Ambulance a)
        {
            foreach (Stretcher s in all) if (s.loadedIn == a) return false;
            return true;
        }

        void Load(Ambulance a)
        {
            if (!NetworkObject.TrySetParent(a.NetworkObject)) return;
            carrier.Value = a;
        }

        void TakeOut()
        {
            NetworkObject.TrySetParent((NetworkObject)null);
            carrier.Value = default(NetworkBehaviourReference); // Refresh does the rest, on every computer
        }

        static Vector3 BehindDoors(Ambulance a, float metres)
        {
            Vector3 spot = a.Doors.transform.position - a.transform.forward * metres;
            spot.y = a.transform.position.y + 0.05f;
            return spot;
        }

        void PlaceBehind(Ambulance a)
        {
            Vector3 spot = BehindDoors(a, OutBy);
            body.position = spot;
            transform.SetPositionAndRotation(spot, Quaternion.LookRotation(Vector3.ProjectOnPlane(a.transform.forward, Vector3.up)));
        }

        /// <summary>Host only. It rolls out of the open back while driving, with everything that is on it.</summary>
        public void RollOut()
        {
            if (!IsServer || loadedIn == null || !loadedIn.Doors.IsOpen) return;
            Ambulance a = loadedIn;
            Vector3 speed = a.transform.forward * (a.SpeedKmh / 3.6f * 0.75f - 1.5f);
            TakeOut();
            nudge = speed;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !HasAuthority || loadedIn != null) return;
            if (nudge.HasValue && !body.isKinematic) { body.linearVelocity = nudge.Value; nudge = null; }
            if (pushedBy == null)
            {
                cameOutOf = null;
                if (IsServer && !pusher.Value.Equals(default(NetworkBehaviourReference)) && !pusher.Value.TryGet(out Player _)) pusher.Value = default(NetworkBehaviourReference); // left the game
                return;
            }
            if (!pushedBy.IsOwner || body.isKinematic) return;

            // Follows the hands like something on wheels: it lags a little and walls stop it.
            Transform t = pushedBy.transform;
            Vector3 gap = t.position + t.forward * Distance - body.position;
            gap.y = 0;
            if (gap.magnitude > LoseGripAt) { LetGo(null); return; }
            Vector3 v = Vector3.ClampMagnitude(gap * 9, 6);
            v.y = Mathf.Min(body.linearVelocity.y, 0.5f);
            body.linearVelocity = v;
            float turn = Mathf.DeltaAngle(body.rotation.eulerAngles.y, t.eulerAngles.y);
            Vector3 w = body.angularVelocity;
            body.angularVelocity = new Vector3(w.x, Mathf.Clamp(turn * Mathf.Deg2Rad * 9, -5, 5), w.z);
        }

        void LateUpdate()
        {
            if (loadedIn == null && IsSpawned && carrier.Value.TryGet(out Ambulance _)) Refresh(); // joined late
            if (loadedIn == null) return;
            Transform p = loadedIn.StretcherPlace;
            transform.SetPositionAndRotation(p.position, p.rotation);
        }
    }
}
