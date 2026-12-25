using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>Everything on the screen while playing. Each part remembers what it shows and only touches what changed.</summary>
    internal sealed class Hud
    {
        public readonly Reveal Reveal;
        public readonly PatientCard Patient;
        public readonly ScorePanel Score;
        public readonly CallList Calls;
        public readonly PromptBar Prompt;
        public readonly MiniMap Map;
        public readonly NameTags Tags;

        readonly VisualElement crosshair;
        readonly Reveal speed;
        readonly Txt speedValue;
        int crosshairState = -1, speedShown = -1;

        public Hud(VisualElement root)
        {
            VisualElement screen = root.Q("hud");
            Reveal = new Reveal(screen);
            Patient = new PatientCard(screen);
            Score = new ScorePanel(screen);
            Calls = new CallList(screen);
            Prompt = new PromptBar(screen);
            Map = new MiniMap(screen);
            Tags = new NameTags(screen);
            crosshair = screen.Q("crosshair");
            speed = new Reveal(screen.Q("speed"));
            speedValue = Txt.In(screen, "speed-value");
            Crosshair(false, false);
        }

        public void Crosshair(bool visible, bool canUse)
        {
            int state = !visible ? 0 : canUse ? 2 : 1;
            if (state == crosshairState) return;
            crosshairState = state;
            crosshair.EnableInClassList("is-gone", state == 0);
            crosshair.EnableInClassList("crosshair--use", state == 2);
        }

        public void Speed(float? kmh)
        {
            speed.Set(kmh.HasValue);
            if (!kmh.HasValue) return;
            int whole = Mathf.RoundToInt(Mathf.Abs(kmh.Value));
            if (whole == speedShown) return;
            speedShown = whole;
            speedValue.Set(Numbers.Text(whole));
        }
    }

    /// <summary>Ready-made texts for the small numbers that change all the time.</summary>
    internal static class Numbers
    {
        static readonly string[] small = new string[301];
        static readonly string[] percent = new string[101];

        public static string Text(int n) => n < 0 || n >= small.Length ? n.ToString() : small[n] ??= n.ToString();
        public static string Percent(int n) => percent[Mathf.Clamp(n, 0, 100)] ??= Mathf.Clamp(n, 0, 100) + "%";
    }

    /// <summary>Top left: the injury, the place, the health and the treatment steps.</summary>
    internal sealed class PatientCard
    {
        const float FillSteps = 400; // the bar moves in steps of a quarter percent, so a slow loss does not relayout every frame

        readonly Reveal reveal;
        readonly VisualElement card, heart, fill, steps;
        readonly Txt title, place, percent;
        readonly List<VisualElement> chips = new();
        readonly List<Txt> chipNames = new();
        readonly List<StepState> chipStates = new();
        int fillShown = -1, percentShown = -1, stepsShown = -1;
        bool poisoned;

        public PatientCard(VisualElement screen)
        {
            card = screen.Q("patient");
            reveal = new Reveal(card);
            title = Txt.In(card, "patient-title");
            place = Txt.In(card, "patient-place");
            percent = Txt.In(card, "patient-percent");
            heart = card.Q("patient-heart");
            fill = card.Q("patient-fill");
            steps = card.Q("patient-steps");
        }

        public void Set(PatientView v)
        {
            reveal.Set(v != null);
            if (v == null) return; // keeps its last content while it fades out

            if (title.Set(v.title))
            {
                int letters = v.title?.Length ?? 0;
                title.Box.EnableInClassList("patient__title--long", letters > 13 && letters <= 18);
                title.Box.EnableInClassList("patient__title--very-long", letters > 18);
            }
            place.Set(v.place);

            float health = Mathf.Clamp01(v.health);
            int filled = Mathf.RoundToInt(health * FillSteps);
            if (filled != fillShown)
            {
                fillShown = filled;
                fill.style.width = Length.Percent(filled * 100 / FillSteps);
            }
            // Rounded up: 0% is written only for a patient who really is at zero.
            int whole = Mathf.CeilToInt(health * 100);
            if (whole != percentShown || v.poisoned != poisoned)
            {
                percentShown = whole;
                percent.Set(v.poisoned ? "POISONED  " + Numbers.Percent(whole) : Numbers.Percent(whole));
            }
            if (v.poisoned != poisoned)
            {
                poisoned = v.poisoned;
                card.EnableInClassList("patient--poisoned", poisoned);
                heart.MarkDirtyRepaint();
            }
            Steps(v.steps);
        }

        void Steps(StepView[] list)
        {
            int n = list?.Length ?? 0;
            for (int i = 0; i < n; i++)
            {
                if (i == chips.Count)
                {
                    VisualElement chip = Files.Add("StepChip", steps);
                    chips.Add(chip);
                    chipNames.Add(Txt.In(chip, "name"));
                    chipStates.Add(StepState.Later);
                }
                chipNames[i].Set(list[i].name);
                if (chipStates[i] == list[i].state) continue;
                chipStates[i] = list[i].state;
                chips[i].EnableInClassList("chip--done", chipStates[i] == StepState.Done);
                chips[i].EnableInClassList("chip--next", chipStates[i] == StepState.Next);
            }
            if (n == stepsShown) return;
            stepsShown = n;
            for (int i = 0; i < chips.Count; i++) chips[i].EnableInClassList("is-gone", i >= n);
        }
    }

    /// <summary>Top centre: SAVED of 10 and LOST of 3, with a dot for each.</summary>
    internal sealed class ScorePanel
    {
        const int ToWin = 10, ToLose = 3;

        readonly Txt saved, lost;
        readonly VisualElement savedDots, lostDots;
        int savedShown = -1, lostShown = -1;

        public ScorePanel(VisualElement screen)
        {
            saved = Txt.In(screen, "score-saved");
            lost = Txt.In(screen, "score-lost");
            savedDots = Dots(screen.Q("score-saved-dots"), ToWin);
            lostDots = Dots(screen.Q("score-lost-dots"), ToLose);
            Set(0, 0);
        }

        static VisualElement Dots(VisualElement row, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("dot");
                row.Add(dot);
            }
            return row;
        }

        public void Set(int savedNow, int lostNow)
        {
            if (savedNow != savedShown)
            {
                savedShown = savedNow;
                saved.Set($"SAVED {savedNow}/{ToWin}");
                for (int i = 0; i < ToWin; i++) savedDots[i].EnableInClassList("dot--saved", i < savedNow);
            }
            if (lostNow != lostShown)
            {
                lostShown = lostNow;
                lost.Set($"LOST {lostNow}/{ToLose}");
                for (int i = 0; i < ToLose; i++) lostDots[i].EnableInClassList("dot--lost", i < lostNow);
            }
        }
    }

    /// <summary>Top right: the open calls, at most five, then "+2 MORE".</summary>
    internal sealed class CallList
    {
        const int Most = 5, HurrySeconds = 60;

        sealed class Row
        {
            public VisualElement root, dot;
            public Reveal reveal;
            public Txt title, time;
            public Label place, distance;
            public Color colour = Color.clear;
            public int seconds = int.MinValue, metres = int.MinValue;
        }

        readonly VisualElement list;
        readonly List<Row> rows = new();
        readonly Txt more;
        int moreShown = -1;

        public CallList(VisualElement screen)
        {
            list = screen.Q("calls");
            more = Txt.In(screen, "calls-more");
            More(0);
        }

        public void Set(IReadOnlyList<CallView> calls)
        {
            int n = calls?.Count ?? 0, shown = Mathf.Min(n, Most);
            for (int i = 0; i < shown; i++)
            {
                if (i == rows.Count) rows.Add(NewRow());
                Fill(rows[i], calls[i]);
                rows[i].reveal.Set(true);
            }
            for (int i = shown; i < rows.Count; i++) rows[i].reveal.Set(false);
            More(n - shown);
        }

        Row NewRow()
        {
            VisualElement e = Files.Add("CallRow", list);
            return new Row
            {
                root = e, reveal = new Reveal(e), dot = e.Q("dot"), title = Txt.In(e, "title"), time = Txt.In(e, "time"),
                place = e.Q<Label>("place"), distance = e.Q<Label>("distance")
            };
        }

        static void Fill(Row row, in CallView c)
        {
            row.title.Set(c.title);
            if (row.place.text != c.place) row.place.text = c.place;
            if (row.colour != c.colour)
            {
                row.colour = c.colour;
                row.dot.style.backgroundColor = c.colour;
            }

            int seconds = c.secondsLeft < 0 ? -1 : Mathf.CeilToInt(c.secondsLeft);
            if (seconds != row.seconds)
            {
                row.seconds = seconds;
                row.time.Visible = seconds >= 0;
                if (seconds >= 0) row.time.Set(Clock.Text(seconds));
                row.root.EnableInClassList("call--hurry", seconds >= 0 && seconds < HurrySeconds);
            }

            int metres = Mathf.Max(0, Mathf.RoundToInt(c.metres / 10) * 10); // steps of ten metres, so it does not flicker
            if (metres != row.metres)
            {
                row.metres = metres;
                row.distance.text = metres < 1000 ? metres + " M" : $"{metres / 1000}.{metres % 1000 / 100} KM";
            }
        }

        void More(int n)
        {
            if (n == moreShown) return;
            moreShown = n;
            more.Visible = n > 0;
            if (n > 0) more.Set($"+{n} MORE");
        }
    }

    /// <summary>Bottom centre: what the player can do now, yellow or lime.</summary>
    internal sealed class PromptBar
    {
        sealed class Hint
        {
            public VisualElement root;
            public Label key, action;
        }

        readonly Reveal reveal;
        readonly VisualElement bar, bigCap, hintRow;
        readonly Label text, bigKey;
        readonly List<Hint> hints = new();
        readonly List<KeyHint> last = new();
        PromptKind kind;

        public PromptBar(VisualElement screen)
        {
            bar = screen.Q("prompt");
            reveal = new Reveal(bar);
            bigCap = bar.Q("prompt-cap");
            bigKey = bar.Q<Label>("prompt-key");
            text = bar.Q<Label>("prompt-text");
            hintRow = bar.Q("prompt-hints");
            text.enableRichText = false;
            Keys(null);
        }

        public void Set(string words, PromptKind newKind, KeyHint[] keys)
        {
            reveal.Set(words != null);
            if (words == null) return; // keeps its last content while it fades out
            if (text.text != words) text.text = words;
            if (Same(keys) && newKind == kind) return;
            kind = newKind;
            bar.EnableInClassList("prompt--danger", kind == PromptKind.Danger);
            Keys(keys);
        }

        bool Same(KeyHint[] keys)
        {
            int n = keys?.Length ?? 0;
            if (n != last.Count) return false;
            for (int i = 0; i < n; i++)
                if (keys[i].key != last[i].key || keys[i].action != last[i].action) return false;
            return true;
        }

        void Keys(KeyHint[] keys)
        {
            last.Clear();
            if (keys != null) last.AddRange(keys);

            bool big = kind == PromptKind.Normal && last.Count == 1 && string.IsNullOrEmpty(last[0].action);
            bigCap.EnableInClassList("is-gone", !big);
            if (big) bigKey.text = last[0].key;

            int n = big ? 0 : last.Count;
            for (int i = 0; i < n; i++)
            {
                if (i == hints.Count)
                {
                    VisualElement e = Files.Add("KeyHint", hintRow);
                    hints.Add(new Hint { root = e, key = e.Q<Label>("key"), action = e.Q<Label>("action") });
                }
                bool words = !string.IsNullOrEmpty(last[i].action);
                hints[i].root.RemoveFromClassList("is-gone");
                hints[i].key.text = kind == PromptKind.Danger && words ? last[i].key + ":" : last[i].key;
                hints[i].action.text = last[i].action;
                hints[i].action.EnableInClassList("is-gone", !words);
            }
            for (int i = n; i < hints.Count; i++) hints[i].root.AddToClassList("is-gone");
            hintRow.EnableInClassList("is-gone", n == 0);
        }
    }
}
