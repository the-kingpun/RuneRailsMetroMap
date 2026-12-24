using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    public enum StopKind { None, Stop, Signal }

    /// <summary>What a trip needs to know about a track piece, besides its shape.</summary>
    public sealed class PieceInfo
    {
        /// <summary>The name that Rune Rails gives the piece.</summary>
        public string Id = "";
        public bool Switch;
        /// <summary>The path that a switch is set to at the moment.</summary>
        public int Branch;
        public StopKind Stop;
        /// <summary>A signal that lets trains pass at the moment.</summary>
        public bool Off;
        /// <summary>Trains should not come to a halt here.</summary>
        public bool KeepClear;
        /// <summary>The pieces that Rune Rails has joined to this one.</summary>
        public string[] Neighbors = new string[0];
    }

    /// <summary>An engine at one end of a standing train.</summary>
    public sealed class TripStart
    {
        public string Rail;
        public P3 Position;
        /// <summary>The way it drives off when it pulls its carts.</summary>
        public P3 Heading;
        /// <summary>From the middle of the engine to the far end of the train, and to its own end, in metres.</summary>
        public float Behind, Half;
    }

    public enum TripStatus { Ok, AlreadyThere, Transfer, TransferHere, NoRoute }

    public sealed class Trip
    {
        public TripStatus Status = TripStatus.NoRoute;
        /// <summary>To the station, or to the one where the player has to change trains.</summary>
        public TrainRoute Route;
        /// <summary>Which of the trains goes, and which of its engines has to drive.</summary>
        public int Train, Engine;
        /// <summary>The line that the train drives on, or -1 for track without a line.</summary>
        public int OwnLine = -1;
        /// <summary>How often the player has to change trains.</summary>
        public int Changes;
        /// <summary>Where to change trains, as an index into the map's stations.</summary>
        public int Station = -1;
        /// <summary>The line to change to, or -1 for track without a line.</summary>
        public int Line = -1;
    }

    /// <summary>
    /// Finds the way for a train that is sent to a station. It stays on its line, and goes to a station where the player can
    /// change trains when the way leads over another line. Where the way on needs it, the train
    /// runs past a switch, stops, and goes back over the other branch.
    /// </summary>
    public sealed partial class RailMapBuilder
    {
        /// <summary>A reversal is worth a detour of this many metres.</summary>
        private const float ReversalCost = 100f;
        /// <summary>Space between a switch and the end of a train that waits beside it, in metres.</summary>
        private const float SwitchMargin = 1f;
        private const float EndMargin = 0.5f;

        /// <summary>An edge and the way it is driven along.</summary>
        private struct Step
        {
            public int Edge;
            public bool Back;
            public Step(int edge, bool back) { Edge = edge; Back = back; }
            public Step Reverse => new Step(Edge, !Back);
        }

        /// <summary>A place where the train stops to go back.</summary>
        private sealed class Turn
        {
            /// <summary>The track beyond the switch. The engine stops on the edge at an index, this far into it.</summary>
            public List<Step> Out;
            public int Index;
            public float Along;
        }

        private sealed class Visit : IComparable<Visit>
        {
            public Step Step;
            public bool Push;
            /// <summary>Metres, with reversals, up to the start of the edge.</summary>
            public float Cost;
            public int Order;
            public Visit From;
            public Turn Turn;
            /// <summary>Where the engine stands on its first edge.</summary>
            public float Start;
            /// <summary>Carts already stand on this much of the track ahead, so its switches cannot move.</summary>
            public float Occupied;
            public int CompareTo(Visit o)
            {
                int c = Cost.CompareTo(o.Cost);
                return c != 0 ? c : Order.CompareTo(o.Order);
            }
        }

        private struct Goal { public int Station; public float Along; }

        private sealed class Reached { public Visit Visit; public float Along, Cost; public int Engine; }

        /// <summary>
        /// Picks the train that brings the player to a station with the fewest changes. Call after <see cref="Build"/>.
        /// </summary>
        /// <param name="trains">The engines of every train that could go. Of trains that are equally good, the first is taken.</param>
        /// <param name="most">The most changes that are allowed.</param>
        public Trip Choose(IList<IList<TripStart>> trains, int station, List<MapStation> stations, int most = int.MaxValue)
        {
            Trip best = null, other = null;
            for (int i = 0; i < trains.Count; i++)
            {
                Trip trip = Plan(trains[i], station, stations);
                trip.Train = i;
                if (trip.Status == TripStatus.AlreadyThere && i == 0) return trip;
                if (trip.Route == null)
                {
                    // To know which train is missing says more than that there is no way.
                    if (other == null || other.Status == TripStatus.NoRoute || trip.Status == TripStatus.TransferHere && other.Status != TripStatus.TransferHere) other = trip;
                }
                else if (trip.Changes <= most && (best == null || trip.Changes < best.Changes)) best = trip;
            }
            return best ?? other ?? new Trip();
        }

        /// <param name="engines">The engines that can drive the train, one or two.</param>
        /// <param name="station">Index into the stations of the map.</param>
        public Trip Plan(IList<TripStart> engines, int station, List<MapStation> stations)
        {
            var starts = engines.Select(StartOf).ToArray();
            var trip = new Trip();
            int first = Array.FindIndex(starts, s => s != null);
            if (first < 0) return trip;
            bool near = engines.Any(e => P3.Distance(e.Position, _stationMarkers[station]) <= StationReach);

            List<int> lines = _sections[_edges[starts[first].Step.Edge].Section].Colors.ToList();
            if (lines.Count == 0) lines.Add(-1);
            var reached = new Dictionary<int, Reached>[lines.Count];
            Reached best = null;
            int bestLine = -1;
            for (int l = 0; l < lines.Count; l++)
            {
                reached[l] = new Dictionary<int, Reached>();
                Dictionary<int, List<Goal>> goals = GoalsOn(lines[l]);
                if (near && _spots[station].Exists(s => s.Color == lines[l]))
                {
                    trip.Status = TripStatus.AlreadyThere;
                    return trip;
                }
                for (int e = 0; e < starts.Length; e++)
                    if (starts[e] != null) Explore(starts[e], engines[e], e, lines[l], goals, reached[l]);
                if (reached[l].TryGetValue(station, out Reached r) && (best == null || r.Cost < best.Cost))
                {
                    best = r;
                    bestLine = lines[l];
                }
            }
            if (best != null)
            {
                Send(trip, best, bestLine, engines, station, station, stations);
                return trip;
            }

            var firsts = new List<KeyValuePair<int, float>>();
            for (int l = 0; l < lines.Count; l++)
                foreach (var r in reached[l]) firsts.Add(new KeyValuePair<int, float>(r.Key, r.Value.Cost));
            // The station the train is at comes first.
            var here = new HashSet<int>(Enumerable.Range(0, stations.Count).Where(i =>
                engines.Any(e => P3.Distance(e.Position, _stationMarkers[i]) <= StationReach) && _spots[i].Exists(s => lines.Contains(s.Color))));
            firsts.AddRange(here.Select(i => new KeyValuePair<int, float>(i, float.MinValue)));
            FindTransfer(trip, firsts.OrderBy(f => f.Value).Select(f => f.Key).Distinct().ToList(), lines, station);
            if (trip.Status != TripStatus.Transfer) return trip;
            if (here.Contains(trip.Station))
            {
                trip.Status = TripStatus.TransferHere;
                return trip;
            }
            for (int l = 0; l < lines.Count; l++)
                if (reached[l].TryGetValue(trip.Station, out Reached r) && (best == null || r.Cost < best.Cost))
                {
                    best = r;
                    bestLine = lines[l];
                }
            Send(trip, best, bestLine, engines, trip.Station, station, stations);
            trip.Status = TripStatus.Transfer;
            return trip;
        }

        private void Send(Trip trip, Reached goal, int line, IList<TripStart> engines, int station, int final, List<MapStation> stations)
        {
            trip.Status = TripStatus.Ok;
            trip.Engine = goal.Engine;
            trip.OwnLine = line;
            trip.Route = RouteOf(goal, engines[goal.Engine]);
            trip.Route.Station = stations[station].Name;
            trip.Route.Marker = _stationMarkers[station];
            trip.Route.Reach = StationReach;
            trip.Route.Final = stations[final].Name;
            trip.Route.FinalPosition = stations[final].Position;
            trip.Route.Changes = trip.Changes;
        }

        private Dictionary<long, int> _networks;

        /// <summary>Fewest changes first, and of those the one at the nearest station.</summary>
        private void FindTransfer(Trip trip, List<int> firsts, List<int> lines, int target)
        {
            Dictionary<long, int> networks = _networks ?? (_networks = Networks());
            var seen = new HashSet<int>();
            // A network is all connected track of one line. The next two numbers are the first change on the way there, and the
            // last one counts the changes.
            var open = new Queue<int[]>();
            void Enter(int station, int from, int line, int changes)
            {
                foreach (Spot s in _spots[station])
                {
                    if (from < 0 && lines.Contains(s.Color)) continue;
                    int network = networks[Key(s.Section, s.Color)];
                    if (seen.Add(network)) open.Enqueue(new[] { network, from < 0 ? station : from, from < 0 ? s.Color : line, changes });
                }
            }
            foreach (int station in firsts) Enter(station, -1, -1, 1);
            while (open.Count > 0)
            {
                int[] at = open.Dequeue();
                for (int i = 0; i < _spots.Length; i++)
                {
                    if (!_spots[i].Exists(s => networks[Key(s.Section, s.Color)] == at[0])) continue;
                    if (i == target)
                    {
                        trip.Status = TripStatus.Transfer;
                        trip.Station = at[1];
                        trip.Line = at[2];
                        trip.Changes = at[3];
                        return;
                    }
                    Enter(i, at[1], at[2], at[3] + 1);
                }
            }
        }

        private static long Key(int section, int color) => ((long)section << 16) + color + 1;

        /// <summary>Numbers the connected parts of every line.</summary>
        private Dictionary<long, int> Networks()
        {
            var result = new Dictionary<long, int>();
            int count = 0;
            for (int i = 0; i < _sections.Count; i++)
            foreach (int color in _sections[i].Colors.DefaultIfEmpty(-1))
            {
                if (result.ContainsKey(Key(i, color))) continue;
                result[Key(i, color)] = count;
                var open = new Stack<int>();
                open.Push(i);
                while (open.Count > 0)
                {
                    Section s = _sections[open.Pop()];
                    foreach (End end in _ends[s.StartNode].Concat(_ends[s.EndNode]))
                        if (HasColor(end.Section, color) && !result.ContainsKey(Key(end.Section, color)))
                        {
                            result[Key(end.Section, color)] = count;
                            open.Push(end.Section);
                        }
                }
                count++;
            }
            return result;
        }

        private Visit StartOf(TripStart start)
        {
            // It may be right beside track of the network.
            if (_ignoredRails.Contains(start.Rail ?? "")) return null;
            int best = -1;
            float bestDistance = 3f, bestAlong = 0f;
            bool named = false;
            for (int i = 0; i < _edges.Count; i++)
            {
                Edge e = _edges[i];
                bool match = e.Info.Id.Length > 0 && e.Info.Id == start.Rail && (!e.Info.Switch || e.Branch == e.Info.Branch);
                if (named && !match || P3.Distance(e.Path[0], start.Position) - e.Length > 3f) continue;
                float d = Geometry.ClosestOnPath(e.Path, start.Position, out _, out float along);
                if (d >= bestDistance && (named || !match || d > 3f)) continue;
                best = i;
                bestDistance = d;
                bestAlong = along;
                named = match;
            }
            if (best < 0) return null;
            Edge edge = _edges[best];
            bool back = Dot(DirectionAt(edge, bestAlong), start.Heading) < 0f;
            return new Visit { Step = new Step(best, back), Start = back ? edge.Length - bestAlong : bestAlong };
        }

        private static P3 DirectionAt(Edge e, float along)
        {
            PointAt(e.Path, along, out int next);
            P3 a = e.Path[next - 1], b = e.Path[next];
            return new P3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        }

        /// <summary>The places where trains on a line stop, for every station, by edge.</summary>
        private Dictionary<int, List<Goal>> GoalsOn(int color)
        {
            var goals = new Dictionary<int, List<Goal>>();
            for (int i = 0; i < _spots.Length; i++)
            foreach (Spot spot in _spots[i])
            {
                if (spot.Color != color) continue;
                Goal goal = GoalAt(spot, _stationMarkers[i], out int at);
                Add(goals, at, goal);
            }
            return goals;
        }

        private Goal GoalAt(Spot spot, P3 marker, out int at)
        {
            at = _edges.IndexOf(_sections[spot.Section].Edges.Last(e => e.Offset <= spot.Along + 1e-3f));
            Edge edge = _edges[at];
            float along = Math.Max(0f, Math.Min(edge.Length, spot.Along - edge.Offset));
            if (edge.Reversed) along = edge.Length - along;
            int stop = StopNear(at, spot.Color, marker);
            if (stop >= 0) { at = stop; along = _edges[stop].Length / 2f; }
            return new Goal { Station = spot.Station, Along = along };
        }

        /// <summary>The stop rail of the platform that an edge is part of, or -1. Plain stops before signals.</summary>
        private int StopNear(int edge, int color, P3 marker)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            foreach (bool back in new[] { false, true })
            {
                var step = new Step(edge, back);
                for (int k = 0; k < 200; k++)
                {
                    Edge e = _edges[step.Edge];
                    float d = Geometry.ClosestOnPath(e.Path, marker, out _, out _);
                    if (d > StationReach || !HasColor(e.Section, color)) break;
                    if (e.Info.Stop == StopKind.Signal) d += StationReach * 2f;
                    if (e.Info.Stop != StopKind.None && d < bestDistance) { best = step.Edge; bestDistance = d; }
                    List<Step> next = Next(step);
                    if (next.Count != 1) break;
                    step = next[0];
                }
            }
            return best;
        }

        private P3 Leaving(int edge, int node)
        {
            P3[] path = _edges[edge].Path;
            bool start = _edges[edge].A == node;
            P3 from = path[start ? 0 : path.Length - 1];
            for (int i = 1; i < path.Length; i++)
            {
                P3 to = path[start ? i : path.Length - 1 - i];
                if (P3.Distance(from, to) > 0.05f) return new P3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
            }
            return default;
        }

        private int EndOf(Step step) => step.Back ? _edges[step.Edge].A : _edges[step.Edge].B;

        /// <summary>Where a train can go on without reversing. More than one only at a switch that it can choose at.</summary>
        private List<Step> Next(Step step)
        {
            int node = EndOf(step);
            Edge from = _edges[step.Edge];
            P3 leaving = Leaving(step.Edge, node);
            var result = new List<Step>(2);
            foreach (int i in _nodeEdges[node])
            {
                if (i == step.Edge || Dot(leaving, Leaving(i, node)) >= 0f) continue;
                result.Add(new Step(i, _edges[i].A != node));
            }
            // Where ends of several pieces lie on one spot without a switch, go by what Rune Rails has joined.
            if (result.Select(s => _edges[s.Edge].Piece).Distinct().Count() > 1)
            {
                List<Step> joined = result.FindAll(s => _edges[s.Edge].Piece == from.Piece ||
                    from.Info.Neighbors.Contains(_edges[s.Edge].Info.Id) || _edges[s.Edge].Info.Neighbors.Contains(from.Info.Id));
                if (joined.Count > 0) result = joined;
            }
            return result;
        }

        private void Explore(Visit start, TripStart engine, int number, int color, Dictionary<int, List<Goal>> goals, Dictionary<int, Reached> reached)
        {
            var open = new SortedSet<Visit>();
            var seen = new HashSet<long>();
            int order = 0;
            void Push(Visit v)
            {
                v.Order = order++;
                open.Add(v);
            }

            float ahead = start.Start, length = _edges[start.Step.Edge].Length;
            Push(new Visit { Step = start.Step, Start = ahead, Cost = -ahead });
            Push(new Visit
            {
                Step = start.Step.Reverse, Push = true, Start = length - ahead, Cost = ReversalCost / 2f - (length - ahead),
                Occupied = engine.Behind + SwitchMargin + length - ahead
            });
            // A train that stands on a switch may have to pull ahead first to go back over the other branch.
            Turn pull = TurnBeyond(start.Step, engine.Behind + SwitchMargin - (length - ahead), engine.Half);
            if (pull != null)
                Push(new Visit
                {
                    Step = start.Step.Reverse, Push = true, Turn = pull,
                    Cost = ReversalCost * 1.5f + 2f * (engine.Behind + SwitchMargin) - (length - ahead)
                });

            while (open.Count > 0)
            {
                Visit v = open.Min;
                open.Remove(v);
                bool partial = v.From == null;
                if (!partial && !seen.Add(((long)v.Step.Edge << 3) + (v.Occupied > 0f ? 4 : 0) + (v.Step.Back ? 2 : 0) + (v.Push ? 1 : 0))) continue;
                Edge edge = _edges[v.Step.Edge];
                if (goals.TryGetValue(v.Step.Edge, out List<Goal> here))
                    foreach (Goal g in here)
                    {
                        float along = v.Step.Back ? edge.Length - g.Along : g.Along;
                        if (along < v.Start) continue;
                        if (reached.TryGetValue(g.Station, out Reached before) && before.Cost <= v.Cost + along) continue;
                        reached[g.Station] = new Reached { Visit = v, Along = along, Cost = v.Cost + along, Engine = number };
                    }

                float cost = v.Cost + edge.Length, occupied = v.Occupied - edge.Length;
                foreach (Step next in Next(v.Step))
                {
                    Edge e = _edges[next.Edge];
                    if (!HasColor(e.Section, color)) continue;
                    if (occupied > 0f && e.Trunk && !next.Back && e.Branch != e.Info.Branch) continue;
                    Push(new Visit { Step = next, Push = v.Push, Cost = cost, From = v, Occupied = occupied });
                }

                // Out of one branch of a switch, and back into the other.
                if (!edge.Trunk || !v.Step.Back) continue;
                int other = _nodeEdges[edge.A].FindIndex(i => i != v.Step.Edge && _edges[i].Trunk && _edges[i].Piece == edge.Piece);
                if (other < 0) continue;
                var into = new Step(_nodeEdges[edge.A][other], false);
                if (!HasColor(_edges[into.Edge].Section, color)) continue;
                float past = (v.Push ? engine.Half : engine.Behind) + SwitchMargin;
                Turn turn = TurnBeyond(v.Step, past, v.Push ? engine.Behind : engine.Half);
                if (turn != null) Push(new Visit { Step = into, Push = !v.Push, Cost = cost + 2f * past + ReversalCost, From = v, Turn = turn });
            }
        }

        /// <summary>
        /// Finds track beyond the end of an edge where the engine can stop at a distance from it, with room for what is
        /// in front of its middle. The color of this track does not matter. Null when there is not enough.
        /// </summary>
        private Turn TurnBeyond(Step step, float distance, float front)
        {
            distance = Math.Max(distance, 0.1f);
            // A little more, to be able to pass a switch or a stop.
            foreach (float extra in new[] { 12f, 0f })
            {
                List<Step> track = TrackAhead(step, distance + front + EndMargin + extra, out float total);
                if (total < distance + front + EndMargin) return null;
                float walked = 0f;
                for (int i = 0; i < track.Count; i++)
                {
                    Edge e = _edges[track[i].Edge];
                    float at = Math.Max(distance, walked + Math.Min(0.3f, e.Length / 2f));
                    if (at + front + EndMargin > total) break;
                    if (at <= walked + e.Length && !e.Info.KeepClear && e.Info.Stop == StopKind.None)
                        return new Turn { Out = track, Index = i, Along = at - walked };
                    walked += e.Length;
                }
            }
            return null;
        }

        /// <summary>The track a train can run on after an edge: the first that is long enough, or else the longest.</summary>
        private List<Step> TrackAhead(Step step, float length, out float total)
        {
            var best = new List<Step>();
            float bestLength = 0f;
            var path = new List<Step>();
            var used = new HashSet<int> { _edges[step.Edge].Piece };
            int budget = 400;
            bool Go(Step from, float walked)
            {
                if (walked > bestLength) { bestLength = walked; best = new List<Step>(path); }
                if (walked >= length) return true;
                if (--budget < 0) return false;
                foreach (Step next in Next(from))
                {
                    Edge e = _edges[next.Edge];
                    bool added = used.Add(e.Piece);
                    if (!added && e.Piece != _edges[from.Edge].Piece) continue;
                    path.Add(next);
                    if (Go(next, walked + e.Length)) return true;
                    path.RemoveAt(path.Count - 1);
                    if (added) used.Remove(e.Piece);
                }
                return false;
            }
            Go(step, 0f);
            total = bestLength;
            return best;
        }

        private TrainRoute RouteOf(Reached reached, TripStart engine)
        {
            var visits = new List<Visit>();
            for (Visit v = reached.Visit; v != null; v = v.From) visits.Insert(0, v);
            var route = new TrainRoute();
            var path = new List<Step>();
            bool push = visits[0].Push;
            foreach (Visit v in visits)
            {
                if (v.Turn != null)
                {
                    Turn t = v.Turn;
                    // Without an earlier edge the train starts on this one, and leaves it for the turn first.
                    if (v.From == null) path.Add(v.Step.Reverse);
                    int stop = path.Count + t.Index;
                    path.AddRange(t.Out);
                    route.Legs.Add(LegOf(path, stop, t.Along, !v.Push));
                    path = t.Out.Take(t.Index + 1).Reverse().Select(s => s.Reverse).ToList();
                    push = v.Push;
                }
                path.Add(v.Step);
            }

            int last = path.Count - 1;
            float along = reached.Along;
            if (push)
            {
                // The carts go first, so they need track beyond the engine. Without it, stop earlier.
                float beyond = _edges[path[last].Edge].Length - along, need = engine.Behind + EndMargin;
                List<Step> more = TrackAhead(path[last], need - beyond, out float total);
                along -= Math.Max(0f, need - beyond - total);
                path.AddRange(more);
                while (along < 0f && last > 0) along += _edges[path[--last].Edge].Length;
                along = Math.Max(along, 0f);
            }
            while (last > 0 && _edges[path[last].Edge].Info.KeepClear) along = _edges[path[--last].Edge].Length / 2f;
            route.Legs.Add(LegOf(path, last, along, push));
            return route;
        }

        private RouteLeg LegOf(List<Step> path, int stop, float along, bool push)
        {
            Edge at = _edges[path[stop].Edge];
            var leg = new RouteLeg
            {
                Push = push, StopRail = at.Info.Id,
                Stop = PointAt(at.Path, path[stop].Back ? at.Length - along : along, out _)
            };
            int piece = -1;
            for (int i = 0; i < path.Count; i++)
            {
                Edge e = _edges[path[i].Edge];
                // A marker can cut a piece in two.
                if (e.Info.Switch && e.Piece != piece) leg.Switches.Add(new SwitchSetting { Rail = e.Info.Id, Branch = e.Branch });
                piece = e.Piece;
                if (i == stop) leg.Passed = leg.Switches.Count;
            }
            return leg;
        }
    }
}
