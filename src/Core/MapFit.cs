using System;
using System.Collections.Generic;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Something at a world position that takes a fixed space on the board, such as an icon with its name.</summary>
    public struct FitItem
    {
        public float X, Z;
        /// <summary>Space needed around the position, in board units.</summary>
        public float Left, Right, Down, Up;

        public FitItem(P2 position, float left, float right, float down, float up)
        {
            X = position.X; Z = position.Z; Left = left; Right = right; Down = down; Up = up;
        }
    }

    /// <summary>
    /// Finds the largest scale at which everything is inside the frame. Names keep their size while the network
    /// scales, so this cannot be read off the bounds of the network alone.
    /// </summary>
    public static class MapFit
    {
        /// <summary>Board position = world position * scale + offset, with 0,0 in the middle of the frame.</summary>
        public static void Solve(List<FitItem> items, float width, float height, float maxScale,
            out float scale, out float offsetX, out float offsetZ)
        {
            float low = 0f, high = maxScale;
            if (!Fits(items, high, width, height))
            {
                for (int i = 0; i < 40; i++)
                {
                    float middle = (low + high) / 2f;
                    if (Fits(items, middle, width, height)) low = middle; else high = middle;
                }
                high = low;
            }
            scale = high;
            Extent(items, scale, out float x0, out float x1, out float z0, out float z1);
            offsetX = -(x0 + x1) / 2f;
            offsetZ = -(z0 + z1) / 2f;
        }

        /// <summary>
        /// Like <see cref="Solve"/>, but names may also go below their station when that makes the map larger. A long
        /// name beside the outermost station would otherwise squeeze everything else.
        /// </summary>
        /// <param name="beside">The named stations with the name on the right.</param>
        /// <param name="below">The same stations with the name underneath.</param>
        /// <param name="others">Everything else that has to fit.</param>
        /// <returns>For each station, whether its name goes below.</returns>
        public static bool[] Arrange(List<FitItem> beside, List<FitItem> below, List<FitItem> others, float width,
            float height, float maxScale, out float scale, out float offsetX, out float offsetZ)
        {
            const float worthwhile = 1.03f;
            var moved = new bool[beside.Count];
            var items = new List<FitItem>(beside);
            items.AddRange(others);
            Solve(items, width, height, maxScale, out scale, out offsetX, out offsetZ);
            while (true)
            {
                int last = -1;
                for (int i = 0; i < moved.Length; i++)
                    if (!moved[i] && (last < 0 || Edge(items[i], scale) > Edge(items[last], scale))) last = i;
                if (last < 0) return moved;
                items[last] = below[last];
                Solve(items, width, height, maxScale, out float s, out float x, out float z);
                if (s < scale * worthwhile) return moved;
                moved[last] = true;
                scale = s; offsetX = x; offsetZ = z;
            }
        }

        private static float Edge(FitItem item, float scale) => item.X * scale + item.Right;

        private static bool Fits(List<FitItem> items, float scale, float width, float height)
        {
            Extent(items, scale, out float x0, out float x1, out float z0, out float z1);
            return x1 - x0 <= width && z1 - z0 <= height;
        }

        private static void Extent(List<FitItem> items, float scale, out float x0, out float x1, out float z0, out float z1)
        {
            x0 = z0 = float.MaxValue;
            x1 = z1 = float.MinValue;
            foreach (FitItem i in items)
            {
                x0 = Math.Min(x0, i.X * scale - i.Left);
                x1 = Math.Max(x1, i.X * scale + i.Right);
                z0 = Math.Min(z0, i.Z * scale - i.Down);
                z1 = Math.Max(z1, i.Z * scale + i.Up);
            }
            if (items.Count == 0) x0 = x1 = z0 = z1 = 0f;
        }
    }
}
