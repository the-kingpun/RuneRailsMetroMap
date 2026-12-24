using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>A train that could be called to a station.</summary>
    public sealed class SummonTrain
    {
        /// <summary>The engines that can drive it, one or two.</summary>
        public TripStart[] Engines = new TripStart[0];
        /// <summary>From the middle of the first engine to the middle of every cart, in order. Starts with 0.</summary>
        public float[] Offsets = { 0f };
        public P3[] Carts = new P3[0];
        public bool Running;
        /// <summary>Somebody is aboard, or it is on a trip for somebody.</summary>
        public bool Busy;
        /// <summary>The station marker that it has already been called to.</summary>
        public P3? CalledTo;
    }

    public enum SummonStatus { NoStation, NoTrain, Busy, NoRoom, Here, Coming, Drive, Place }

    /// <summary>Where a cart is put down.</summary>
    public struct CartPlace
    {
        public P3 Position, Heading;
        public string Rail;
        /// <summary>The distance from the start of the piece.</summary>
        public float Along;
        /// <summary>The train drives towards the start of the piece.</summary>
        public bool Back;
    }

    public sealed class SummonPlan
    {
        public SummonStatus Status = SummonStatus.NoStation;
        public int Train = -1, Engine, Line = -1;
        public TrainRoute Route;
        /// <summary>For <see cref="SummonStatus.Place"/>, the new place of every cart, the engine first.</summary>
        public CartPlace[] Places;
    }

    /// <summary>
    /// Calls the nearest train of a line to a station. One that is close drives there from where it is. Any other is put
    /// on the track some way out of the station, where nobody sees it appear, and drives in from there.
    /// </summary>
    public sealed partial class RailMapBuilder
    {
        /// <summary>How far from the station a train is put down, in metres along the track.</summary>
        private const int PlaceDistance = 100, NearestPlace = 20, NearPlace = 40, FarthestPlace = 150;
        /// <summary>A train that is not farther away than this, along the track, drives all the way by itself.</summary>
        private const float DriveDistance = 250f;
        /// <summary>Other carts this close to a track, in metres, are in the way.</summary>
        private const float CartInWay = 2.2f;

        private struct Target { public int Edge, Line; public float Along; }

        /// <param name="place">Where the player, or the Rail Map, is.</param>
        /// <param name="players">Everybody in the world. No train appears in front of them.</param>
        /// <param name="loaded">Whether the game of the player who calls the train takes care of a place.</param>
        public SummonPlan Summon(P3 place, List<MapStation> stations, IList<SummonTrain> trains, IList<P3> players, Func<P3, bool> loaded)
        {
            var plan = new SummonPlan();
            int station = -1;
            for (int i = 0; i < _stationMarkers.Count; i++)
            {
                float d = P3.Distance(_stationMarkers[i], place);
                if (d <= StationReach && (station < 0 || d < P3.Distance(_stationMarkers[station], place))) station = i;
            }
            if (station < 0) return plan;
            P3 marker = _stationMarkers[station];
            plan.Status = SummonStatus.NoTrain;

            List<Target> targets = TargetsAt(station, place);
            if (targets.Count == 0) return plan;
            plan.Line = targets[0].Line;

            var near = new List<KeyValuePair<float, int>>();
            var target = new Target[trains.Count];
            var side = new int[trains.Count];
            var starts = trains.Select(t => t.Engines.Select(StartOf).FirstOrDefault(s => s != null)).ToArray();
            foreach (Target t in targets)
            {
                Dictionary<int, KeyValuePair<float, int>> distances = Distances(t);
                for (int i = 0; i < trains.Count; i++)
                {
                    if (starts[i] == null || near.Exists(n => n.Value == i) || !distances.TryGetValue(starts[i].Step.Edge, out var d)) continue;
                    near.Add(new KeyValuePair<float, int>(d.Key, i));
                    target[i] = t;
                    side[i] = d.Value;
                }
            }
            near.Sort((a, b) => a.Key.CompareTo(b.Key));

            foreach (int i in near.Select(n => n.Value))
            {
                SummonTrain train = trains[i];
                bool coming = train.CalledTo.HasValue && P3.Distance(train.CalledTo.Value, marker) < 1f;
                if (!coming && (train.Busy || !train.Engines.Any(e => P3.Distance(e.Position, marker) <= StationReach))) continue;
                plan.Status = coming ? SummonStatus.Coming : SummonStatus.Here;
                plan.Train = i;
                plan.Line = target[i].Line;
                return plan;
            }

            foreach (var n in near)
            {
                SummonTrain train = trains[n.Value];
                if (train.Busy)
                {
                    if (plan.Status == SummonStatus.NoTrain) plan.Status = SummonStatus.Busy;
                    continue;
                }
                if (n.Key <= DriveDistance && train.Carts.All(loaded))
                {
                    Trip trip = Plan(train.Engines, station, stations);
                    if (trip.Status == TripStatus.Ok && trip.Route.Legs.Count == 1)
                    {
                        plan.Status = SummonStatus.Drive;
                        plan.Engine = trip.Engine;
                        plan.Line = trip.OwnLine;
                        plan.Route = trip.Route;
                    }
                }
                if (plan.Route == null)
                {
                    var others = trains.Where(t => t != train).SelectMany(t => t.Carts).ToList();
                    Target t = target[n.Value];
                    // From the side where the train really is, when there is room.
                    if (PutDown(plan, train, t, side[n.Value], others, players, loaded) || PutDown(plan, train, t, 1 - side[n.Value], others, players, loaded))
                    {
                        plan.Status = SummonStatus.Place;
                        plan.Engine = 0;
                        plan.Line = t.Line;
                    }
                }
                if (plan.Route == null)
                {
                    plan.Status = SummonStatus.NoRoom;
                    continue;
                }
                plan.Train = n.Value;
                plan.Route.Station = stations[station].Name;
                plan.Route.Marker = marker;
                plan.Route.Reach = StationReach;
                plan.Route.Final = "";
                plan.Route.Halt = true;
                return plan;
            }
            return plan;
        }

        /// <summary>
        /// The places where a train can stop at a station, on the lines of the track that is closest to the player. That
        /// track itself comes first.
        /// </summary>
        private List<Target> TargetsAt(int station, P3 place)
        {
            P3 marker = _stationMarkers[station];
            int closest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < _edges.Count; i++)
            {
                Edge e = _edges[i];
                if (P3.Distance(e.Path[0], marker) - e.Length > StationReach || Geometry.ClosestOnPath(e.Path, marker, out _, out _) > StationReach) continue;
                float d = Geometry.ClosestOnPath(e.Path, place, out _, out _);
                if (d >= best || !_spots[station].Exists(s => HasColor(e.Section, s.Color))) continue;
                best = d;
                closest = e.Section;
            }
            if (closest < 0) return new List<Target>();
            return _spots[station].Where(s => HasColor(closest, s.Color))
                .OrderBy(s => s.Section == closest ? 0 : 1)
                .Select(s =>
                {
                    Goal goal = GoalAt(s, marker, out int edge);
                    return new Target { Edge = edge, Along = goal.Along, Line = s.Color };
                }).ToList();
        }

        /// <summary>
        /// How far every edge of a line is from a place on it, along the track, and on which side of it: 0 for the start of
        /// the piece and 1 for its end.
        /// </summary>
        private Dictionary<int, KeyValuePair<float, int>> Distances(Target from)
        {
            var result = new Dictionary<int, KeyValuePair<float, int>> { [from.Edge] = new KeyValuePair<float, int>(0f, 0) };
            var open = new SortedSet<(float Distance, int Order, int Node, int Side)>();
            var seen = new HashSet<int>();
            int order = 0;
            Edge first = _edges[from.Edge];
            open.Add((from.Along, order++, first.A, 0));
            open.Add((first.Length - from.Along, order++, first.B, 1));
            while (open.Count > 0)
            {
                var at = open.Min;
                open.Remove(at);
                if (!seen.Add(at.Node)) continue;
                foreach (int i in _nodeEdges[at.Node])
                {
                    Edge e = _edges[i];
                    if (!HasColor(e.Section, from.Line)) continue;
                    if (!result.ContainsKey(i)) result[i] = new KeyValuePair<float, int>(at.Distance, at.Side);
                    open.Add((at.Distance + e.Length, order++, e.A == at.Node ? e.B : e.A, at.Side));
                }
            }
            return result;
        }

        /// <summary>A place on the track that leads away from the station.</summary>
        private struct Sample { public int Index; public float Along; public P3 Point; public bool Free, Clear; public float Player; }

        private bool PutDown(SummonPlan plan, SummonTrain train, Target target, int side, List<P3> others, IList<P3> players, Func<P3, bool> loaded)
        {
            TripStart engine = train.Engines[0];
            Edge goal = _edges[target.Edge];
            float room = (side == 0 ? target.Along : goal.Length - target.Along), most = FarthestPlace + engine.Behind + 3f;
            List<Step> best = null;
            int bestAt = 0;
            float bestScore = float.MaxValue;

            // Away from the station first, one way after the other where the line forks.
            var path = new List<Step> { new Step(target.Edge, side == 0) };
            var used = new HashSet<int> { goal.Piece };
            int budget = 600, tries = 24;
            void Go(float length)
            {
                bool more = false;
                if (length < most && --budget > 0)
                    foreach (Step next in Next(path[path.Count - 1]))
                    {
                        Edge e = _edges[next.Edge];
                        if (!HasColor(e.Section, target.Line)) continue;
                        bool added = used.Add(e.Piece);
                        // A marker can cut a piece in two.
                        if (!added && e.Piece != _edges[path[path.Count - 1].Edge].Piece) continue;
                        more = true;
                        path.Add(next);
                        Go(length + e.Length);
                        path.RemoveAt(path.Count - 1);
                        if (added) used.Remove(e.Piece);
                    }
                if (more || --tries < 0) return;
                int at = Rate(Samples(path, room, others, players, loaded), engine, out float score);
                if (score >= bestScore) return;
                bestScore = score;
                bestAt = at;
                best = new List<Step>(path);
            }
            Go(room);
            if (best == null) return false;

            List<Sample> samples = Samples(best, room, others, players, loaded);
            plan.Places = train.Offsets.Select(o =>
            {
                PlaceAt(best, room, bestAt + o, out int index, out float along, out P3 point);
                Edge e = _edges[best[index].Edge];
                P3 d = DirectionAt(e, along);
                // The way out is the way in, backwards.
                bool back = !best[index].Back;
                return new CartPlace { Position = point, Heading = back ? new P3(-d.X, -d.Y, -d.Z) : d, Rail = e.Info.Id, Along = along, Back = back };
            }).ToArray();

            List<Step> way = best.Take(samples[bestAt].Index + 1).Reverse().Select(s => s.Reverse).ToList();
            int last = way.Count - 1;
            float stop = way[last].Back ? goal.Length - target.Along : target.Along;
            while (last > 0 && _edges[way[last].Edge].Info.KeepClear) stop = _edges[way[--last].Edge].Length / 2f;
            plan.Route = new TrainRoute();
            plan.Route.Legs.Add(LegOf(way, last, stop, false));
            return true;
        }

        /// <param name="room">How much of the first edge lies on the way out.</param>
        private void PlaceAt(List<Step> path, float room, float distance, out int index, out float along, out P3 point)
        {
            float from = room - _edges[path[0].Edge].Length;
            for (index = 0; index < path.Count - 1 && from + _edges[path[index].Edge].Length < distance; index++) from += _edges[path[index].Edge].Length;
            Edge e = _edges[path[index].Edge];
            float into = Math.Max(0f, Math.Min(e.Length, distance - from));
            along = path[index].Back ? e.Length - into : into;
            point = PointAt(e.Path, along, out _);
        }

        /// <summary>One for every metre.</summary>
        private List<Sample> Samples(List<Step> path, float room, List<P3> others, IList<P3> players, Func<P3, bool> loaded)
        {
            float length = room + path.Skip(1).Sum(s => _edges[s.Edge].Length);
            var samples = new List<Sample>();
            for (int d = 0; d <= length && d <= FarthestPlace + 200; d++)
            {
                PlaceAt(path, room, d, out int index, out float along, out P3 point);
                samples.Add(new Sample
                {
                    Index = index, Along = along, Point = point,
                    Clear = !others.Exists(o => P3.Distance(o, point) < CartInWay),
                    Free = !_edges[path[index].Edge].Info.KeepClear && loaded(point),
                    Player = players.Count == 0 ? float.MaxValue : players.Min(p => P3.Distance(p, point))
                });
            }
            return samples;
        }

        /// <summary>The best distance for the engine, and how good it is. Lower is better.</summary>
        private static int Rate(List<Sample> samples, TripStart engine, out float score)
        {
            score = float.MaxValue;
            int best = 0;
            int end = samples.FindIndex(s => !s.Clear);
            if (end < 0) end = samples.Count;
            int before = (int)Math.Ceiling(engine.Half + EndMargin), behind = (int)Math.Ceiling(engine.Behind + EndMargin);
            for (int d = NearestPlace; d <= FarthestPlace && d + behind < end; d++)
            {
                float player = float.MaxValue;
                bool free = true;
                for (int i = Math.Max(0, d - before); i <= d + behind && free; i++)
                {
                    free = samples[i].Free;
                    player = Math.Min(player, samples[i].Player);
                }
                // Out of sight if possible, and never on top of someone.
                if (!free || player < 12f) continue;
                float s = Math.Abs(d - PlaceDistance) + (player >= 60f ? 0f : player >= 30f ? 1000f : 2000f) + (d < NearPlace ? 500f : 0f);
                if (s >= score) continue;
                score = s;
                best = d;
            }
            return best;
        }
    }
}
