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
            Read(presets, out BuildResult result, out int tracks, out int lines);
            message = $"$rrmm_msg_done\n{tracks - result.IgnoredPieces} $rrmm_tracks, {result.Map.Stations.Count} $rrmm_stations";
            // Stations may stand anywhere. The other markers do nothing without a track.
            int loose = result.LooseLineMarkers + result.LooseIgnoreMarkers;
            if (loose > 0) message += $"\n{loose} $rrmm_loose_markers";
            if (result.IgnoredPieces > 0) message += $"\n{result.IgnoredPieces} $rrmm_ignored";
            Plugin.Log.LogInfo($"Rail map: {tracks} tracks, {result.IgnoredPieces} ignored, {lines} line markers, {result.Map.Stations.Count} stations, " +
                               $"{loose} loose markers, {watch.ElapsedMilliseconds} ms.");
            return result.Map;
        }

        /// <summary>Finds the way for the best of several trains on the tracks as they are now.</summary>
        /// <param name="x">Where the player's map shows the station.</param>
        public static Trip Plan(List<LinePreset> presets, string station, float x, float z, List<IList<TripStart>> trains, int changes, out RailMap map)
        {
            Stopwatch watch = Stopwatch.StartNew();
            RailMapBuilder builder = Read(presets, out BuildResult result, out _, out _);
            map = result.Map;
            int target = map.Stations.IndexOf(map.FindStation(x, z, station));
            Trip trip = target >= 0 ? builder.Choose(trains, target, map.Stations, changes) : new Trip();
            Plugin.Log.LogInfo($"Trip to {station}: {trip.Status}, {trains.Count} trains, {watch.ElapsedMilliseconds} ms.");
            return trip;
        }

        /// <summary>Picks the train that comes when a player calls one, see <see cref="RailMapBuilder.Summon"/>.</summary>
        public static SummonPlan Summon(List<LinePreset> presets, P3 place, List<SummonTrain> trains, List<P3> players, System.Func<P3, bool> loaded, out RailMap map)
        {
            Stopwatch watch = Stopwatch.StartNew();
            RailMapBuilder builder = Read(presets, out BuildResult result, out _, out _);
            map = result.Map;
            SummonPlan plan = builder.Summon(place, map.Stations, trains, players, loaded);
            Plugin.Log.LogInfo($"Call for a train: {plan.Status}, {trains.Count} trains, {watch.ElapsedMilliseconds} ms.");
            return plan;
        }

        private static RailMapBuilder Read(List<LinePreset> presets, out BuildResult result, out int tracks, out int lineMarkers)
        {
            var builder = new RailMapBuilder { Physics = RuneRailsSpeed.Read(), StationReach = Settings.StationRadius.Value };
            var lines = new List<LineMarkerInput>();
            var stations = new List<StationInput>();
            var ignore = new List<P3>();
            tracks = 0;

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
                    builder.AddPiece(RuneRailsSpeed.KindOf(zdo), TrackInfo.Of(zdo), System.Array.ConvertAll(shape, path => RailGeometry.ToWorld(path, position, rotation)));
                }
            }

            lineMarkers = lines.Count;
            result = builder.Build(presets, lines, stations, ignore);
            return builder;
        }
    }

    /// <summary>What trips need to know about a track piece. Rune Rails saves all of it with the piece.</summary>
    internal static class TrackInfo
    {
        private sealed class Kind { public bool Switch, Control, Signal, KeepClear; }

        private static readonly int IdKey = "hl_rail_id".GetStableHashCode(), DirectionKey = "hl_rail_switch_direction".GetStableHashCode(),
            StopKey = "hl_rail_stop_mode".GetStableHashCode(), ForcedStopKey = "hl_rail_forced_stop".GetStableHashCode();
        private static readonly int[] NeighborKeys = System.Array.ConvertAll(new[] { "a", "b", "c", "d" }, n => ("hl_neighbor_" + n).GetStableHashCode());
        private static readonly Dictionary<int, Kind> Kinds = new Dictionary<int, Kind>();

        public static void Clear() => Kinds.Clear();

        public static PieceInfo Of(ZDO zdo)
        {
            int prefab = zdo.GetPrefab();
            if (!Kinds.TryGetValue(prefab, out Kind kind)) Kinds[prefab] = kind = Read(ZNetScene.instance.GetPrefab(prefab));
            // Signals save what they show at the moment in the same place.
            bool stops = zdo.GetInt(StopKey, zdo.GetBool(ForcedStopKey) ? 1 : 0) != 0, stop = kind.Signal || kind.Control && stops;
            return new PieceInfo
            {
                Id = zdo.GetString(IdKey), Switch = kind.Switch, KeepClear = kind.KeepClear,
                Branch = kind.Switch && zdo.GetInt(DirectionKey) == 1 ? 1 : 0,
                Stop = !stop ? StopKind.None : kind.Signal ? StopKind.Signal : StopKind.Stop, Off = !stops,
                Neighbors = System.Array.FindAll(System.Array.ConvertAll(NeighborKeys, k => zdo.GetString(k)), n => n.Length > 0)
            };
        }

        private static Kind Read(GameObject prefab)
        {
            Component rail = prefab.GetComponent("BCSRailPiece");
            var kind = new Kind { Switch = prefab.name.StartsWith("railtrackSwitch"), Signal = prefab.GetComponent("BCSRailSignalStopReceiver") != null };
            string type = RuneRailsSpeed.Field(rail, "m_pieceType")?.ToString();
            kind.Control = RuneRailsSpeed.Field(rail, "m_isControlRail") is true;
            kind.KeepClear = kind.Switch || type == "Crossroad" || type == "Jump" || type == "Drawbridge";
            return kind;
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
            if (_timer >= SearchInterval && ZDOMan.instance != null) Search();
        }

        private static void Search()
        {
            _timer = 0f;
            Carts.Clear();
            foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
                if (CartHashes.Contains(zdo.GetPrefab())) Carts.Add(zdo);
        }

        /// <summary>Every cart in the world, as of now.</summary>
        public static List<ZDO> All()
        {
            Search();
            return Carts;
        }

        public static bool IsEngine(ZDO cart) => cart.GetPrefab() == PowerCartHash;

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
