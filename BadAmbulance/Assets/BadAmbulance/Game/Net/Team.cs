using System;
using Unity.Netcode;

namespace BadAmbulance
{
    /// <summary>Who is in the room, which medic each one is, and whether the shift has started. The host decides all of it.</summary>
    public class Team : NetworkBehaviour
    {
        public const int Size = 4;

        public struct Member : INetworkSerializeByMemcpy, IEquatable<Member>
        {
            public ulong client;
            public byte character;
            public bool Equals(Member o) => client == o.client && character == o.character;
        }

        public static Team Current { get; private set; }

        readonly NetworkList<Member> members = new();
        public NetworkList<Member> Members => members;
        readonly NetworkVariable<bool> started = new();
        public bool Started => started.Value;

        public override void OnNetworkSpawn()
        {
            Current = this;
            if (!IsServer) return;
            foreach (ulong c in NetworkManager.ConnectedClientsIds) Add(c);
            NetworkManager.OnClientConnectedCallback += Add;
            NetworkManager.OnClientDisconnectCallback += Remove;
        }

        public override void OnNetworkDespawn()
        {
            if (Current == this) Current = null;
            if (!IsServer) return;
            NetworkManager.OnClientConnectedCallback -= Add;
            NetworkManager.OnClientDisconnectCallback -= Remove;
        }

        void Add(ulong client)
        {
            if (IndexOf(client) >= 0) return;
            byte free = 0;
            while (free < Size - 1 && Taken(free)) free++;
            Members.Add(new Member { client = client, character = free });
            if (Started) Level.Current.SpawnPlayer(client, free);
        }

        void Remove(ulong client)
        {
            int i = IndexOf(client);
            if (i >= 0) Members.RemoveAt(i);
        }

        int IndexOf(ulong client)
        {
            for (int i = 0; i < Members.Count; i++) if (Members[i].client == client) return i;
            return -1;
        }

        bool Taken(int character)
        {
            for (int i = 0; i < Members.Count; i++) if (Members[i].character == character) return true;
            return false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void PickRpc(int character, RpcParams from = default)
        {
            ulong client = from.Receive.SenderClientId;
            int i = IndexOf(client);
            if (Started || i < 0 || character < 0 || character >= Size || Taken(character)) return;
            Members[i] = new Member { client = client, character = (byte)character };
        }

        /// <summary>Host only.</summary>
        public void StartShift()
        {
            if (!IsServer || Started) return;
            started.Value = true;
            Level.Current.SpawnItems();
            foreach (Member m in Members) Level.Current.SpawnPlayer(m.client, m.character);
        }
    }
}
