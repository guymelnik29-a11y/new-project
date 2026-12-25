using UnityEngine;

namespace BadAmbulance.UI
{
    /// <summary>Where a treatment step stands: green, yellow or grey.</summary>
    public enum StepState { Done, Next, Later }

    /// <summary>One treatment step, for example "TWEEZERS".</summary>
    public struct StepView
    {
        public string name;
        public StepState state;
    }

    /// <summary>The patient card at the top left. The same object can be changed and passed again every frame.</summary>
    public class PatientView
    {
        public string title, place;
        /// <summary>0 to 1.</summary>
        public float health;
        public StepView[] steps;
        /// <summary>Turns the heart and the bar lime and writes POISONED in the bar.</summary>
        public bool poisoned;
    }

    /// <summary>One open call in the list at the top right.</summary>
    public struct CallView
    {
        public string title, place;
        /// <summary>Below 0 = this patient is in no danger, so no time is shown.</summary>
        public float secondsLeft;
        public float metres;
        /// <summary>The dot, the same colour as the call's mark on the map.</summary>
        public Color colour;
    }

    /// <summary>One player in the lobby.</summary>
    public struct LobbyPlayer
    {
        public string name;
        /// <summary>0 BIBI, 1 ZIGGY, 2 PEACH, 3 NOODLE.</summary>
        public int character;
        public bool host, me;
    }

    /// <summary>The numbers at the end of a shift.</summary>
    public class SummaryView
    {
        public bool won;
        public int saved, lost, treatedOnSite;
        public float seconds;
    }

    /// <summary>Which bar the prompt uses.</summary>
    public enum PromptKind
    {
        /// <summary>Yellow, keys drawn as key caps.</summary>
        Normal,
        /// <summary>Lime, keys written as words: "GREEN SYRINGE... ARE YOU SURE?"</summary>
        Danger
    }

    /// <summary>
    /// A key and what it does, for example E + "OPEN". With exactly one key and an empty action,
    /// the key is drawn large at the left of the prompt instead of on a line of its own.
    /// </summary>
    public struct KeyHint
    {
        public string key, action;
    }
}
