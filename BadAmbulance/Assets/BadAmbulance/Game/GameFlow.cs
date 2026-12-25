using System.Collections.Generic;
using System.Threading.Tasks;
using BadAmbulance.UI;
using UnityEngine;

namespace BadAmbulance
{
    /// <summary>Connects the screens to the room and to the medic on this computer: menu, lobby, game.</summary>
    public class GameFlow : MonoBehaviour
    {
        enum Screen { Menu, Lobby, Game }

        [SerializeField] GameUi ui;
        [SerializeField] Session session;

        readonly List<LobbyPlayer> lobby = new();
        readonly List<(string, Vector2, Color)> tags = new();
        static readonly KeyHint[] SeatHint = { new() { key = "E", action = "GET OUT" } };
        static readonly KeyHint[] HoldHint = { new() { key = "CLICK", action = "USE" }, new() { key = "Q", action = "THROW" } };
        static readonly KeyHint[] PushHint = { new() { key = "E", action = "LET GO" } };
        static readonly KeyHint[] LoadHint = { new() { key = "E", action = "ROLL IT IN" } };
        static readonly KeyHint[] ActHint = { new() { key = "E", action = "" } };

        Screen screen;
        bool paused, busy;

        void Awake()
        {
            // As many frames as the monitor shows, never locked to 30. Physics always runs 60 times a second.
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Time.fixedDeltaTime = 1f / 60;
        }

        void Start()
        {
            ui.HostPressed += () => Connect(session.Host(), "OPENING A ROOM...");
            ui.JoinPressed += code => Connect(session.Join(code), "JOINING...");
            ui.PlayLocalPressed += () => Connect(Task.FromResult(session.PlayLocal()), "STARTING...");
            ui.CharacterPicked += c => { if (Team.Current != null) Team.Current.PickRpc(c); };
            ui.StartPressed += () => { if (Team.Current != null) Team.Current.StartShift(); };
            ui.LeavePressed += session.Leave;
            ui.QuitPressed += Application.Quit;
            session.Left += why => { Go(Screen.Menu); ui.SetBusy(null); ui.SetError(why); };
            Go(Screen.Menu);
        }

        async void Connect(Task<string> attempt, string message)
        {
            if (busy) return;
            busy = true;
            ui.SetError(null);
            ui.SetBusy(message);
            string error = await attempt;
            busy = false;
            if (ui == null) return; // the game was closed meanwhile
            ui.SetBusy(null);
            ui.SetError(error);
        }

        void Go(Screen next)
        {
            screen = next;
            paused = false;
            Controls.SetEnabled(next == Screen.Game);
            if (next == Screen.Menu) ui.ShowMenu();
            else if (next == Screen.Game) ui.ShowGame();
        }

        void Update()
        {
            Team team = Team.Current;
            if (team == null || !session.Connected) return;
            if (screen != Screen.Game && team.Started && Player.Local != null) Go(Screen.Game);
            else if (screen == Screen.Menu) Go(Screen.Lobby);

            if (screen == Screen.Game && Controls.MenuPressed)
            {
                paused = !paused;
                Controls.SetEnabled(!paused);
                if (!paused) ui.ShowGame();
            }
            if (screen == Screen.Lobby || paused) ShowRoom(team);
            else if (screen == Screen.Game) ShowGame();
        }

        /// <summary>The lobby, or the pause screen: same room code, same list, same way out.</summary>
        void ShowRoom(Team team)
        {
            lobby.Clear();
            ulong me = team.NetworkManager.LocalClientId;
            for (int i = 0; i < team.Members.Count; i++)
            {
                Team.Member m = team.Members[i];
                lobby.Add(new LobbyPlayer { name = Player.Names[m.character], character = m.character, host = m.client == 0, me = m.client == me });
            }
            if (paused) ui.ShowPause(session.Code, lobby);
            else ui.ShowLobby(session.Code, lobby, session.IsHost && !team.Started);
        }

        void ShowGame()
        {
            Player me = Player.Local;
            if (me == null) return;
            Ambulance a = me.Vehicle;
            ui.SetSpeed(a != null && me.Seat.IsDriver ? Mathf.Abs(a.SpeedKmh) : null);
            string action = me.Target?.ActionFor(me);
            ui.SetCrosshair(me.Seat == null || !me.Seat.IsDriver, action != null);

            if (me.Pushing != null)
            {
                bool load = me.Pushing.NearestOpenBack() != null;
                ui.SetPrompt("STRETCHER", PromptKind.Normal, load ? LoadHint : PushHint);
            }
            else if (action != null && !(me.Seat != null && me.Seat.IsDriver)) ui.SetPrompt(action, PromptKind.Normal, ActHint);
            else if (me.Held != null) ui.SetPrompt(me.Held.Title, PromptKind.Normal, HoldHint);
            else if (me.Seat != null && Mathf.Abs(me.Vehicle.SpeedKmh) < 1) ui.SetPrompt(me.Seat.IsDriver ? "YOU ARE DRIVING" : "YOU ARE SITTING", PromptKind.Normal, SeatHint);
            else ui.SetPrompt(null, PromptKind.Normal);

            tags.Clear();
            Camera cam = Camera.main;
            foreach (Player p in Player.All)
            {
                if (p == me || cam == null) continue;
                Vector3 v = cam.WorldToViewportPoint(p.Head.position + Vector3.up * 0.6f);
                if (v.z > 0 && v.z < 40 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1) tags.Add((p.Name, new Vector2(v.x, 1 - v.y), Player.Colours[p.Character]));
            }
            ui.SetNameTags(tags);
        }
    }
}
