using System;
using System.Collections.Generic;

namespace RuneRailsMetroMap.Core
{
    /// <summary>World position. Kept free of Unity types so the graph code can be tested outside the game.</summary>
    public struct P3
    {
        public float X, Y, Z;
        public P3(float x, float y, float z) { X = x; Y = y; Z = z; }

        public static float Distance(P3 a, P3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public static P3 Lerp(P3 a, P3 b, float t) =>
            new P3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    }

    /// <summary>Position on the map (world X and Z).</summary>
    public struct P2
    {
        public float X, Z;
        public P2(float x, float z) { X = x; Z = z; }
    }

    public static class Geometry
    {
        /// <summary>Closest point to <paramref name="p"/> on a path, with its distance along the path.</summary>
        public static float ClosestOnPath(IReadOnlyList<P3> path, P3 p, out P3 closest, out float along)
        {
            float best = float.MaxValue, walked = 0f;
            closest = path[0];
            along = 0f;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                P3 a = path[i], b = path[i + 1];
                float dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
                float len2 = dx * dx + dy * dy + dz * dz;
                float t = len2 < 1e-9f ? 0f : ((p.X - a.X) * dx + (p.Y - a.Y) * dy + (p.Z - a.Z) * dz) / len2;
                t = Math.Max(0f, Math.Min(1f, t));
                P3 c = P3.Lerp(a, b, t);
                float d = P3.Distance(c, p), len = (float)Math.Sqrt(len2);
                if (d < best)
                {
                    best = d;
                    closest = c;
                    along = walked + len * t;
                }
                walked += len;
            }
            return best;
        }

        public static float Length(IReadOnlyList<P3> path)
        {
            float len = 0f;
            for (int i = 0; i + 1 < path.Count; i++) len += P3.Distance(path[i], path[i + 1]);
            return len;
        }

        /// <summary>Douglas-Peucker simplification, so a long straight becomes a single segment.</summary>
        public static List<P2> Simplify(List<P2> pts, float tolerance)
        {
            if (pts.Count < 3) return new List<P2>(pts);
            var keep = new bool[pts.Count];
            keep[0] = keep[pts.Count - 1] = true;
            var stack = new Stack<KeyValuePair<int, int>>();
            stack.Push(new KeyValuePair<int, int>(0, pts.Count - 1));
            while (stack.Count > 0)
            {
                var range = stack.Pop();
                float worst = tolerance;
                int index = -1;
                for (int i = range.Key + 1; i < range.Value; i++)
                {
                    float d = DistanceToSegment(pts[i], pts[range.Key], pts[range.Value]);
                    if (d > worst) { worst = d; index = i; }
                }
                if (index < 0) continue;
                keep[index] = true;
                stack.Push(new KeyValuePair<int, int>(range.Key, index));
                stack.Push(new KeyValuePair<int, int>(index, range.Value));
            }
            var result = new List<P2>();
            for (int i = 0; i < pts.Count; i++) if (keep[i]) result.Add(pts[i]);
            return result;
        }

        public static float DistanceToSegment(P2 p, P2 a, P2 b)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z, len2 = dx * dx + dz * dz;
            float t = len2 < 1e-9f ? 0f : Math.Max(0f, Math.Min(1f, ((p.X - a.X) * dx + (p.Z - a.Z) * dz) / len2));
            float ex = a.X + dx * t - p.X, ez = a.Z + dz * t - p.Z;
            return (float)Math.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>Clips a segment to a rectangle (Liang-Barsky). Returns false when nothing is left.</summary>
        public static bool Clip(ref float x0, ref float y0, ref float x1, ref float y1,
            float xMin, float yMin, float xMax, float yMax)
        {
            float t0 = 0f, t1 = 1f, dx = x1 - x0, dy = y1 - y0;
            if (!ClipEdge(-dx, x0 - xMin, ref t0, ref t1) || !ClipEdge(dx, xMax - x0, ref t0, ref t1) ||
                !ClipEdge(-dy, y0 - yMin, ref t0, ref t1) || !ClipEdge(dy, yMax - y0, ref t0, ref t1)) return false;
            float ox = x0, oy = y0;
            x0 = ox + t0 * dx; y0 = oy + t0 * dy;
            x1 = ox + t1 * dx; y1 = oy + t1 * dy;
            return true;
        }

        private static bool ClipEdge(float p, float q, ref float t0, ref float t1)
        {
            if (Math.Abs(p) < 1e-9f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
    }
}
