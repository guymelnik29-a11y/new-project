using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>The files of the UI, all under Resources/BadAmbulanceUI. Pictures may be missing; everything else may not.</summary>
    internal static class Files
    {
        const string Folder = "BadAmbulanceUI/";

        static readonly Dictionary<string, VisualTreeAsset> trees = new();
        static FontAsset display;

        public static VisualTreeAsset Tree(string name)
        {
            if (trees.TryGetValue(name, out VisualTreeAsset tree) && tree != null) return tree;
            tree = Resources.Load<VisualTreeAsset>(Folder + name);
            if (tree == null) Debug.LogError($"Screens: the file Resources/{Folder}{name}.uxml is missing or has an error.");
            trees[name] = tree;
            return tree;
        }

        /// <summary>Adds a copy of a small template (one element) to a parent and gives it its outlines and icons.</summary>
        public static VisualElement Add(string name, VisualElement parent)
        {
            Tree(name).CloneTree(parent);
            VisualElement e = parent[parent.childCount - 1];
            Txt.Dress(e);
            Icons.Dress(e);
            return e;
        }

        /// <summary>Puts a picture from the Art folder on an element. False, and nothing changes, when the file is not there.</summary>
        public static bool Picture(string name, VisualElement on)
        {
            var picture = Resources.Load<Texture2D>(Folder + "Art/" + name);
            if (picture == null) return false;
            on.style.backgroundImage = new StyleBackground(picture);
            return true;
        }

        /// <summary>
        /// The display font with room for thick outlines, and Rubik behind it for Hebrew and other letters it lacks.
        /// Unity stops an outline at half of the empty space around each letter on its font sheet,
        /// and the sheet it makes by default allows only 5% of the text size.
        /// </summary>
        public static FontAsset DisplayFont()
        {
            if (display != null) return display;
            display = Sheet("LuckiestGuy-Regular");
            FontAsset others = Sheet("Rubik-Black");
            if (display == null || others == null) return display;
            display.fallbackFontAssetTable = new List<FontAsset> { others };
            display.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:!?/%+-'()", out _); // now, not in the middle of a drive
            return display;
        }

        static FontAsset Sheet(string name)
        {
            var font = Resources.Load<Font>(Folder + "Fonts/" + name);
            if (font != null) return FontAsset.CreateFontAsset(font, 96, 32, GlyphRenderMode.SDFAA, 2048, 2048);
            Debug.LogError($"Screens: the font Resources/{Folder}Fonts/{name}.ttf is missing.");
            return null;
        }
    }

    /// <summary>The four medics, in the order of LobbyPlayer.character.</summary>
    internal static class Medics
    {
        public const int Count = 4;
        public static readonly string[] Names = { "BIBI", "ZIGGY", "PEACH", "NOODLE" };
        public static readonly string[] Icons = { "icon-bibi", "icon-ziggy", "icon-peach", "icon-noodle" };
        public static readonly Color[] Colours =
        {
            new Color32(0xE4, 0x57, 0x2E, 255), new Color32(0x2F, 0x7F, 0xD1, 255),
            new Color32(0x3F, 0xA6, 0x6B, 255), new Color32(0xF2, 0xB1, 0x34, 255)
        };
    }
}
