using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>The travel times between stations. A train is sent out from every station, both ways along every line.</summary>
    public sealed partial class RailMapBuilder
    {
        public TrainPhysics Physics = new TrainPhysics();

        /// <summary>Stations by index: those at the end of a section belong to its node, others to a spot in it.</summary>
        private Dictionary<int, List<int>> _atNode;
        private Dictionary<int, List<KeyValuePair<float, int>>> _inSection;

        /// <summary>A train that is about to enter a section.</summary>
        private struct Arrival : IComparable<Arrival>
        {
            public Ride Ride;
            public End Enter;
            public int Order;
            public int CompareTo(Arrival o)
            {
                int c = Ride.Seconds.CompareTo(o.Ride.Seconds);
                return c != 0 ? c : Order.CompareTo(o.Order);
            }
        }

        private void FindTravelTimes(List<MapStation> stations, List<KeyValuePair<Edge, float>> spots)
        {
            _atNode = new Dictionary<int, List<int>>();
            _inSection = new Dictionary<int, List<KeyValuePair<float, int>>>();
            for (int i = 0; i < stations.Count; i++)
            {
                if (spots[i].Key == null) continue;
                Section s = Locate(spots[i], out int section, out float along);
                int node = NodeNear(s, along);
                if (node >= 0) Add(_atNode, node, i);
                else Add(_inSection, section, new KeyValuePair<float, int>(along, i));
            }
            foreach (var list in _inSection.Values) list.Sort((a, b) => a.Key.CompareTo(b.Key));

            for (int i = 0; i < stations.Count; i++)
            {
                if (spots[i].Key == null) continue;
                Section s = Locate(spots[i], out int section, out float along);
                int node = NodeNear(s, along);
                P3 forward = s.Direction(along);
                // The ways out of the station, with the distance that is left of the section.
                var ways = node < 0
                    ? new List<End> { new End(section, true), new End(section, false) }
                    : _ends[node];
                var colors = ways.SelectMany(w => _sections[w.Section].Colors).Distinct().OrderBy(c => c).ToList();
                if (colors.Count == 0) colors.Add(-1);
                foreach (int color in colors)
                foreach (bool ahead in new[] { true, false })
                {
                    List<End> starts = ways.FindAll(w => HasColor(w.Section, color) &&
                        (node < 0 ? w.Start == ahead : Dot(_sections[w.Section].Leaving(w.Start), forward) >= 0f == ahead));
                    if (starts.Count == 0) continue;
                    Dictionary<int, float> times = Travel(starts, node < 0 ? along : (float?)null, color);
                    times.Remove(i);
                    if (times.Count == 0) continue;
                    P3 heading = node < 0
                        ? ahead ? forward : new P3(-forward.X, -forward.Y, -forward.Z)
                        : Unit(_sections[starts[0].Section].Leaving(starts[0].Start));
                    stations[i].Departures.Add(new Departure
                    {
                        Preset = color, Heading = heading,
                        Stops = times.OrderBy(t => t.Value).Select(t => new Stop { Station = t.Key, Seconds = t.Value }).ToList()
                    });
                }
            }
        }

        private static void Add<T>(Dictionary<int, List<T>> lists, int key, T value)
        {
            if (!lists.TryGetValue(key, out List<T> list)) lists[key] = list = new List<T>();
            list.Add(value);
        }

        private Section Locate(KeyValuePair<Edge, float> spot, out int section, out float along)
        {
            Edge e = spot.Key;
            section = e.Section;
            along = e.Offset + (e.Reversed ? e.Length - spot.Value : spot.Value);
            return _sections[section];
        }

        private int NodeNear(Section s, float along) =>
            along <= JoinTolerance ? s.StartNode : along >= s.Length - JoinTolerance ? s.EndNode : -1;

        private bool HasColor(int section, int color) =>
            color < 0 ? _sections[section].Colors.Count == 0 : _sections[section].Colors.Contains(color);

        /// <summary>The time to every station that a train reaches on one line without reversing.</summary>
        /// <param name="starts">The section ends that the train comes from.</param>
        /// <param name="along">Where in the section the train starts, or null for the very end.</param>
        private Dictionary<int, float> Travel(List<End> starts, float? along, int color)
        {
            var times = new Dictionary<int, float>();
            var seen = new HashSet<End>();
            var open = new SortedSet<Arrival>();
            int order = 0;
            foreach (End start in starts) open.Add(new Arrival { Ride = Physics.Start(), Enter = start, Order = order++ });
            bool first = true;
            while (open.Count > 0)
            {
                Arrival a = open.Min;
                open.Remove(a);
                bool partly = first && along.HasValue;
                first = false;
                // The rest of the first section is not all of it, so a loop may come back to it.
                if (!partly && !seen.Add(a.Enter)) continue;
                Section s = _sections[a.Enter.Section];
                Ride ride = a.Ride;
                float at = partly ? (a.Enter.Start ? along.Value : s.Length - along.Value) : 0f;
                if (_inSection.TryGetValue(a.Enter.Section, out var inside))
                    for (int k = 0; k < inside.Count; k++)
                    {
                        var station = inside[a.Enter.Start ? k : inside.Count - 1 - k];
                        float where = a.Enter.Start ? station.Key : s.Length - station.Key;
                        if (where < at) continue;
                        Drive(ref ride, s, a.Enter.Start, at, where);
                        at = where;
                        Arrive(times, station.Value, ride.Seconds);
                    }
                Drive(ref ride, s, a.Enter.Start, at, s.Length);

                int node = a.Enter.Start ? s.EndNode : s.StartNode;
                if (_atNode.TryGetValue(node, out List<int> here)) foreach (int station in here) Arrive(times, station, ride.Seconds);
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
