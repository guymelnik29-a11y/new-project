using System;
using Unity.Netcode;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// What the host puts into the world when a shift starts, and where. Every networked thing is made here and not placed
    /// in a scene, so each computer can load and unload the areas of the big map around its own player.
    /// </summary>
    public class Level : MonoBehaviour
    {
        [Serializable]
        public struct Item { public NetworkObject prefab; public Transform at; }

        [Tooltip("BIBI, ZIGGY, PEACH, NOODLE")]
        [SerializeField] Transform[] playerStarts = new Transform[4];
        [SerializeField] Player playerPrefab;
        [Tooltip("The ambulance, the stretcher and the tools")]
        [SerializeField] Item[] items = Array.Empty<Item>();

        public static Level Current { get; private set; }
        void Awake() { Current = this; }

        public Transform PlayerStart(int character) => playerStarts[character % playerStarts.Length];

        /// <summary>Host only.</summary>
        public void SpawnItems()
        {
            foreach (Item i in items) Instantiate(i.prefab, i.at.position, i.at.rotation).Spawn();
        }

        /// <summary>Host only.</summary>
        public void SpawnPlayer(ulong client, int character)
        {
            Transform at = PlayerStart(character);
            Player p = Instantiate(playerPrefab, at.position, at.rotation);
            p.SetCharacter(character);
            p.NetworkObject.SpawnAsPlayerObject(client);
        }
    }
}
