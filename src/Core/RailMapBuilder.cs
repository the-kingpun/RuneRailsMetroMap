using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    public sealed class LineMarkerInput { public string Line; public P3 Position; }
    public sealed class StationInput { public string Name; public bool Major; public P3 Position; }

    public sealed class BuildResult
    {
        public RailMap Map;
        public int LooseLineMarkers;
        public int LooseStations;
    }

    /// <summary>
    /// Turns loose track pieces into map lines.
    /// Track ends that touch are joined into a graph. The stretches between junctions are "sections".
    /// A line marker colors its own section, then unmarked sections connected to it, so one marker colors a whole
    /// network and a second marker on a branch recolors that branch from the junction onwards.
    /// </summary>
    public sealed class RailMapBuilder
    {
        /// <summary>How close two track ends must be to count as joined, in metres.</summary>
        public float JoinTolerance = 0.5f;
        /// <summary>How close a marker must be to a track to count as attached, in metres.</summary>
        public const float AttachDistance = 3f;
        public float SimplifyTolerance = 0.35f;

        private sealed class Edge
        {
            public P3[] Path;
            public int A, B;
            public float Length;
            public int Section = -1;
        }

        private sealed class Section
        {
            public readonly List<Edge> Edges = new List<Edge>();
            public readonly List<bool> Reversed = new List<bool>();
            public readonly List<float> Starts = new List<float>();
            public readonly List<KeyValuePair<float, int>> Markers = new List<KeyValuePair<float, int>>();
            public int[] Colors;
            public float Length;
            public int StartNode, EndNode;
            public bool Loop;
        }

        private readonly List<Edge> _edges = new List<Edge>();
        private readonly List<P3> _nodes = new List<P3>();
        private readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        private readonly List<List<int>> _nodeEdges = new List<List<int>>();

        /// <summary>Adds one stretch of track. A switch is two paths that share an end; a crossing is two that do not.</summary>
        public void AddPath(P3[] path)
        {
            if (path.Length < 2) return;
            float length = Geometry.Length(path);
            if (length < 0.05f) return;
            var edge = new Edge { Path = path, Length = length };
            edge.A = NodeAt(path[0]);
            edge.B = NodeAt(path[path.Length - 1]);
            // The same piece built twice on one spot would otherwise look like a junction.
            foreach (int other in _nodeEdges[edge.A])
            {
                Edge o = _edges[other];
                bool sameEnds = (o.A == edge.A && o.B == edge.B) || (o.A == edge.B && o.B == edge.A);
                if (sameEnds && P3.Distance(Middle(o.Path, o.Length), Middle(path, length)) < JoinTolerance) return;
            }
            int index = _edges.Count;
            _edges.Add(edge);
            _nodeEdges[edge.A].Add(index);
            _nodeEdges[edge.B].Add(index);
        }

        public BuildResult Build(List<LinePreset> presets, IEnumerable<LineMarkerInput> markers, IEnumerable<StationInput> stations)
        {
            var result = new BuildResult { Map = new RailMap { Presets = presets } };
            List<Section> sections = FindSections();

            foreach (var marker in markers)
            {
                Edge edge = Nearest(marker.Position, out _, out float along);
                if (edge == null) { result.LooseLineMarkers++; continue; }
                int preset = presets.FindIndex(p => string.Equals(p.Name, marker.Line, StringComparison.OrdinalIgnoreCase));
                Section s = sections[edge.Section];
                int at = s.Edges.IndexOf(edge);
                float position = s.Starts[at] + (s.Reversed[at] ? edge.Length - along : along);
                s.Markers.Add(new KeyValuePair<float, int>(position, preset));
            }

            ColorSections(sections);
            foreach (Section s in sections) Emit(s, result.Map);

            foreach (var station in stations)
            {
                P3 position = station.Position;
                if (Nearest(station.Position, out P3 closest, out _) != null) position = closest;
                else result.LooseStations++;
                result.Map.Stations.Add(new MapStation
                {
                    Name = station.Name ?? "", Major = station.Major, Position = new P2(position.X, position.Z)
                });
            }
            return result;
        }

        private static P3 Middle(P3[] path, float length)
        {
            float half = length / 2f;
            for (int i = 0; i + 1 < path.Length; i++)
            {
                float d = P3.Distance(path[i], path[i + 1]);
                if (d >= half && d > 0f) return P3.Lerp(path[i], path[i + 1], half / d);
                half -= d;
            }
            return path[path.Length - 1];
        }

        private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;

        private int NodeAt(P3 p)
        {
            float size = Math.Max(JoinTolerance, 0.01f);
            int cx = (int)Math.Floor(p.X / size), cz = (int)Math.Floor(p.Z / size), best = -1;
            float bestDistance = JoinTolerance;
            for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
            {
                if (!_grid.TryGetValue(Cell(x, z), out var list)) continue;
                foreach (int node in list)
                {
                    float d = P3.Distance(_nodes[node], p);
                    if (d <= bestDistance) { bestDistance = d; best = node; }
                }
            }
            if (best >= 0) return best;
            best = _nodes.Count;
            _nodes.Add(p);
            _nodeEdges.Add(new List<int>());
            if (!_grid.TryGetValue(Cell(cx, cz), out var cell)) _grid[Cell(cx, cz)] = cell = new List<int>();
            cell.Add(best);
            return best;
        }

        private Edge Nearest(P3 p, out P3 closest, out float along)
        {
            Edge best = null;
            float bestDistance = AttachDistance;
            closest = p;
            along = 0f;
            foreach (Edge e in _edges)
            {
                if (P3.Distance(e.Path[0], p) - e.Length > bestDistance) continue;
                float d = Geometry.ClosestOnPath(e.Path, p, out P3 c, out float a);
                if (d > bestDistance || (best != null && d == bestDistance)) continue;
                bestDistance = d;
                best = e;
                closest = c;
                along = a;
            }
            return best;
        }

        private List<Section> FindSections()
        {
            var sections = new List<Section>();
            // Sections start at line ends and junctions. What is left after that can only be closed loops.
            for (int pass = 0; pass < 2; pass++)
            for (int node = 0; node < _nodes.Count; node++)
            {
                if (pass == 0 && _nodeEdges[node].Count == 2) continue;
                foreach (int first in _nodeEdges[node])
                {
                    if (_edges[first].Section >= 0) continue;
                    var s = new Section { StartNode = node, Loop = pass == 1 };
                    int current = first, at = node;
                    while (true)
                    {
                        Edge e = _edges[current];
                        e.Section = sections.Count;
                        bool reversed = e.A != at;
                        s.Edges.Add(e);
                        s.Reversed.Add(reversed);
                        s.Starts.Add(s.Length);
                        s.Length += e.Length;
                        at = reversed ? e.A : e.B;
                        if (_nodeEdges[at].Count != 2) break;
                        int next = _nodeEdges[at][0] == current ? _nodeEdges[at][1] : _nodeEdges[at][0];
                        if (_edges[next].Section >= 0) break;
                        current = next;
                    }
                    s.EndNode = at;
                    sections.Add(s);
                }
            }
            return sections;
        }

        private void ColorSections(List<Section> sections)
        {
            var atNode = new Dictionary<int, List<int>>();
            for (int i = 0; i < sections.Count; i++)
            {
                foreach (int node in new[] { sections[i].StartNode, sections[i].EndNode })
                {
                    if (!atNode.TryGetValue(node, out var list)) atNode[node] = list = new List<int>();
                    if (!list.Contains(i)) list.Add(i);
                }
            }

            var colored = new List<Section>();
            foreach (Section s in sections)
            {
                s.Colors = Enumerable.Repeat(-1, s.Edges.Count).ToArray();
                if (s.Markers.Count == 0) continue;
                for (int i = 0; i < s.Edges.Count; i++)
                {
                    float middle = s.Starts[i] + s.Edges[i].Length / 2f, best = float.MaxValue;
                    foreach (var marker in s.Markers)
                    {
                        float d = Math.Abs(marker.Key - middle);
                        if (s.Loop) d = Math.Min(d, s.Length - d);
                        if (d < best) { best = d; s.Colors[i] = marker.Value; }
                    }
                }
                colored.Add(s);
            }

            // Spread from marked sections over the junctions, nearest marker first.
            var reached = new Dictionary<int, float>();
            var open = new SortedSet<OpenNode>();
            int order = 0;
            foreach (int node in atNode.Keys.OrderBy(n => n))
            {
                var votes = new List<int>();
                foreach (Section s in colored)
                {
                    if (s.StartNode == node) votes.Add(s.Colors[0]);
                    if (s.EndNode == node && !s.Loop) votes.Add(s.Colors[s.Colors.Length - 1]);
                }
                if (votes.Count == 0) continue;
                int color = votes.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
                open.Add(new OpenNode { Distance = 0f, Order = order++, Node = node, Color = color });
            }
            var done = new HashSet<Section>(colored);
            while (open.Count > 0)
            {
                OpenNode n = open.Min;
                open.Remove(n);
                if (reached.ContainsKey(n.Node)) continue;
                reached[n.Node] = n.Distance;
                foreach (int index in atNode[n.Node])
                {
                    Section s = sections[index];
                    if (!done.Add(s)) continue;
                    for (int i = 0; i < s.Colors.Length; i++) s.Colors[i] = n.Color;
                    int far = s.StartNode == n.Node ? s.EndNode : s.StartNode;
                    if (!reached.ContainsKey(far))
                        open.Add(new OpenNode { Distance = n.Distance + s.Length, Order = order++, Node = far, Color = n.Color });
                }
            }
        }

        private struct OpenNode : IComparable<OpenNode>
        {
            public float Distance;
            public int Order, Node, Color;
            public int CompareTo(OpenNode o)
            {
                int c = Distance.CompareTo(o.Distance);
                return c != 0 ? c : Order.CompareTo(o.Order);
            }
        }

        private void Emit(Section s, RailMap map)
        {
            List<P2> points = null;
            for (int i = 0; i < s.Edges.Count; i++)
            {
                if (points == null || s.Colors[i] != s.Colors[i - 1])
                {
                    Finish(points, i == 0 ? 0 : s.Colors[i - 1], map);
                    points = new List<P2>();
                }
                P3[] path = s.Edges[i].Path;
                for (int k = 0; k < path.Length; k++)
                {
                    P3 p = path[s.Reversed[i] ? path.Length - 1 - k : k];
                    points.Add(new P2(p.X, p.Z));
                }
            }
            Finish(points, s.Colors[s.Colors.Length - 1], map);
        }

        private void Finish(List<P2> points, int color, RailMap map)
        {
            if (points == null) return;
            map.Lines.Add(new MapLine { Preset = color, Points = Geometry.Simplify(points, SimplifyTolerance) });
        }
    }
}
