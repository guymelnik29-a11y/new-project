using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>
    /// Every drawn shape, as vectors. An element with the classes "icon icon-heart" shows the heart, scaled to fit it.
    /// A shape is a list of layers in a 100x100 box, drawn from first to last.
    /// Path letters: M move, L line, C curve, O circle (centre, radius), Z close.
    /// </summary>
    internal static class Icons
    {
        const int Own = -1;         // the element's own "color" from USS
        const int Ink = 0x241A24;   // the dark outline of the whole UI

        readonly struct Layer
        {
            public readonly string path;
            public readonly int colour;
            public readonly float outline, line;
            public readonly bool sharp;

            /// <param name="outline">Width of the dark edge around the shape. 0 = none.</param>
            /// <param name="line">Above 0: the path is a line of this width, not a filled shape.</param>
            /// <param name="sharp">Pointed corners on the edge instead of round ones.</param>
            public Layer(string path, int colour, float outline = 0, float line = 0, bool sharp = false)
            {
                this.path = path;
                this.colour = colour;
                this.outline = outline;
                this.line = line;
                this.sharp = sharp;
            }
        }

        const string Heart = "M50 86 C38 74 14 58 14 36 C14 22 24 14 34 14 C42 14 48 19 50 26 C52 19 58 14 66 14 C76 14 86 22 86 36 C86 58 62 74 50 86 Z";
        const string Head = "M34 84 L31 32 C31 15 69 15 69 32 L66 84 Z";
        const string Shirt = "M8 100 C9 84 22 79 36 77 L64 77 C78 79 91 84 92 100 Z";
        const string Collar = "M33 75 L48 88 L50 82 L52 88 L67 75 L63 71 L37 71 Z";
        const string Lips = "M30 62 C33 54 43 54 50 57 C57 54 67 54 70 62 C68 73 32 73 30 62 Z";
        const string Mouth = "M36 62 C44 64 56 64 64 62 C62 69 38 69 36 62 Z";

        static readonly Dictionary<string, Layer[]> shapes = new()
        {
            ["icon-heart"] = new[] { new Layer(Heart, Own, 9) },
            ["icon-emblem"] = new[]
            {
                new Layer("O50 50 44", 0xFFF6E6, 6),
                new Layer("M50 78 C41 69 23 58 23 41 C23 30 31 24 38 24 C44 24 49 28 50 33 C51 28 56 24 62 24 C69 24 77 30 77 41 C77 58 59 69 50 78 Z", Own),
                new Layer("M28 50 L64 34 C70 32 75 41 69 45 L34 62 C27 64 22 54 28 50 Z", 0xF3CF9B),
                new Layer("M42 45 L54 39 L59 49 L47 55 Z", 0xD9A567)
            },
            ["icon-arrow"] = new[] { new Layer("M50 14 L80 82 L50 64 L20 82 Z", Own, 9, 0, true) },
            ["icon-pointer"] = new[] { new Layer("M4 20 L96 20 L50 78 Z", Own, 16) },
            ["icon-crown"] = new[] { new Layer("M14 80 L10 34 L31 52 L50 20 L69 52 L90 34 L86 80 Z", Own, 9) },

            // The medics, for when their pictures are not there. No outline: only text and panels have one.
            ["icon-bibi"] = new[]
            {
                new Layer(Shirt, 0xB9401C), new Layer(Head, 0xD9A066), new Layer(Collar, 0x9C3214),
                new Layer("O40 40 9.5", 0xFFFDF8), new Layer("O60 40 9.5", 0xFFFDF8), new Layer("O42 41 2.6", 0x241A24), new Layer("O58 41 2.6", 0x241A24),
                new Layer("M28 32 C26 4 74 4 72 32 Z", 0xB9401C), new Layer("M26 31 C40 25 60 25 74 31 L75 38 C60 32 40 32 25 38 Z", 0xFFF6E6),
                new Layer("O50 49 3.4", 0xBD8148), new Layer(Lips, 0xC8705C), new Layer("M36 63 C44 65 56 65 64 63", 0x6B2A24, 0, 1.8f),
                new Layer("M37 56 C42 50 48 51 50 54 C52 51 58 50 63 56 C57 57 54 57 50 56 C46 57 43 57 37 56 Z", 0x4A2A1C)
            },
            ["icon-ziggy"] = new[]
            {
                new Layer(Shirt, 0x2160A6), new Layer(Head, 0x7A4526), new Layer(Collar, 0x1A4C86),
                new Layer("M29 27 L28 4 L72 4 L71 27 C58 22 42 22 29 27 Z", 0x2B1D1B),
                new Layer("O40 40 9.5", 0xFFFDF8), new Layer("O60 40 9.5", 0xFFFDF8), new Layer("O42 42 2.6", 0x241A24), new Layer("O58 42 2.6", 0x241A24),
                new Layer("M30 40 C30 27 50 27 50 40 Z", 0x643618), new Layer("M50 40 C50 27 70 27 70 40 Z", 0x643618),
                new Layer("M28 40 C24 -8 76 -8 72 40", 0xF7C83A, 0, 4), new Layer("O28 42 7", 0x241A24), new Layer("O72 42 7", 0x241A24),
                new Layer("O50 50 3.4", 0x5A2F17), new Layer(Lips, 0xA85B50), new Layer("M36 63 C44 65 56 65 64 63", 0x4A1F1A, 0, 1.8f)
            },
            ["icon-peach"] = new[]
            {
                new Layer("O50 8 9", 0xF07F22), new Layer(Shirt, 0x2C7D4E), new Layer(Head, 0xF0B184), new Layer(Collar, 0x226540),
                new Layer("M27 44 C24 8 76 8 73 44 C70 28 62 24 50 24 C38 24 30 28 27 44 Z", 0xF07F22),
                new Layer("O39 41 10", 0xFFFDF8), new Layer("O61 41 10", 0xFFFDF8), new Layer("O42 42 2.6", 0x241A24), new Layer("O58 42 2.6", 0x241A24),
                new Layer("O39 41 11.5", 0x241A24, 0, 2.6f), new Layer("O61 41 11.5", 0x241A24, 0, 2.6f),
                new Layer("O50 51 3", 0xD98E62), new Layer(Lips, 0xD8404F), new Layer(Mouth, 0x5A1420)
            },
            ["icon-noodle"] = new[]
            {
                new Layer(Shirt, 0xC88A17), new Layer("M44 24 L41 6 L48 10 L50 0 L55 9 L61 4 L57 24 Z", 0x36B5B0), new Layer(Head, 0xE9A989), new Layer(Collar, 0xA87110),
                new Layer("M45 26 L43 12 L50 6 L57 12 L55 26 Z", 0x36B5B0),
                new Layer("O40 40 9.5", 0xFFFDF8), new Layer("O60 40 9.5", 0xFFFDF8), new Layer("O42 41 2.6", 0x241A24), new Layer("O58 41 2.6", 0x241A24),
                new Layer("M31 30 L46 26", 0x2A8F8B, 0, 3.4f), new Layer("M69 30 L54 26", 0x2A8F8B, 0, 3.4f),
                new Layer("O50 50 3.4", 0xCE8765), new Layer(Lips, 0xD0655F), new Layer(Mouth, 0x5A1420),
                new Layer("M59 55 L68 49 L71 53 L62 59 Z", 0xF3CF9B)
            },
        };

        /// <summary>Turns on the drawing of every "icon" element under root.</summary>
        public static void Dress(VisualElement root) => root.Query(className: "icon").ForEach(e =>
        {
            e.pickingMode = PickingMode.Ignore;
            e.generateVisualContent += Draw;
        });

        static void Draw(MeshGenerationContext context)
        {
            VisualElement e = context.visualElement;
            Layer[] layers = null;
            foreach (string c in e.GetClasses())
                if (shapes.TryGetValue(c, out layers)) break;
            Rect r = e.contentRect;
            if (layers == null || r.width <= 0 || r.height <= 0) return;

            float scale = Mathf.Min(r.width, r.height) / 100;
            var origin = new Vector2(r.center.x - 50 * scale, r.yMax - 100 * scale); // centred, standing on the bottom edge
            Painter2D p = context.painter2D;
            foreach (Layer layer in layers)
            {
                Color colour = layer.colour == Own ? e.resolvedStyle.color : Rgb(layer.colour);
                p.lineJoin = layer.sharp ? LineJoin.Miter : LineJoin.Round;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                Trace(p, layer.path, origin, scale);
                if (layer.outline > 0)
                {
                    p.strokeColor = Rgb(Ink);
                    p.lineWidth = layer.outline * 2 * scale; // the inner half is covered by the fill
                    p.Stroke();
                }
                if (layer.line > 0)
                {
                    p.strokeColor = colour;
                    p.lineWidth = layer.line * scale;
                    p.Stroke();
                }
                else
                {
                    p.fillColor = colour;
                    p.Fill();
                }
            }
        }

        static Color Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        static void Trace(Painter2D p, string path, Vector2 origin, float scale)
        {
            int at = 0;
            float Number()
            {
                while (path[at] == ' ') at++;
                int from = at;
                while (at < path.Length && (char.IsDigit(path[at]) || path[at] == '.' || path[at] == '-')) at++;
                return float.Parse(path.Substring(from, at - from), CultureInfo.InvariantCulture);
            }
            Vector2 Point() => origin + new Vector2(Number(), Number()) * scale;

            while (at < path.Length)
            {
                char command = path[at++];
                if (command == 'M') p.MoveTo(Point());
                else if (command == 'L') p.LineTo(Point());
                else if (command == 'C') p.BezierCurveTo(Point(), Point(), Point());
                else if (command == 'Z') p.ClosePath();
                else if (command == 'O')
                {
                    p.Arc(Point(), Number() * scale, 0, 360);
                    p.ClosePath();
                }
            }
        }
    }
}
