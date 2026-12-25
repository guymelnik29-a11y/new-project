using Unity.Netcode;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// Something to pick up with E, use with a click and throw with Q: a tool, a syringe, or a patient in someone's arms.
    /// The host decides who holds it and moves it when it lies or flies.
    /// </summary>
    [DefaultExecutionOrder(200)] // after every medic has moved
    [RequireComponent(typeof(Rigidbody))]
    public class Holdable : NetworkBehaviour, IUsable
    {
        [SerializeField] string title = "THING";
        [Tooltip("Needs both arms: the medic walks slowly and cannot throw it far.")]
        [SerializeField] bool heavy;
        [SerializeField] Vector3 inHandPosition, inHandAngles;
        [SerializeField] float throwSpeed = 9;

        readonly NetworkVariable<NetworkBehaviourReference> holder = new();
        Rigidbody body;
        Player held; // by whom, on this computer

        public string Title => title;
        public bool Heavy => heavy;
        public Player Holder => held;

        void Awake() { body = GetComponent<Rigidbody>(); }

        public override void OnNetworkSpawn()
        {
            holder.OnValueChanged += OnHolderChanged;
            SetHolder(holder.Value);
        }

        public override void OnNetworkDespawn()
        {
            holder.OnValueChanged -= OnHolderChanged;
            if (held != null && held.Held == this) held.Held = null;
        }

        void OnHolderChanged(NetworkBehaviourReference before, NetworkBehaviourReference now) => SetHolder(now);

        void SetHolder(NetworkBehaviourReference now)
        {
            if (held != null && held.Held == this) held.Held = null;
            held = now.TryGet(out Player p) ? p : null;
            if (held != null) held.Held = this;
            body.detectCollisions = held == null;
            if (IsServer) body.isKinematic = held != null;
        }

        public string ActionFor(Player player) => held == null && player.Held == null && player.Pushing == null ? "TAKE " + title : null;
        public void Act(Player player) => TakeRpc(player);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void TakeRpc(NetworkBehaviourReference who, RpcParams from = default)
        {
            if (held != null || !who.TryGet(out Player p) || p.OwnerClientId != from.Receive.SenderClientId) return;
            if (p.Held != null || p.Pushing != null || (p.transform.position - transform.position).sqrMagnitude > 4 * 4) return;
            holder.Value = p;
        }

        /// <summary>Called on the holder's computer.</summary>
        public void Throw(Vector3 direction) => ThrowRpc(direction);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void ThrowRpc(Vector3 direction, RpcParams from = default)
        {
            if (held == null || held.OwnerClientId != from.Receive.SenderClientId) return;
            Player p = held;
            Vector3 along = p.Vehicle != null ? p.Vehicle.Body.linearVelocity : Vector3.zero;
            Drop();
            body.linearVelocity = along + direction.normalized * (heavy ? 1.5f : throwSpeed) + Vector3.up * (heavy ? 0 : 1.5f);
            body.angularVelocity = heavy ? Vector3.zero : Random.insideUnitSphere * 8;
        }

        /// <summary>Host only.</summary>
        public void Drop() { if (IsServer) holder.Value = default(NetworkBehaviourReference); }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            if (held == null || !held.IsSpawned)
            {
                if (holder.Value.Equals(default)) return;
                if (holder.Value.TryGet(out Player _)) SetHolder(holder.Value); // joined late: the holder arrived after this
                else if (IsServer) Drop();                                      // the holder left the game
                return;
            }
            transform.SetPositionAndRotation(held.Hand.TransformPoint(inHandPosition), held.Hand.rotation * Quaternion.Euler(inHandAngles));
        }
    }
}
