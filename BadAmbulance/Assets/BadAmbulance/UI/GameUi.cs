using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>
    /// All the screens of the game: menu, lobby, pause, in-game information and summary.
    /// Put it on a GameObject with a UIDocument that has Panel Settings and an empty Source Asset; the rest loads by itself.
    /// Panel Settings: Scale With Screen Size, 1920x1080, Match Width Or Height, Match 1 (height).
    /// <para>The game tells it what to show; it answers with events. Every setter may be called every frame:
    /// it compares first and does nothing when nothing changed.</para>
    /// <para>Every "01" position is a part of the width and height from the TOP LEFT corner: (0,0) top left, (1,1) bottom right.</para>
    /// </summary>
    [RequireComponent(typeof(UIDocument)), DisallowMultipleComponent]
    [DefaultExecutionOrder(-90)] // after UIDocument (-100), before the game's own scripts
    public class GameUi : MonoBehaviour
    {
        enum Screen { None, Menu, Lobby, Game, Summary }

        internal enum Press { Host, Local, Start, Leave, Quit }

        /// <summary>HOST A GAME.</summary>
        public event Action HostPressed;
        /// <summary>JOIN, or Enter in the room code field. The code is in capitals, without spaces, and never empty.</summary>
        public event Action<string> JoinPressed;
        /// <summary>PLAY ON THIS PC: a direct connection on this computer, for testing.</summary>
        public event Action PlayLocalPressed;
        /// <summary>A medic was clicked in the lobby: 0 BIBI, 1 ZIGGY, 2 PEACH, 3 NOODLE. The card changes only when ShowLobby says so.</summary>
        public event Action<int> CharacterPicked;
        /// <summary>START in the lobby.</summary>
        public event Action StartPressed;
        /// <summary>LEAVE in the lobby and the pause screen, BACK TO MENU in the summary.</summary>
        public event Action LeavePressed;
        /// <summary>QUIT in the menu.</summary>
        public event Action QuitPressed;

        UIDocument document;
        VisualElement host, notices, busyBox;
        MenuScreen menu;
        LobbyScreen lobby;
        SummaryScreen summary;
        Hud hud;
        Reveal busyReveal, errorReveal;
        Txt busyText, errorText;
        VisualElement spinner;
        VisualElement[] menus;

        // What the game asked for, kept so that it can be shown again if Unity rebuilds the document.
        Screen screen;
        string roomCode, busy, error;
        bool canStart, pause;
        readonly List<LobbyPlayer> players = new();
        SummaryView summaryView;
        Vector2? hospital;
        float mapZoom = 0.28f;

        // ------------------------------------------------------------------ screens

        /// <summary>The first screen.</summary>
        public void ShowMenu() => Go(Screen.Menu);

        /// <summary>
        /// The lobby. An empty room code means a game on this computer only.
        /// START is there for the host, and works when canStart is true; the others read WAITING FOR THE HOST.
        /// </summary>
        public void ShowLobby(string roomCode, IReadOnlyList<LobbyPlayer> players, bool canStart) => Room(roomCode, players, canStart, false);

        /// <summary>The same screen in the middle of a game: the game stays visible behind it and there is no START.</summary>
        public void ShowPause(string roomCode, IReadOnlyList<LobbyPlayer> players) => Room(roomCode, players, false, true);

        /// <summary>The information on the screen while playing.</summary>
        public void ShowGame() => Go(Screen.Game);

        /// <summary>The end of a shift.</summary>
        public void ShowSummary(SummaryView v)
        {
            summaryView = v;
            if (Ready() && v != null) summary.Show(v);
            Go(Screen.Summary);
        }

        /// <summary>Shows a waiting sign with this text and disables all buttons. Null = not busy.</summary>
        public void SetBusy(string text)
        {
            if (text == busy) return;
            busy = text;
            if (Ready()) ShowBusy();
        }

        /// <summary>Shows a red message until it is set to null. Pressing HOST, JOIN or PLAY also removes it.</summary>
        public void SetError(string text)
        {
            if (text == error) return;
            error = text;
            if (Ready()) ShowError();
        }

        // ------------------------------------------------------------------ in game

        /// <summary>The patient card, top left. Null hides it.</summary>
        public void SetPatient(PatientView v) { if (Ready()) hud.Patient.Set(v); }

        /// <summary>How many were saved, of 10, and lost, of 3.</summary>
        public void SetScore(int saved, int lost) { if (Ready()) hud.Score.Set(saved, lost); }

        /// <summary>The open calls, top right, in the order given. Null or empty = none.</summary>
        public void SetCalls(IReadOnlyList<CallView> calls) { if (Ready()) hud.Calls.Set(calls); }

        /// <summary>
        /// The bar at the bottom: a big line, and the keys under it. A single key with an empty action is drawn
        /// large at the left instead: SetPrompt("KNOCK", PromptKind.Normal, new KeyHint { key = "E" }). Null text hides the bar.
        /// </summary>
        public void SetPrompt(string text, PromptKind kind, params KeyHint[] keys) { if (Ready()) hud.Prompt.Set(text, kind, keys); }

        /// <summary>The dot in the middle; it gets a yellow ring when there is something to use.</summary>
        public void SetCrosshair(bool visible, bool canUse) { if (Ready()) hud.Crosshair(visible, canUse); }

        /// <summary>The speed, bottom left. Null hides it.</summary>
        public void SetSpeed(float? kmh) { if (Ready()) hud.Speed(kmh); }

        /// <summary>
        /// The round map, bottom right, hidden until this is called. North is up and the player is always in the middle.
        /// Marks outside the circle stay on its ring.
        /// </summary>
        /// <param name="map">The picture of the whole map. Null = plain ground.</param>
        /// <param name="mePosition01">Where the player is on it, from the top left corner.</param>
        /// <param name="headingDegrees">Where the player looks: 0 up, 90 right (a Unity Y rotation, when +Z is up on the map).</param>
        /// <param name="marks">Coloured dots, for the open calls.</param>
        /// <param name="caption">The line under the map: "HOSPITAL 0.6 KM".</param>
        public void SetMap(Texture map, Vector2 mePosition01, float headingDegrees, IReadOnlyList<(Vector2 at01, Color colour)> marks, string caption)
        {
            if (Ready()) hud.Map.Set(map, mePosition01, headingDegrees, marks, caption);
        }

        /// <summary>Removes the map until the next SetMap.</summary>
        public void HideMap() { if (Ready()) hud.Map.Hide(); }

        /// <summary>The heart on the map. Null = none. It shows with the next SetMap.</summary>
        public void SetMapHospital(Vector2? at01)
        {
            hospital = at01;
            if (Ready()) hud.Map.Hospital = at01;
        }

        /// <summary>How much of the map's width fits in the circle. 0.28 looks like the reference picture on the 4.35 km map.</summary>
        public float MapZoom
        {
            get => mapZoom;
            set
            {
                mapZoom = value;
                if (Ready()) hud.Map.Zoom = value;
            }
        }

        /// <summary>
        /// Names over the other players. The position is the point just above the head, from the TOP LEFT:
        /// for Camera.WorldToViewportPoint pass (v.x, 1 - v.y). Leave out players behind the camera.
        /// </summary>
        public void SetNameTags(IReadOnlyList<(string name, Vector2 screen01, Color colour)> tags) { if (Ready()) hud.Tags.Set(tags); }

        // ------------------------------------------------------------------ set-up

        void OnEnable() => Ready();

        /// <summary>Builds the screens the first time, and again whenever Unity has thrown the old ones away. False while the document is off.</summary>
        bool Ready()
        {
            if (document == null) document = GetComponent<UIDocument>();
            VisualElement root = document.rootVisualElement;
            if (root == null) return false;
            if (root == host) return hud != null;
            host = root;
            hud = null;
            if (document.panelSettings == null) Debug.LogError("Screens: the UIDocument has no Panel Settings, so nothing can be seen.", this);

            VisualTreeAsset tree = Files.Tree("GameUi");
            if (tree == null) return false;
            root.Clear();
            root.StretchToParentSize();
            root.pickingMode = PickingMode.Ignore;
            tree.CloneTree(root);
            UnityEngine.TextCore.Text.FontAsset font = Files.DisplayFont();
            if (font != null) root.Q("ba").style.unityFontDefinition = FontDefinition.FromSDFFont(font);
            Txt.Dress(root);
            Icons.Dress(root);

            menu = new MenuScreen(root, this);
            lobby = new LobbyScreen(root, this);
            summary = new SummaryScreen(root, this);
            hud = new Hud(root);
            hud.Map.Hospital = hospital;
            hud.Map.Zoom = mapZoom;

            notices = root.Q("notices");
            menus = new[] { root.Q("menu"), root.Q("lobby"), root.Q("summary") };
            busyReveal = new Reveal(root.Q("busy"));
            busyText = Txt.In(root, "busy-text");
            errorReveal = new Reveal(root.Q("error"));
            errorText = Txt.In(root, "error-text");
            spinner = root.Q("busy-spinner");
            spinner.schedule.Execute(Spin).Every(16);

            // Show again what was asked for before.
            if (screen == Screen.Lobby) lobby.Show(roomCode, players, canStart, pause);
            if (summaryView != null) summary.Show(summaryView);
            ShowScreen();
            ShowBusy();
            ShowError();
            return true;
        }

        void Room(string code, IReadOnlyList<LobbyPlayer> list, bool start, bool paused)
        {
            roomCode = code;
            canStart = start;
            pause = paused;
            if (!ReferenceEquals(list, players))
            {
                players.Clear();
                for (int i = 0; i < list.Count; i++) players.Add(list[i]);
            }
            if (Ready()) lobby.Show(code, players, start, paused);
            Go(Screen.Lobby);
        }

        void Go(Screen next)
        {
            if (next == screen) return;
            screen = next;
            if (Ready()) ShowScreen();
        }

        void ShowScreen()
        {
            menu.Reveal.Set(screen == Screen.Menu);
            lobby.Reveal.Set(screen == Screen.Lobby);
            summary.Reveal.Set(screen == Screen.Summary);
            hud.Reveal.Set(screen == Screen.Game);
            notices.EnableInClassList("notices--game", screen == Screen.Game);
            if (screen == Screen.Game) (host.focusController?.focusedElement as VisualElement)?.Blur(); // no button may answer the game's keys
        }

        void ShowBusy()
        {
            busyReveal.Set(busy != null);
            if (busy != null) busyText.Set(busy.ToUpperInvariant()); // the display font is made for capitals
            foreach (VisualElement m in menus) m.SetEnabled(busy == null);
        }

        void ShowError()
        {
            errorReveal.Set(!string.IsNullOrEmpty(error));
            if (!string.IsNullOrEmpty(error)) errorText.Set(error.ToUpperInvariant());
        }

        void Spin(TimerState time)
        {
            if (busyReveal.On) spinner.style.rotate = new Rotate(Angle.Degrees(time.now * 0.36f % 360));
        }

        // ------------------------------------------------------------------ buttons

        // A screen that is fading out must not answer, so every press checks that its screen is still the current one.
        internal void Raise(Press press)
        {
            if (busy != null) return;
            switch (press)
            {
                case Press.Host when screen == Screen.Menu: SetError(null); HostPressed?.Invoke(); break;
                case Press.Local when screen == Screen.Menu: SetError(null); PlayLocalPressed?.Invoke(); break;
                case Press.Quit when screen == Screen.Menu: QuitPressed?.Invoke(); break;
                case Press.Start when screen == Screen.Lobby: StartPressed?.Invoke(); break;
                case Press.Leave when screen == Screen.Lobby || screen == Screen.Summary: LeavePressed?.Invoke(); break;
            }
        }

        internal void RaiseJoin(string code)
        {
            if (busy != null || screen != Screen.Menu) return;
            SetError(null);
            JoinPressed?.Invoke(code);
        }

        internal void RaisePick(int character)
        {
            if (busy == null && screen == Screen.Lobby) CharacterPicked?.Invoke(character);
        }
    }
}
