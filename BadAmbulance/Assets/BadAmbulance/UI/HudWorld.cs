using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>Bottom right: the round map. North is up; the player stays in the middle and the ground moves.</summary>
    internal sealed class MiniMap
    {
        // The sizes in Hud.uss: the whole disc, its window, and how far from the middle a mark may go before it sticks to the ring.
        const float Disc = 250, Window = 234, MarkReach = 116;

        sealed class Mark
        {
            public VisualElement root, dot;
            public Vector2 at = new(float.NaN, 0);
            public Color colour = Color.clear;
        }

        readonly Reveal reveal;
        readonly Image ground;
        readonly VisualElement layer, me, hospital;
        readonly Txt caption;
        readonly List<Mark> marks = new();
        Vector2 size = new(float.NaN, 0), groundAt = new(float.NaN, 0), hospitalAt = new(float.NaN, 0);
        float turn = float.NaN;
        int marksShown = -1;

        /// <summary>How much of the map's width fits in the circle.</summary>
        public float Zoom = 0.28f;

        /// <summary>Where the heart goes, or null for no heart.</summary>
        public Vector2? Hospital;

        public MiniMap(VisualElement screen)
        {
            VisualElement map = screen.Q("map");
            reveal = new Reveal(map);
            ground = map.Q<Image>("map-ground");
            ground.scaleMode = ScaleMode.StretchToFill;
            layer = map.Q("map-marks");
            me = map.Q("map-me");
            hospital = map.Q("map-hospital");
            caption = Txt.In(map, "map-caption");
            ground.usageHints = me.usageHints = hospital.usageHints = UsageHints.DynamicTransform;
        }

        public void Set(Texture picture, Vector2 mine, float heading, IReadOnlyList<(Vector2 at01, Color colour)> list, string words)
        {
            reveal.Set(true);
            if (ground.image != picture) ground.image = picture;

            float width = Window / Mathf.Clamp(Zoom, 0.02f, 4);
            var now = new Vector2(width, picture != null && picture.width > 0 ? width * picture.height / picture.width : width);
            if (!Near(now, size))
            {
                size = now;
                ground.style.width = now.x;
                ground.style.height = now.y;
            }
            Vector2 middle = Vector2.one * (Window / 2);
            Move(ground, ref groundAt, middle - Vector2.Scale(mine, size));

            if (!(Mathf.Abs(Mathf.DeltaAngle(turn, heading)) < 0.2f))
            {
                turn = heading;
                me.style.rotate = new Rotate(Angle.Degrees(heading));
            }

            int n = list?.Count ?? 0;
            for (int i = 0; i < n; i++)
            {
                if (i == marks.Count) marks.Add(NewMark());
                Mark mark = marks[i];
                if (mark.colour != list[i].colour)
                {
                    mark.colour = list[i].colour;
                    mark.dot.style.backgroundColor = mark.colour;
                }
                Move(mark.root, ref mark.at, OnDisc(list[i].at01 - mine));
            }
            if (n != marksShown)
            {
                marksShown = n;
                for (int i = 0; i < marks.Count; i++) marks[i].root.EnableInClassList("is-gone", i >= n);
            }

            hospital.EnableInClassList("is-gone", !Hospital.HasValue);
            if (Hospital.HasValue) Move(hospital, ref hospitalAt, OnDisc(Hospital.Value - mine));
            caption.Set(words);
        }

        public void Hide() => reveal.Set(false);

        Mark NewMark()
        {
            VisualElement e = Files.Add("MapMark", layer);
            e.usageHints = UsageHints.DynamicTransform;
            hospital.BringToFront();
            return new Mark { root = e, dot = e.Q("dot") };
        }

        /// <summary>Far marks stay on the ring, in the right direction.</summary>
        Vector2 OnDisc(Vector2 away01) => Vector2.one * (Disc / 2) + Vector2.ClampMagnitude(Vector2.Scale(away01, size), MarkReach);

        static void Move(VisualElement e, ref Vector2 at, Vector2 to)
        {
            if (Near(to, at)) return;
            at = to;
            e.style.translate = new Translate(to.x, to.y);
        }

        static bool Near(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 0.01f; // false while b is still NaN
    }

    /// <summary>The names over the other players' heads.</summary>
    internal sealed class NameTags
    {
        sealed class Tag
        {
            public VisualElement root, pointer;
            public NameTxt name;
            public Color colour = Color.clear;
            public Vector2 at = new(float.NaN, 0);
        }

        const float TagHeight = 44;

        readonly VisualElement layer;
        readonly List<Tag> tags = new();
        int shown = -1;

        public NameTags(VisualElement screen) => layer = screen.Q("tags");

        public void Set(IReadOnlyList<(string name, Vector2 screen01, Color colour)> list)
        {
            Rect area = layer.contentRect;
            int n = list?.Count ?? 0;
            if (!(area.width > 0)) return; // not laid out yet, next frame
            for (int i = 0; i < n; i++)
            {
                if (i == tags.Count)
                {
                    VisualElement e = Files.Add("NameTag", layer);
                    e.usageHints = UsageHints.DynamicTransform;
                    tags.Add(new Tag { root = e, pointer = e.Q("pointer"), name = new NameTxt(Txt.In(e, "name")) });
                }
                Tag tag = tags[i];
                (string name, Vector2 at01, Color colour) = list[i];
                tag.name.Set(name);
                if (tag.colour != colour)
                {
                    tag.colour = colour;
                    tag.pointer.style.color = colour;
                    tag.pointer.MarkDirtyRepaint();
                }
                var to = new Vector2(at01.x * area.width, Mathf.Max(at01.y * area.height, TagHeight)); // a head above the screen keeps its name at the top edge
                if ((to - tag.at).sqrMagnitude < 0.01f) continue;
                tag.at = to;
                tag.root.style.translate = new Translate(to.x, to.y);
            }
            if (n == shown) return;
            shown = n;
            for (int i = 0; i < tags.Count; i++) tags[i].root.EnableInClassList("is-gone", i >= n);
        }
    }
}
