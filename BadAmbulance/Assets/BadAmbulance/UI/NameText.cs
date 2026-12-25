using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BadAmbulance.UI
{
    /// <summary>
    /// Prepares text that players typed. Unity's standard text drawing puts every letter from left to right,
    /// so Hebrew would come out backwards; this turns the Hebrew parts around and keeps numbers and English readable.
    /// No Unity types here, so it can be tested alone.
    /// </summary>
    internal static class NameText
    {
        const int Longest = 32;

        /// <summary>The name as it must be handed to a label. Empty names become "PLAYER".</summary>
        public static string ForScreen(string name, out bool rightToLeft)
        {
            rightToLeft = false;
            string clean = Clean(name);
            if (clean.Length == 0) return "PLAYER";
            bool any = false;
            foreach (char c in clean) any |= IsRtl(c);
            return any ? Reorder(clean, out rightToLeft) : clean;
        }

        /// <summary>Capitals, no line breaks, no invisible control characters, no double spaces, not endlessly long.</summary>
        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var b = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                UnicodeCategory k = char.GetUnicodeCategory(c);
                if (char.IsWhiteSpace(c)) { if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' '); }
                else if (k != UnicodeCategory.Control && k != UnicodeCategory.Format && k != UnicodeCategory.PrivateUse) b.Append(c);
                if (b.Length >= Longest && !char.IsHighSurrogate(b[b.Length - 1])) break;
            }
            return b.ToString().TrimEnd().ToUpperInvariant(); // the display font is made for capitals
        }

        static bool IsRtl(char c) => c >= 0x0590 && c <= 0x08FF || c >= 0xFB1D && c <= 0xFDFF || c >= 0xFE70 && c <= 0xFEFC;

        // 1 = right to left, 0 = left to right, -1 = takes the side of its neighbours
        static int Side(string letter)
        {
            char c = letter[0];
            if (IsRtl(c)) return 1;
            return char.IsLetterOrDigit(c) || char.IsSurrogate(c) ? 0 : -1;
        }

        static string Reorder(string s, out bool rightToLeft)
        {
            var letters = new List<string>(); // whole letters: a Hebrew letter stays together with its vowel marks
            TextElementEnumerator e = StringInfo.GetTextElementEnumerator(s);
            while (e.MoveNext()) letters.Add(e.GetTextElement());

            int n = letters.Count;
            var side = new int[n];
            int main = -1;
            for (int i = 0; i < n; i++)
            {
                side[i] = Side(letters[i]);
                if (main < 0 && side[i] >= 0 && !char.IsDigit(letters[i][0])) main = side[i];
            }
            if (main < 0) main = 0;
            for (int i = 0; i < n; i++)
            {
                if (side[i] >= 0) continue;
                int j = i;
                while (j < n && side[j] < 0) j++;
                int before = i > 0 ? side[i - 1] : main, after = j < n ? side[j] : main;
                for (int k = before == after ? before : main; i < j; i++) side[i] = k;
                i--;
            }

            var runs = new List<string>();
            var b = new StringBuilder();
            for (int i = 0; i < n;)
            {
                int j = i;
                while (j < n && side[j] == side[i]) j++;
                b.Clear();
                if (side[i] == 1) for (int k = j - 1; k >= i; k--) b.Append(Mirror(letters[k]));
                else for (int k = i; k < j; k++) b.Append(letters[k]);
                runs.Add(b.ToString());
                i = j;
            }
            rightToLeft = main == 1;
            if (rightToLeft) runs.Reverse();
            return string.Concat(runs);
        }

        static string Mirror(string s) => s switch
        {
            "(" => ")", ")" => "(", "[" => "]", "]" => "[", "{" => "}", "}" => "{", "<" => ">", ">" => "<", _ => s
        };
    }

    /// <summary>What the room code field accepts.</summary>
    internal static class RoomCode
    {
        const int Longest = 12;

        // The English key under each Hebrew letter, alef to tav, for whoever forgot to switch the keyboard.
        const string UnderHebrew = "TCDSVUZJYHLFKONIBXG;P.MERA,";

        /// <summary>Capital English letters and digits only, no spaces.</summary>
        public static string Clean(string typed)
        {
            if (string.IsNullOrEmpty(typed)) return "";
            var b = new StringBuilder(Longest);
            foreach (char letter in typed)
            {
                char c = char.ToUpperInvariant(letter);
                if (c >= 'א' && c <= 'ת') c = UnderHebrew[c - 'א'];
                else if (c == '/') c = 'Q';
                else if (c == '\'') c = 'W';
                if (b.Length < Longest && (c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) b.Append(c);
            }
            return b.ToString();
        }
    }
}
