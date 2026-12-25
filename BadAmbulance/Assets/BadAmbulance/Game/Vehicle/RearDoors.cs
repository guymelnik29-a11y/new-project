using Unity.Netcode;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>The two back doors. The host owns whether they are open; the swinging is only for show.</summary>
    public class RearDoors : NetworkBehaviour, IUsable
    {
        [SerializeField] Transform left, right;
        [Tooltip("Closes the back off while the doors are shut")]
        [SerializeField] Collider shut;
        [SerializeField] float openAngle = 115;

        readonly NetworkVariable<bool> open = new();
        float angle, speed, lastForward;

        public bool IsOpen => open.Value;

        /// <summary>Host only.</summary>
        public void SetOpen(bool value) { if (IsServer) open.Value = value; }

        public string ActionFor(Player player) => open.Value ? "CLOSE THE DOORS" : "OPEN THE DOORS";
        public void Act(Player player) => ToggleRpc();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void ToggleRpc() => open.Value = !open.Value;

        public override void OnNetworkSpawn() { angle = open.Value ? openAngle : 0; }

        void Update()
        {
            // A loose spring, so the doors slam and wobble. Braking throws open doors shut a little, and gas opens them.
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0) return;
            Rigidbody body = GetComponentInParent<Rigidbody>();
            float forward = body != null ? Vector3.Dot(body.linearVelocity, transform.forward) : 0;
            float push = open.Value ? Mathf.Clamp((forward - lastForward) / dt, -15, 15) * 25 : 0;
            lastForward = forward;
            float target = open.Value ? openAngle : 0;
            if (shut != null && shut.enabled == open.Value) shut.enabled = !open.Value;
            speed += ((target - angle) * 60 - speed * 7 + push) * dt;
            angle += speed * dt;
            if (angle < 0) { angle = 0; speed = Mathf.Abs(speed) * (open.Value ? 0.3f : 0.15f); }
            if (angle > openAngle + 20) { angle = openAngle + 20; speed = -speed * 0.3f; }
            if (left != null) left.localRotation = Quaternion.Euler(0, angle, 0);
            if (right != null) right.localRotation = Quaternion.Euler(0, -angle, 0);
        }
    }
}
