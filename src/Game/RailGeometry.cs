using System.Collections.Generic;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Reads the shape of each Rune Rails track piece from its prefab. Every track has child objects mainsnap1 to
    /// mainsnap4 that Rune Rails itself drives trains along, so new track pieces work without a list of names.
    /// </summary>
    internal static class RailGeometry
    {
        private const int CurveSteps = 6;
        private static readonly Dictionary<int, Vector3[][]> Shapes = new Dictionary<int, Vector3[][]>();
        private static readonly List<Piece> NearbyPieces = new List<Piece>();

        /// <summary>The paths through a track piece in its own space, or null when the object is not a track.</summary>
        public static Vector3[][] Get(int prefabHash)
        {
            if (Shapes.TryGetValue(prefabHash, out Vector3[][] shape)) return shape;
            if (ZNetScene.instance == null) return null;
            GameObject prefab = ZNetScene.instance.GetPrefab(prefabHash);
            return Shapes[prefabHash] = prefab != null ? Read(prefab) : null;
        }

        /// <summary>Prefabs can differ after joining another server.</summary>
        public static void Clear() => Shapes.Clear();

        private static Vector3[][] Read(GameObject prefab)
        {
            if (!prefab.name.StartsWith("railtrack")) return null;
            Vector3? a = Point(prefab, 1), b = Point(prefab, 2), c = Point(prefab, 3), d = Point(prefab, 4);
            if (!a.HasValue || !b.HasValue) return null;

            var straight = new[] { a.Value, b.Value };
            if (prefab.name.StartsWith("railtrackCross") && c.HasValue && d.HasValue)
                return new[] { straight, new[] { c.Value, d.Value } };
            if (prefab.name.StartsWith("railtrackSwitch") && c.HasValue)
                return new[] { straight, d.HasValue ? Curve(a.Value, d.Value, c.Value) : new[] { a.Value, c.Value } };
            if (prefab.name.StartsWith("railtrackTurn") && d.HasValue)
                return new[] { Curve(a.Value, d.Value, b.Value) };
            return new[] { straight };
        }

        private static Vector3? Point(GameObject prefab, int number)
        {
            Transform t = prefab.transform.Find("mainsnap" + number);
            return t != null ? t.localPosition : (Vector3?)null;
        }

        /// <summary>The same quadratic curve Rune Rails moves its carts along.</summary>
        private static Vector3[] Curve(Vector3 from, Vector3 control, Vector3 to)
        {
            var points = new Vector3[CurveSteps + 1];
            for (int i = 0; i <= CurveSteps; i++)
            {
                float t = i / (float)CurveSteps;
                points[i] = (1f - t) * (1f - t) * from + 2f * (1f - t) * t * control + t * t * to;
            }
            return points;
        }

        public static P3 ToP3(Vector3 v) => new P3(v.x, v.y, v.z);

        /// <summary>The way a marker calls "forward": along the track, for the usual way of placing it.</summary>
        public static P3 Forward(Quaternion rotation) => ToP3(rotation * Vector3.forward);

        public static P3[] ToWorld(Vector3[] path, Vector3 position, Quaternion rotation)
        {
            var result = new P3[path.Length];
            for (int i = 0; i < path.Length; i++) result[i] = ToP3(position + rotation * path[i]);
            return result;
        }

        /// <summary>Whether a marker here would count as attached. Looks only at pieces loaded around the player.</summary>
        public static bool IsNearTrack(Vector3 position)
        {
            NearbyPieces.Clear();
            Piece.GetAllPiecesInRadius(position, 14f, NearbyPieces);
            foreach (Piece piece in NearbyPieces)
            {
                var view = piece.GetComponent<ZNetView>();
                if (view == null || !view.IsValid()) continue;
                Vector3[][] shape = Get(view.GetZDO().GetPrefab());
                if (shape == null) continue;
                foreach (Vector3[] path in shape)
                {
                    P3[] world = ToWorld(path, piece.transform.position, piece.transform.rotation);
                    if (Geometry.ClosestOnPath(world, ToP3(position), out _, out _) <= RailMapBuilder.AttachDistance) return true;
                }
            }
            return false;
        }
    }
}
