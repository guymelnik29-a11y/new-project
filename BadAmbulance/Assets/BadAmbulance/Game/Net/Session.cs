using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>
    /// Opens a room, joins one with a code, and leaves. Rooms go through Unity's relay, so nobody has to open ports on a router.
    /// </summary>
    public class Session : MonoBehaviour
    {
        const ushort LocalPort = 7777;

        [SerializeField] NetworkManager network;
        [SerializeField] NetworkObject teamPrefab;

        ISession room;

        /// <summary>What friends type in to join. Empty in a local game.</summary>
        public string Code => room != null ? room.Code : "";
        public bool Connected => network.IsListening && (network.IsServer || network.IsConnectedClient);
        public bool IsHost => network.IsHost;

        /// <summary>We are no longer in a room, with a reason to show or null.</summary>
        public event Action<string> Left;

        void Awake()
        {
            network.NetworkConfig.EnableSceneManagement = false; // see Level
            network.NetworkConfig.ConnectionApproval = true;
            network.ConnectionApprovalCallback = Approve;
            network.OnServerStarted += SpawnTeam;
            network.OnClientStopped += Stopped;
        }

        void OnDestroy()
        {
            if (network == null) return;
            network.OnServerStarted -= SpawnTeam;
            network.OnClientStopped -= Stopped;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest ask, NetworkManager.ConnectionApprovalResponse answer)
        {
            answer.CreatePlayerObject = false; // Team does it when the shift starts
            answer.Approved = network.ConnectedClientsIds.Count < Team.Size;
            if (!answer.Approved) answer.Reason = "The room is full.";
        }

        void SpawnTeam() => Instantiate(teamPrefab).Spawn();

        void Stopped(bool wasHost)
        {
            string why = leaving ? null : string.IsNullOrEmpty(network.DisconnectReason) ? "The connection was lost." : network.DisconnectReason;
            room = null;
            Left?.Invoke(why);
        }

        bool leaving;

        /// <summary>Returns null when it worked, otherwise a message for the player.</summary>
        public Task<string> Host() => Try(async () =>
        {
            room = await MultiplayerService.Instance.CreateSessionAsync(new SessionOptions { MaxPlayers = Team.Size, IsPrivate = true }.WithRelayNetwork());
        });

        public Task<string> Join(string code) => Try(async () =>
        {
            room = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
        });

        async Task<string> Try(Func<Task> connect)
        {
            leaving = false;
            try
            {
                if (string.IsNullOrEmpty(Application.cloudProjectId)) return "Online play is not set up yet: link the project to Unity Cloud first.";
                if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                await connect();
                return null;
            }
            catch (SessionException e)
            {
                Debug.LogException(e);
                return e.Error == SessionError.SessionNotFound ? "No room with that code." : "Could not connect. Check the internet and try again.";
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Could not connect. Check the internet and try again.";
            }
        }

        /// <summary>For testing on one computer, without the internet: the first copy of the game hosts, the others join it.</summary>
        public string PlayLocal()
        {
            leaving = false;
            var transport = network.GetComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", LocalPort, "127.0.0.1");
            if (network.StartHost()) return null;
            transport.SetConnectionData("127.0.0.1", LocalPort);
            return network.StartClient() ? null : "Could not start a local game.";
        }

        public async void Leave()
        {
            leaving = true;
            ISession r = room;
            room = null;
            try { if (r != null) await r.LeaveAsync(); }
            catch (Exception e) { Debug.LogException(e); }
            if (network != null && network.IsListening) network.Shutdown();
        }
    }
}
