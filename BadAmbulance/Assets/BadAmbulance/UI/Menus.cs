using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>The first screen: host, join with a code, play on this computer, quit.</summary>
    internal sealed class MenuScreen
    {
        public readonly Reveal Reveal;

        readonly TextField code;
        readonly GameUi ui;

        public MenuScreen(VisualElement root, GameUi ui)
        {
            this.ui = ui;
            VisualElement screen = root.Q("menu");
            var host = screen.Q<Button>("menu-host");
            Reveal = new Reveal(screen, () => host.Focus());

            if (Files.Picture("Team", screen.Q("menu-art"))) screen.Q("menu-medics").AddToClassList("is-gone");

            host.clicked += () => ui.Raise(GameUi.Press.Host);
            screen.Q<Button>("menu-join").clicked += Join;
            screen.Q<Button>("menu-local").clicked += () => ui.Raise(GameUi.Press.Local);
            screen.Q<Button>("menu-quit").clicked += () => ui.Raise(GameUi.Press.Quit);

            code = screen.Q<TextField>("menu-code");
            code.RegisterValueChangedCallback(e =>
            {
                string clean = RoomCode.Clean(e.newValue);
                if (clean == e.newValue) return;
                code.SetValueWithoutNotify(clean);
                if (clean.Length != e.newValue.Length) code.SelectRange(clean.Length, clean.Length);
            });
            // Before the text box sees the key, because it swallows Enter.
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Join();
            }, TrickleDown.TrickleDown);
        }

        void Join()
        {
            string typed = RoomCode.Clean(code.value);
            if (typed.Length > 0) { ui.RaiseJoin(typed); return; }
            code.Focus();
            ui.SetError("TYPE THE ROOM CODE FIRST");
        }
    }

    /// <summary>The room code, the four medics and who plays them. Also the pause screen.</summary>
    internal sealed class LobbyScreen
    {
        sealed class Card
        {
            public Button button;
            public VisualElement people, free;
            public readonly List<Person> persons = new();
        }

        sealed class Person
        {
            public VisualElement root, crown, you;
            public NameTxt name;
        }

        public readonly Reveal Reveal;

        readonly Card[] cards = new Card[Medics.Count];
        readonly VisualElement art, wait;
        readonly Txt label, code, copyText, waitText;
        readonly Button copy, start;
        readonly IVisualElementScheduledItem copyBack;

        readonly List<LobbyPlayer> last = new();
        string lastCode;
        bool lastStart, lastPause, filled;
        readonly bool hasArt;

        public LobbyScreen(VisualElement root, GameUi ui)
        {
            VisualElement screen = root.Q("lobby");
            Reveal = new Reveal(screen, FocusMine);

            art = screen.Q("lobby-art");
            hasArt = Files.Picture("Wall", art);
            label = Txt.In(screen, "lobby-label");
            code = Txt.In(screen, "lobby-code");
            copyText = Txt.In(screen, "lobby-copy-text");
            wait = screen.Q("lobby-wait");
            waitText = Txt.In(screen, "lobby-wait-text");
            copy = screen.Q<Button>("lobby-copy");
            start = screen.Q<Button>("lobby-start");

            copyBack = copy.schedule.Execute(() => copyText.Set("COPY"));
            copyBack.Pause();
            copy.clicked += () =>
            {
                GUIUtility.systemCopyBuffer = lastCode;
                copyText.Set("COPIED");
                copyBack.ExecuteLater(1500);
            };
            start.clicked += () => ui.Raise(GameUi.Press.Start);
            screen.Q<Button>("lobby-leave").clicked += () => ui.Raise(GameUi.Press.Leave);

            VisualElement row = screen.Q("lobby-cards");
            for (int i = 0; i < cards.Length; i++)
            {
                int character = i;
                var card = new Card { button = (Button)Files.Add("LobbyCard", row) };
                VisualElement portrait = card.button.Q("portrait"), plate = card.button.Q("plate"), face = card.button.Q("face");
                portrait.style.backgroundColor = plate.style.backgroundColor = Medics.Colours[i];
                face.AddToClassList(Medics.Icons[i]);
                if (Files.Picture(Medics.Names[i], portrait)) face.AddToClassList("is-gone");
                Txt.In(card.button, "character").Set(Medics.Names[i]);
                card.people = card.button.Q("people");
                card.free = card.button.Q("free");
                card.button.clicked += () => ui.RaisePick(character);
                cards[i] = card;
            }
        }

        /// <summary>Cheap when nothing changed, so the game may call it every frame.</summary>
        public void Show(string roomCode, IReadOnlyList<LobbyPlayer> players, bool canStart, bool pause)
        {
            if (filled && roomCode == lastCode && canStart == lastStart && pause == lastPause && Same(players)) return;
            filled = true;
            lastCode = roomCode;
            lastStart = canStart;
            lastPause = pause;
            last.Clear();
            bool host = false;
            for (int i = 0; i < players.Count; i++)
            {
                last.Add(players[i]);
                host |= players[i].me && players[i].host;
            }

            bool online = !string.IsNullOrEmpty(roomCode);
            label.Set(online ? "ROOM CODE" : "NO CODE NEEDED");
            code.Set(online ? roomCode : "THIS PC");
            copy.EnableInClassList("is-gone", !online);

            // While paused the game stays visible behind the lobby.
            art.EnableInClassList("art--see-through", pause);
            if (hasArt)
            {
                if (pause) art.style.backgroundImage = StyleKeyword.None;
                else Files.Picture("Wall", art);
            }

            bool startShown = !pause && (host || canStart);
            start.EnableInClassList("is-gone", !startShown);
            start.SetEnabled(canStart);
            wait.EnableInClassList("is-gone", startShown);
            waitText.Set(pause ? "ESC: BACK TO THE GAME" : "WAITING FOR THE HOST");

            for (int c = 0; c < cards.Length; c++) Fill(cards[c], c);
        }

        void Fill(Card card, int character)
        {
            int used = 0;
            bool mine = false;
            foreach (LobbyPlayer p in last)
            {
                if (p.character != character) continue;
                if (used == card.persons.Count)
                {
                    VisualElement e = Files.Add("LobbyPerson", card.people);
                    card.persons.Add(new Person { root = e, crown = e.Q("crown"), you = e.Q("you"), name = new NameTxt(Txt.In(e, "name")) });
                }
                Person person = card.persons[used++];
                person.root.RemoveFromClassList("is-gone");
                person.crown.EnableInClassList("is-gone", !p.host);
                person.you.EnableInClassList("is-gone", !p.me);
                person.name.Set(p.name);
                mine |= p.me;
            }
            for (int i = used; i < card.persons.Count; i++) card.persons[i].root.AddToClassList("is-gone");
            card.free.EnableInClassList("is-gone", used > 0);
            card.button.EnableInClassList("card--mine", mine);
        }

        bool Same(IReadOnlyList<LobbyPlayer> players)
        {
            if (players.Count != last.Count) return false;
            for (int i = 0; i < last.Count; i++)
            {
                LobbyPlayer a = players[i], b = last[i];
                if (a.character != b.character || a.host != b.host || a.me != b.me || a.name != b.name) return false;
            }
            return true;
        }

        void FocusMine()
        {
            foreach (LobbyPlayer p in last)
                if (p.me && p.character >= 0 && p.character < cards.Length) cards[p.character].button.Focus();
        }
    }

    /// <summary>The end of a shift.</summary>
    internal sealed class SummaryScreen
    {
        const int LostLimit = 3;

        public readonly Reveal Reveal;

        readonly VisualElement emblem;
        readonly Txt title, saved, lost, treated, time;
        readonly Label line;

        public SummaryScreen(VisualElement root, GameUi ui)
        {
            VisualElement screen = root.Q("summary");
            var leave = screen.Q<Button>("summary-leave");
            Reveal = new Reveal(screen, () => leave.Focus());
            emblem = screen.Q(className: "summary__emblem");
            title = Txt.In(screen, "summary-title");
            line = screen.Q<Label>("summary-line");
            saved = Txt.In(screen, "summary-saved");
            lost = Txt.In(screen, "summary-lost");
            treated = Txt.In(screen, "summary-treated");
            time = Txt.In(screen, "summary-time");
            leave.clicked += () => ui.Raise(GameUi.Press.Leave);
        }

        public void Show(SummaryView v)
        {
            bool fired = !v.won && v.lost >= LostLimit;
            title.Set(v.won ? "YOU WON!" : fired ? "YOU LOST" : "SHIFT OVER");
            line.text = v.won ? "NOBODY EXPECTED THAT. LEAST OF ALL THE AMBULANCE."
                : fired ? "THE AMBULANCE DID ITS BEST. THAT WAS THE PROBLEM."
                : "TIME IS UP. PARK IT BEFORE IT FALLS APART.";
            title.Box.EnableInClassList("summary__title--won", v.won);
            title.Box.EnableInClassList("summary__title--lost", fired);
            emblem.EnableInClassList("summary__emblem--lost", fired);
            emblem.MarkDirtyRepaint();
            saved.Set(Mathf.Max(0, v.saved).ToString());
            lost.Set(Mathf.Max(0, v.lost).ToString());
            treated.Set(Mathf.Max(0, v.treatedOnSite).ToString());
            time.Set(Clock.Text(v.seconds));
        }
    }

    internal static class Clock
    {
        /// <summary>"4:05", or "1:02:09" from an hour up.</summary>
        public static string Text(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return s < 3600 ? $"{s / 60}:{s % 60:00}" : $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
        }
    }
}
