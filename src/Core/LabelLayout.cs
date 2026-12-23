using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    public struct Box
    {
        public float X0, Y0, X1, Y1;
        public Box(float x0, float y0, float x1, float y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        public bool Overlaps(Box o) => X0 < o.X1 && o.X0 < X1 && Y0 < o.Y1 && o.Y0 < Y1;
        public bool Contains(Box o) => o.X0 >= X0 && o.X1 <= X1 && o.Y0 >= Y0 && o.Y1 <= Y1;
        public Box With(Box o) => new Box(Math.Min(X0, o.X0), Math.Min(Y0, o.Y0), Math.Max(X1, o.X1), Math.Max(Y1, o.Y1));
        public float CenterX => (X0 + X1) / 2f;
        public float CenterY => (Y0 + Y1) / 2f;
    }

    /// <summary>A station icon on the map and the size of its name. Up is positive Y.</summary>
    public sealed class LabelItem
    {
        public float X, Y;
        /// <summary>Half the size of the icon.</summary>
        public float Icon;
        /// <summary>Space for the line colors to the right of the icon.</summary>
        public float Extra;
        /// <summary>Size of the name. A width of 0 means no name, only an icon that names must not cover.</summary>
        public float Width, Height;
        public bool Major;

        /// <summary>Result: whether there was room for the name, and where it goes.</summary>
        public bool Shown;
        public Box Label;

        public Box IconBox => new Box(X - Icon, Y - Icon, X + Icon + Extra, Y + Icon);
    }

    /// <summary>A line from a crowd of stations to its names, for names that could not go next to it.</summary>
    public struct LabelLeader
    {
        /// <summary>One of the stations that the names belong to.</summary>
        public LabelItem Item;
        public float FromX, FromY, ToX, ToY;
    }

    /// <summary>
    /// Finds a place for every station name so that names cover neither each other nor a station. Stations that sit on
    /// top of each other get one list, with a name per row from north to south.
    /// </summary>
    public static class LabelLayout
    {
        /// <summary>How many rows up or down a name may move before it is left out.</summary>
        private const int MaxRows = 12;
        /// <summary>A crowd covers at most this many icons across, so a dense line does not become one long list.</summary>
        private const float MaxCrowd = 3f;

        private sealed class Crowd
        {
            public readonly List<LabelItem> Items = new List<LabelItem>();
            public Box Icons;
            public float Width, Height;
            public bool Major;

            public Crowd(IEnumerable<LabelItem> items)
            {
                Items.AddRange(items.OrderByDescending(i => i.Y).ThenBy(i => i.X));
                Icons = Items[0].IconBox;
                foreach (LabelItem i in Items)
                {
                    Icons = Icons.With(i.IconBox);
                    Width = Math.Max(Width, i.Width);
                    Height += i.Height;
                    Major |= i.Major;
                }
            }
        }

        /// <param name="area">Names stay inside this box. Null for no limit.</param>
        public static List<LabelLeader> Arrange(IList<LabelItem> items, Box? area)
        {
            var leaders = new List<LabelLeader>();
            var taken = new List<Box>();
            foreach (LabelItem i in items)
            {
                i.Shown = false;
                taken.Add(i.IconBox);
            }
            foreach (Crowd crowd in Crowds(items).OrderByDescending(c => c.Major).ThenByDescending(c => c.Items.Count)
                         .ThenByDescending(c => c.Icons.CenterY).ThenBy(c => c.Icons.CenterX))
            {
                if (Place(crowd, taken, area, leaders) || crowd.Items.Count == 1) continue;
                // No room for the whole list. Perhaps for some of the names.
                foreach (LabelItem i in crowd.Items.OrderByDescending(i => i.Major))
                    Place(new Crowd(new[] { i }), taken, area, leaders);
            }
            return leaders;
        }

        private static List<Crowd> Crowds(IList<LabelItem> items)
        {
            var groups = new List<KeyValuePair<Box, List<LabelItem>>>();
            foreach (LabelItem item in items.Where(i => i.Width > 0f).OrderBy(i => i.X).ThenBy(i => i.Y))
            {
                int found = -1;
                for (int g = 0; g < groups.Count && found < 0; g++)
                {
                    Box all = groups[g].Key.With(item.IconBox);
                    float limit = item.Icon * 2f * MaxCrowd;
                    if (all.X1 - all.X0 > limit || all.Y1 - all.Y0 > limit) continue;
                    if (groups[g].Value.Any(o => o.IconBox.Overlaps(item.IconBox))) found = g;
                }
                if (found < 0) groups.Add(new KeyValuePair<Box, List<LabelItem>>(item.IconBox, new List<LabelItem> { item }));
                else
                {
                    groups[found].Value.Add(item);
                    groups[found] = new KeyValuePair<Box, List<LabelItem>>(groups[found].Key.With(item.IconBox), groups[found].Value);
                }
            }
            return groups.ConvertAll(g => new Crowd(g.Value));
        }

        private static bool Place(Crowd crowd, List<Box> taken, Box? area, List<LabelLeader> leaders)
        {
            Box icons = crowd.Icons;
            float row = crowd.Height / crowd.Items.Count, half = crowd.Height / 2f, gap = crowd.Items[0].Icon * 0.2f;
            float reachX = crowd.Width + gap + row * 2f, reachY = crowd.Height + row * (MaxRows + 1);
            var reach = new Box(icons.X0 - reachX, icons.Y0 - reachY, icons.X1 + reachX, icons.Y1 + reachY);
            List<Box> near = taken.FindAll(b => b.Overlaps(reach));

            // Side: 1 for names to the right of the stations, -1 to the left, 0 above or below.
            bool Try(int side, float x0, float middle, bool leader)
            {
                if (area.HasValue)
                {
                    // Slide along the station rather than give up at the edge.
                    if (side == 0) x0 = Math.Max(area.Value.X0, Math.Min(x0, area.Value.X1 - crowd.Width));
                    else middle = Math.Max(area.Value.Y0 + half, Math.Min(middle, area.Value.Y1 - half));
                }
                var box = new Box(x0, middle - half, x0 + crowd.Width, middle + half);
                if (area.HasValue && !area.Value.Contains(box) || near.Any(box.Overlaps)) return false;
                float top = box.Y1;
                foreach (LabelItem i in crowd.Items)
                {
                    float x = side > 0 ? x0 : side < 0 ? box.X1 - i.Width : box.CenterX - i.Width / 2f;
                    i.Label = new Box(x, top - i.Height, x + i.Width, top);
                    i.Shown = true;
                    top -= i.Height;
                }
                taken.Add(box);
                if (leader)
                    leaders.Add(new LabelLeader
                    {
                        Item = crowd.Items[0], FromX = icons.CenterX, FromY = icons.CenterY,
                        ToX = side > 0 ? box.X0 : box.X1, ToY = Math.Max(box.Y0 + row / 2f, Math.Min(icons.CenterY, box.Y1 - row / 2f))
                    });
                return true;
            }

            float right = icons.X1 + gap, left = icons.X0 - gap - crowd.Width, center = icons.CenterX - crowd.Width / 2f;
            if (Try(1, right, icons.CenterY, false) || Try(-1, left, icons.CenterY, false) ||
                Try(0, center, icons.Y0 - gap - half, false) || Try(0, center, icons.Y1 + gap + half, false)) return true;
            // Then further up and down on both sides, with some space for the line back to the station.
            for (int step = 1; step <= MaxRows * 2; step++)
            foreach (int way in new[] { -1, 1 })
            {
                float middle = icons.CenterY + way * step * row / 2f;
                if (Try(1, right + row, middle, true) || Try(-1, left - row, middle, true)) return true;
            }
            return false;
        }
    }
}
