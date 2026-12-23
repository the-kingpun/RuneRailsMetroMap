using System.Collections.Generic;
using System.Diagnostics;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Goes through every saved object in the world once. This is the live version of what the world file holds, so
    /// tracks built since the last save are included.
    /// </summary>
    internal static class WorldScan
    {
        private static readonly int LineMarkerHash = MapPieces.LineMarkerName.GetStableHashCode();
        private static readonly int StationMarkerHash = MapPieces.StationMarkerName.GetStableHashCode();
        private static readonly int IgnoreMarkerHash = MapPieces.IgnoreMarkerName.GetStableHashCode();

        public static RailMap Run(List<LinePreset> presets, out string message)
        {
            Stopwatch watch = Stopwatch.StartNew();
            var builder = new RailMapBuilder { Physics = RuneRailsSpeed.Read(), StationReach = Settings.StationRadius.Value };
            var lines = new List<LineMarkerInput>();
            var stations = new List<StationInput>();
            var ignore = new List<P3>();
            int tracks = 0;

            foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
            {
                int prefab = zdo.GetPrefab();
                if (prefab == LineMarkerHash)
                {
                    string line = zdo.GetString(LineMarker.LineKey);
                    if (line.Length == 0 && presets.Count > 0) line = presets[0].Name;
                    lines.Add(new LineMarkerInput
                    {
                        Line = line,
                        Position = RailGeometry.ToP3(zdo.GetPosition()),
                        Forward = RailGeometry.Forward(zdo.GetRotation()),
                        Direction = LineMarker.DirectionOf(zdo)
                    });
                }
                else if (prefab == StationMarkerHash)
                {
                    stations.Add(new StationInput
                    {
                        Name = zdo.GetString(StationMarker.NameKey),
                        Major = zdo.GetBool(StationMarker.MajorKey),
                        Position = RailGeometry.ToP3(zdo.GetPosition())
                    });
                }
                else if (prefab == IgnoreMarkerHash)
                {
                    ignore.Add(RailGeometry.ToP3(zdo.GetPosition()));
                }
                else
                {
                    Vector3[][] shape = RailGeometry.Get(prefab);
                    if (shape == null) continue;
                    tracks++;
                    Vector3 position = zdo.GetPosition();
                    Quaternion rotation = zdo.GetRotation();
                    builder.AddPiece(RuneRailsSpeed.KindOf(zdo), System.Array.ConvertAll(shape, path => RailGeometry.ToWorld(path, position, rotation)));
                }
            }

            BuildResult result = builder.Build(presets, lines, stations, ignore);
            message = $"$rrmm_msg_done\n{tracks - result.IgnoredPieces} $rrmm_tracks, {stations.Count} $rrmm_stations";
            // Stations may stand anywhere. The other markers do nothing without a track.
            int loose = result.LooseLineMarkers + result.LooseIgnoreMarkers;
            if (loose > 0) message += $"\n{loose} $rrmm_loose_markers";
            if (result.IgnoredPieces > 0) message += $"\n{result.IgnoredPieces} $rrmm_ignored";
            Plugin.Log.LogInfo($"Rail map: {tracks} tracks, {result.IgnoredPieces} ignored, {lines.Count} line markers, {stations.Count} stations, " +
                               $"{loose} loose markers, {watch.ElapsedMilliseconds} ms.");
            return result.Map;
        }
    }

    /// <summary>Server side list of trains. One entry per train, however many power carts it has.</summary>
    internal static class TrainTracker
    {
        private const float SearchInterval = 10f;
        private const string PowerCart = "RailPowerWagon_bal";
        private static readonly HashSet<int> CartHashes = new HashSet<int>
        {
            PowerCart.GetStableHashCode(), "RailCargoWagon_bal".GetStableHashCode(),
            "RailTableWagon_bal".GetStableHashCode(), "RailPersonelWagon_bal".GetStableHashCode(),
            "RailBalistaWagon_bal".GetStableHashCode()
        };
        private static readonly int PowerCartHash = PowerCart.GetStableHashCode();
        /// <summary>How far the middle of a cart may be from a track and still be on it.</summary>
        private const float OnTrack = 1.5f;
        private static readonly List<ZDO> Carts = new List<ZDO>();
        private static float _timer;

        public static void Reset()
        {
            Carts.Clear();
            _timer = SearchInterval;
        }

        public static void Update(float dt)
        {
            // Finding new carts means looking at every object, so do that rarely. Known carts are read every second.
            _timer += dt;
            if (_timer < SearchInterval || ZDOMan.instance == null) return;
            _timer = 0f;
            Carts.Clear();
            foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
                if (CartHashes.Contains(zdo.GetPrefab())) Carts.Add(zdo);
        }

        private static bool IsIgnored(Vector3 position)
        {
            P3 p = RailGeometry.ToP3(position);
            foreach (P3[] path in MapNetwork.Map.Ignored)
                if (Geometry.ClosestOnPath(path, p, out _, out _) <= OnTrack) return true;
            return false;
        }

        public static List<KeyValuePair<ZDOID, Vector3>> Current()
        {
            // Removed objects are recycled by the game for new ones, so check the type again.
            Carts.RemoveAll(z => !z.IsValid() || !CartHashes.Contains(z.GetPrefab()));
            var inputs = new List<CartInput>(Carts.Count);
            var byInput = new Dictionary<CartInput, ZDO>();
            foreach (ZDO z in Carts)
            {
                var input = new CartInput
                {
                    Id = z.GetString("hl_cart_id"),
                    Front = z.GetString("hl_front_cart_id"),
                    Back = z.GetString("hl_back_cart_id"),
                    ActiveEngine = z.GetString("hl_active_engine_id"),
                    Powered = z.GetPrefab() == PowerCartHash && !IsIgnored(z.GetPosition()),
                    Key = z.m_uid.ToString()
                };
                inputs.Add(input);
                byInput[input] = z;
            }
            var result = new List<KeyValuePair<ZDOID, Vector3>>();
            foreach (CartInput lead in Trains.LeadEngines(inputs))
            {
                ZDO z = byInput[lead];
                result.Add(new KeyValuePair<ZDOID, Vector3>(z.m_uid, z.GetPosition()));
            }
            return result;
        }
    }
}
