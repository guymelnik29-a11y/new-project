using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>
    /// An outlined text: a label with a thick dark outline, and the clean letters on top of it.
    /// (Unity draws half of the outline inside the letters, so a single label would lose half its weight.)
    /// Setting the same text again costs nothing.
    /// </summary>
    internal sealed class Txt
    {
        public readonly VisualElement Box;
        readonly Label line, face;
        string shown;

        Txt(VisualElement box)
        {
            Box = box;
            face = box.Q<Label>();
            shown = face.text ?? "";
            line = new Label(shown);
            line.AddToClassList("t__line");
            face.AddToClassList("t__face");
            box.Insert(0, line);
            box.pickingMode = line.pickingMode = face.pickingMode = PickingMode.Ignore;
            line.enableRichText = face.enableRichText = false; // a player called <size=900> stays small
            box.userData = this;
        }

        /// <summary>Makes every element of class "t" under root an outlined text. Call once per tree.</summary>
        public static void Dress(VisualElement root) => root.Query(className: "t").ForEach(e => { _ = new Txt(e); });

        public static Txt In(VisualElement root, string name) => (Txt)root.Q(name).userData;

        /// <summary>False when it already said that.</summary>
        public bool Set(string text)
        {
            text ??= "";
            if (text == shown) return false;
            shown = text;
            line.text = text;
            face.text = text;
            return true;
        }

        public bool Visible { set => Box.EnableInClassList("is-gone", !value); }
    }

    /// <summary>A name typed by a player: cleaned, put in reading order for Hebrew, and cut off where it does not fit.</summary>
    internal sealed class NameTxt
    {
        readonly Txt txt;
        string raw;

        public NameTxt(Txt txt) => this.txt = txt;
        public VisualElement Box => txt.Box;

        public void Set(string name)
        {
            if (name == raw) return;
            raw = name;
            txt.Set(NameText.ForScreen(name, out bool rightToLeft));
            txt.Box.EnableInClassList("t--rtl", rightToLeft);
        }
    }
}
