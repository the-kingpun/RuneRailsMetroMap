using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>The travel times between stations. A train is sent out from every station, both ways along every line.</summary>
    public sealed partial class RailMapBuilder
    {
        public TrainPhysics Physics = new TrainPhysics();

        /// <summary>
        /// A station belongs to every line whose track comes this close to its marker, in metres. Large stations have
        /// several tracks beside each other.
        /// </summary>
        public float StationReach = 20f;

        /// <summary>
        /// Two ways to a station that differ less than this, in seconds, take the same time. All such stations go in the
        /// same direction's list.
        /// </summary>
        private const float SameTime = 1f;

        /// <summary>A place on one line's track that counts as being at a station.</summary>
        private struct Spot
        {
            public int Station, Color, Section;
            /// <summary>The end of a section that the spot is at, or -1.</summary>
            public int Node;
            public float Along;
        }

        private Dictionary<int, List<Spot>> _atNode, _inSection;
        private List<Spot>[] _spots;
        private List<P3> _stationMarkers;

        /// <summary>A train that is about to enter a section.</summary>
        private struct Arrival : IComparable<Arrival>
        {
            public Ride Ride;
            public End Enter;
            /// <summary>How far into the section it starts, for a train that sets off there.</summary>
            public float From;
            public int Order;
            public int CompareTo(Arrival o)
            {
                int c = Ride.Seconds.CompareTo(o.Ride.Seconds);
                return c != 0 ? c : Order.CompareTo(o.Order);
            }
        }

        private void FindTravelTimes(List<MapStation> stations, List<P3> markers)
        {
            _atNode = new Dictionary<int, List<Spot>>();
            _inSection = new Dictionary<int, List<Spot>>();
            var spots = _spots = new List<Spot>[stations.Count];
            _stationMarkers = markers;
            for (int i = 0; i < stations.Count; i++)
            {
                spots[i] = FindSpots(i, markers[i]);
                stations[i].Lines = spots[i].Select(s => s.Color).Where(c => c >= 0).Distinct().OrderBy(c => c).ToArray();
                foreach (Spot s in spots[i])
                {
                    if (s.Node >= 0) Add(_atNode, s.Node, s);
                    else Add(_inSection, s.Section, s);
                }
            }
            foreach (var list in _inSection.Values) list.Sort((a, b) => a.Along.CompareTo(b.Along));

            for (int i = 0; i < stations.Count; i++)
            foreach (var line in spots[i].GroupBy(s => s.Color).OrderBy(g => g.Key))
            {
                Dictionary<int, float> ahead = TimesFrom(line, true, out P3 aheadHeading), back = TimesFrom(line, false, out P3 backHeading);
                ahead.Remove(i);
                back.Remove(i);
                // Around a loop, a train gets to the same station both ways. Only the quicker way counts.
                foreach (int station in ahead.Keys.Intersect(back.Keys).ToList())
                    (ahead[station] <= back[station] + SameTime ? back : ahead).Remove(station);
                AddDeparture(stations[i], line.Key, aheadHeading, ahead);
                AddDeparture(stations[i], line.Key, backHeading, back);
            }
        }

        /// <summary>The travel times from a station on one line, for trains that leave it in one of the two directions.</summary>
        private Dictionary<int, float> TimesFrom(IGrouping<int, Spot> line, bool ahead, out P3 heading)
        {
            // The nearest track of the line decides what "ahead" is. Tracks beside it run about the same way.
            Spot first = line.First();
            P3 forward = _sections[first.Section].Direction(first.Along);
            var starts = new List<Arrival>();
            heading = default;
            foreach (Spot spot in line)
            foreach (End way in WaysFrom(spot))
            {
                Section s = _sections[way.Section];
                P3 leaving = spot.Node >= 0 ? Unit(s.Leaving(way.Start)) : s.Direction(spot.Along);
                if (spot.Node < 0 && !way.Start) leaving = new P3(-leaving.X, -leaving.Y, -leaving.Z);
                if (Dot(leaving, forward) >= 0f != ahead) continue;
                if (starts.Count == 0) heading = leaving;
                float from = spot.Node >= 0 ? 0f : way.Start ? spot.Along : s.Length - spot.Along;
                starts.Add(new Arrival { Ride = Physics.Start(), Enter = way, From = from });
            }
            return Travel(starts, line.Key);
        }

        private static void AddDeparture(MapStation station, int line, P3 heading, Dictionary<int, float> times)
        {
            if (times.Count == 0) return;
            station.Departures.Add(new Departure
            {
                Preset = line, Heading = heading,
                Stops = times.OrderBy(t => t.Value).Select(t => new Stop { Station = t.Key, Seconds = t.Value }).ToList()
            });
        }

        /// <summary>
        /// Where the station is on each track of each line in reach, nearest first. Track without a line counts only
        /// when there is nothing else.
        /// </summary>
        private List<Spot> FindSpots(int station, P3 marker)
        {
            var best = new Dictionary<int, KeyValuePair<float, float>>();
            foreach (Edge e in _edges)
            {
                if (P3.Distance(e.Path[0], marker) - e.Length > StationReach) continue;
                float d = Geometry.ClosestOnPath(e.Path, marker, out _, out float along);
                if (d > StationReach || best.TryGetValue(e.Section, out var before) && before.Key <= d) continue;
                best[e.Section] = new KeyValuePair<float, float>(d, e.Offset + (e.Reversed ? e.Length - along : along));
            }
            var spots = new List<Spot>();
            bool colored = best.Keys.Any(s => _sections[s].Colors.Count > 0);
            foreach (var near in best.OrderBy(b => b.Value.Key).ThenBy(b => b.Key))
            {
                Section s = _sections[near.Key];
                float along = near.Value.Value;
                int node = along <= JoinTolerance ? s.StartNode : along >= s.Length - JoinTolerance ? s.EndNode : -1;
                foreach (int color in s.Colors.Count > 0 ? s.Colors : colored ? new List<int>() : new List<int> { -1 })
                {
                    // At the end of a section the track may run on and come even closer. That place is the station then.
                    if (node >= 0 && (spots.Exists(o => o.Node == node && o.Color == color) ||
                                      _ends[node].Exists(e => HasColor(e.Section, color) && best.TryGetValue(e.Section, out var other) &&
                                                              other.Key < near.Value.Key - 0.05f))) continue;
                    spots.Add(new Spot { Station = station, Color = color, Section = near.Key, Node = node, Along = along });
                }
            }
            return spots;
        }

        /// <summary>The sections that a train can set off into. It is inside the section when there is no node.</summary>
        private IEnumerable<End> WaysFrom(Spot spot) => spot.Node < 0
            ? new[] { new End(spot.Section, true), new End(spot.Section, false) }
            : _ends[spot.Node].Where(e => HasColor(e.Section, spot.Color));

        private static void Add<T>(Dictionary<int, List<T>> lists, int key, T value)
        {
            if (!lists.TryGetValue(key, out List<T> list)) lists[key] = list = new List<T>();
            list.Add(value);
        }

        private bool HasColor(int section, int color) =>
            color < 0 ? _sections[section].Colors.Count == 0 : _sections[section].Colors.Contains(color);

        /// <summary>The time to every station that a train reaches on one line without reversing.</summary>
        /// <param name="starts">Trains that set off at the same time, one on each track.</param>
        private Dictionary<int, float> Travel(List<Arrival> starts, int color)
        {
            var times = new Dictionary<int, float>();
            var seen = new HashSet<End>();
            var open = new SortedSet<Arrival>();
            int order = 0;
            foreach (Arrival start in starts)
            {
                Arrival a = start;
                a.Order = order++;
                open.Add(a);
            }
            while (open.Count > 0)
            {
                Arrival a = open.Min;
                open.Remove(a);
                // The rest of a section is not all of it, so a loop may come back to it.
                if (a.From <= 0f && !seen.Add(a.Enter)) continue;
                Section s = _sections[a.Enter.Section];
                Ride ride = a.Ride;
                float at = a.From;
                if (_inSection.TryGetValue(a.Enter.Section, out List<Spot> inside))
                    for (int k = 0; k < inside.Count; k++)
                    {
                        Spot spot = inside[a.Enter.Start ? k : inside.Count - 1 - k];
                        float where = a.Enter.Start ? spot.Along : s.Length - spot.Along;
                        if (where < at || spot.Color != color) continue;
                        Drive(ref ride, s, a.Enter.Start, at, where);
                        at = where;
                        Arrive(times, spot.Station, ride.Seconds);
                    }
                Drive(ref ride, s, a.Enter.Start, at, s.Length);

                int node = a.Enter.Start ? s.EndNode : s.StartNode;
                if (_atNode.TryGetValue(node, out List<Spot> here))
                    foreach (Spot spot in here) if (spot.Color == color) Arrive(times, spot.Station, ride.Seconds);
                var exit = new End(a.Enter.Section, !a.Enter.Start);
                foreach (End next in _ends[node])
                    if (HasColor(next.Section, color) && !seen.Contains(next) && Continues(exit, next))
                        open.Add(new Arrival { Ride = ride, Enter = next, Order = order++ });
            }
            return times;
        }

        private static void Arrive(Dictionary<int, float> times, int station, float seconds)
        {
            if (!times.TryGetValue(station, out float before) || seconds < before) times[station] = seconds;
        }

        /// <summary>Drives through part of a section. Distances count from the end where the train came in.</summary>
        private void Drive(ref Ride ride, Section s, bool fromStart, float from, float to)
        {
            float walked = 0f;
            for (int k = 0; k < s.Edges.Count && walked < to; k++)
            {
                Edge e = s.Edges[fromStart ? k : s.Edges.Count - 1 - k];
                if (walked + e.Length <= from) { walked += e.Length; continue; }
                bool backwards = e.Reversed == fromStart;
                int last = e.Path.Length - 1;
                for (int i = 0; i < last; i++)
                {
                    P3 a = e.Path[backwards ? last - i : i], b = e.Path[backwards ? last - i - 1 : i + 1];
                    float length = P3.Distance(a, b), low = Math.Max(from, walked), high = Math.Min(to, walked + length);
                    walked += length;
                    if (high <= low) continue;
                    var direction = new P3((b.X - a.X) / length, (b.Y - a.Y) / length, (b.Z - a.Z) / length);
                    Physics.Move(ref ride, high - low, direction, e.Kind, e.Piece);
                }
            }
        }

        private static P3 Unit(P3 v)
        {
            float length = P3.Distance(default, v);
            return length < 1e-6f ? v : new P3(v.X / length, v.Y / length, v.Z / length);
        }
    }
}
