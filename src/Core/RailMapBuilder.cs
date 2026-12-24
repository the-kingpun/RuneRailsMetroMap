using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Which way a line color runs from its marker. The values are saved in the world.</summary>
    [Flags]
    public enum LineDirection
    {
        /// <summary>Towards <see cref="LineMarkerInput.Forward"/>.</summary>
        Forward = 1,
        Backward = 2,
        Both = Forward | Backward
    }

    public sealed class LineMarkerInput
    {
        public string Line;
        public P3 Position;
        /// <summary>Points along the track. Its length does not matter.</summary>
        public P3 Forward;
        public LineDirection Direction = LineDirection.Both;
    }

    public sealed class StationInput { public string Name; public bool Major; public P3 Position; }

    public sealed class BuildResult
    {
        public RailMap Map;
        public int IgnoredPieces;
        public int LooseLineMarkers;
        public int LooseStations;
        public int LooseIgnoreMarkers;
    }

    /// <summary>
    /// Turns loose track pieces into map lines.
    /// Track ends that touch are joined into a graph and every line marker becomes a point on it. The stretches between
    /// junctions, markers and track ends are "sections", and each section has one set of colors.
    ///
    /// A color leaves its marker in the marker's direction and stops at the next marker, whatever color that has. At a
    /// switch it goes where a train could go without reversing. Where several colors cover a section they share its
    /// width. Sections that no color runs into take the color of the nearest switch, so one marker is enough for a
    /// network with sidings. Nothing depends on the order in which markers were built.
    /// </summary>
    public sealed partial class RailMapBuilder
    {
        /// <summary>How close two track ends must be to count as joined, in metres.</summary>
        public float JoinTolerance = 0.5f;
        /// <summary>How close a marker must be to a track to count as attached, in metres.</summary>
        public const float AttachDistance = 3f;
        /// <summary>A marker on a joint belongs to the pieces on both sides, so allow this much more than the nearest.</summary>
        private const float SameDistance = 0.3f;
        public float SimplifyTolerance = 0.35f;

        private sealed class Edge
        {
            public int Piece;
            public P3[] Path;
            public int A, B;
            public float Length;
            public bool Used;
            public TrackKind Kind;
            public PieceInfo Info;
            /// <summary>At a switch, 0 for the first path and 1 for the second.</summary>
            public int Branch;
            /// <summary>Point A is where the two paths of a switch meet.</summary>
            public bool Trunk;
            /// <summary>Where the edge lies: its section, the distance from the section's start, and which way.</summary>
            public int Section;
            public float Offset;
            public bool Reversed;
        }

        private sealed class Section
        {
            public readonly List<P3> Points = new List<P3>();
            public readonly List<Edge> Edges = new List<Edge>();
            public readonly List<int> Colors = new List<int>();
            public float Length;
            public int StartNode, EndNode;
            /// <summary>The second and later colors go on the other side when this is set.</summary>
            public bool Flipped;

            /// <summary>Direction of the track at a distance from the start, with a length of 1.</summary>
            public P3 Direction(float along)
            {
                for (int i = 1; i < Points.Count; i++)
                {
                    P3 a = Points[i - 1], b = Points[i];
                    float d = P3.Distance(a, b);
                    if (d > 1e-4f && (d >= along || i == Points.Count - 1)) return Unit(new P3(b.X - a.X, b.Y - a.Y, b.Z - a.Z));
                    along -= d;
                }
                return Unit(Leaving(true));
            }

            /// <summary>Direction in which the track leaves the given end.</summary>
            public P3 Leaving(bool start)
            {
                int n = Points.Count;
                P3 from = Points[start ? 0 : n - 1];
                for (int i = 1; i < n; i++)
                {
                    P3 to = Points[start ? i : n - 1 - i];
                    if (P3.Distance(from, to) > 0.05f) return new P3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
                }
                return default;
            }
        }

        /// <summary>One end of a section, seen from the node it touches.</summary>
        private struct End
        {
            public int Section;
            public bool Start;
            public End(int section, bool start) { Section = section; Start = start; }
        }

        private readonly List<Edge> _edges = new List<Edge>();
        private readonly List<P3> _nodes = new List<P3>();
        private readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        private List<int>[] _nodeEdges;
        private List<Section> _sections;
        private List<End>[] _ends;
        private bool[] _marked;
        private int _pieces;

        /// <summary>
        /// Adds a track piece. A switch is two paths that share an end; a crossing is two that do not.
        /// </summary>
        public void AddPiece(params P3[][] paths) => AddPiece(TrackKind.Straight, paths);

        public void AddPiece(TrackKind kind, params P3[][] paths) => AddPiece(kind, new PieceInfo(), paths);

        public void AddPiece(TrackKind kind, PieceInfo info, params P3[][] paths)
        {
            int piece = _pieces++;
            for (int i = 0; i < paths.Length; i++)
            {
                P3[] path = paths[i];
                if (path.Length < 2) continue;
                float length = Geometry.Length(path);
                if (length >= 0.05f) _edges.Add(new Edge { Piece = piece, Path = path, Length = length, Kind = kind, Info = info, Branch = i, Trunk = info.Switch });
            }
        }

        /// <summary>Call once, after all pieces have been added.</summary>
        public BuildResult Build(List<LinePreset> presets, IEnumerable<LineMarkerInput> markers,
            IEnumerable<StationInput> stations, IEnumerable<P3> ignoreMarkers = null)
        {
            var result = new BuildResult { Map = new RailMap { Presets = presets } };
            Join();

            var placed = new List<KeyValuePair<int, LineMarkerInput>>();
            foreach (LineMarkerInput marker in markers)
            {
                Edge edge = Nearest(marker.Position, out _, out float along);
                if (edge == null) result.LooseLineMarkers++;
                else placed.Add(new KeyValuePair<int, LineMarkerInput>(NodeOn(edge, along), marker));
            }

            List<StationInput> allStations = stations.ToList();
            Ignore((ignoreMarkers ?? Enumerable.Empty<P3>()).ToList(), new HashSet<int>(placed.Select(p => p.Key)), allStations.ConvertAll(s => s.Position), result);
            // A marker on track that is gone colors nothing.
            if (result.Map.Ignored.Count > 0)
            {
                var left = new HashSet<int>(_edges.SelectMany(e => new[] { e.A, e.B }));
                result.LooseLineMarkers += placed.RemoveAll(p => !left.Contains(p.Key));
            }

            var stationMarkers = new List<P3>();
            foreach (StationInput station in allStations)
            {
                P3 position = station.Position;
                stationMarkers.Add(position);
                if (Nearest(station.Position, out P3 closest, out _) != null) position = closest;
                else result.LooseStations++;
                result.Map.Stations.Add(new MapStation
                {
                    Name = station.Name ?? "", Major = station.Major, Position = new P2(position.X, position.Z)
                });
            }

            FindSections(placed);
            RunColors(presets, placed);
            FillFromSwitches();
            foreach (Section s in _sections) s.Colors.Sort();
            FindTravelTimes(result.Map.Stations, stationMarkers);
            AlignSides();
            foreach (Section s in _sections)
            {
                int[] colors = s.Colors.ToArray();
                if (s.Flipped) Array.Reverse(colors);
                result.Map.Lines.Add(new MapLine
                {
                    Presets = colors,
                    Points = Geometry.Simplify(s.Points, SimplifyTolerance)
                });
            }
            return result;
        }

        private readonly HashSet<string> _ignoredRails = new HashSet<string>();

        /// <summary>
        /// Leaves the whole line of track at every ignore marker off the map. A track system of its own, without line markers
        /// and stations, goes as a whole. Of any other only the stretch up to the next switch, line marker or station goes, so
        /// that one marker cannot remove a network.
        /// </summary>
        private void Ignore(List<P3> ignoreMarkers, HashSet<int> lineMarkers, List<P3> stations, BuildResult result)
        {
            if (ignoreMarkers.Count == 0) return;
            var atNode = new List<Edge>[_nodes.Count];
            for (int i = 0; i < atNode.Length; i++) atNode[i] = new List<Edge>(2);
            foreach (Edge e in _edges)
            {
                atNode[e.A].Add(e);
                if (e.B != e.A) atNode[e.B].Add(e);
            }

            // Number the track systems.
            var system = new Dictionary<Edge, int>();
            int systems = 0;
            foreach (Edge first in _edges)
            {
                if (system.ContainsKey(first)) continue;
                var open = new Stack<Edge>();
                system[first] = systems;
                open.Push(first);
                while (open.Count > 0)
                {
                    Edge e = open.Pop();
                    foreach (int node in new[] { e.A, e.B })
                    foreach (Edge next in atNode[node])
                    {
                        if (system.ContainsKey(next)) continue;
                        system[next] = systems;
                        open.Push(next);
                    }
                }
                systems++;
            }

            var lined = new HashSet<int>(lineMarkers.SelectMany(n => atNode[n]).Select(e => system[e]));
            // A station near somebody's own rails belongs to the network, although those rails may be closer.
            var stops = new HashSet<Edge>();
            foreach (P3 station in stations)
            {
                List<KeyValuePair<float, Edge>> near = Within(station, StationReach);
                if (near.Exists(n => lined.Contains(system[n.Value]))) near.RemoveAll(n => !lined.Contains(system[n.Value]));
                if (near.Count > 0) stops.Add(near.OrderBy(n => n.Key).First().Value);
            }
            var network = new HashSet<int>(lined.Concat(stops.Select(e => system[e])));

            var ignored = new HashSet<Edge>();
            var gone = new HashSet<int>();
            foreach (P3 marker in ignoreMarkers)
            {
                List<KeyValuePair<float, Edge>> near = Within(marker, AttachDistance);
                if (near.Count == 0) { result.LooseIgnoreMarkers++; continue; }
                float limit = near.Min(n => n.Key) + SameDistance;
                List<Edge> here = near.Where(n => n.Key <= limit).Select(n => n.Value).ToList();
                // Where a siding begins, the marker means the siding and not the switch.
                if (here.Exists(e => !e.Info.Switch)) here.RemoveAll(e => e.Info.Switch);
                foreach (Edge e in here)
                {
                    ignored.Add(e);
                    if (!network.Contains(system[e])) gone.Add(system[e]);
                    else if (!e.Info.Switch)
                    {
                        Follow(e, e.A);
                        Follow(e, e.B);
                    }
                }
            }

            void Follow(Edge from, int node)
            {
                var seen = new HashSet<Edge> { from };
                while (!lineMarkers.Contains(node) && atNode[node].Count == 2)
                {
                    Edge next = atNode[node][0] == from ? atNode[node][1] : atNode[node][0];
                    if (next.Info.Switch || stops.Contains(next) || !seen.Add(next)) return;
                    ignored.Add(next);
                    node = next.A == node ? next.B : next.A;
                    from = next;
                }
            }

            ignored.UnionWith(_edges.Where(e => gone.Contains(system[e])));
            if (ignored.Count == 0) return;
            foreach (Edge e in _edges) if (ignored.Contains(e)) result.Map.Ignored.Add(e.Path);
            _edges.RemoveAll(ignored.Contains);
            // The other track of a crossing stays, and so does the rest of a piece with a line marker on it.
            var kept = new HashSet<int>(_edges.Select(e => e.Piece));
            List<Edge> whole = ignored.Where(e => !kept.Contains(e.Piece)).ToList();
            result.IgnoredPieces = whole.Select(e => e.Piece).Distinct().Count();
            _ignoredRails.UnionWith(whole.Select(e => e.Info.Id).Where(id => id.Length > 0));
        }

        private List<KeyValuePair<float, Edge>> Within(P3 place, float reach)
        {
            var near = new List<KeyValuePair<float, Edge>>();
            foreach (Edge e in _edges)
            {
                if (P3.Distance(e.Path[0], place) - e.Length > reach) continue;
                float d = Geometry.ClosestOnPath(e.Path, place, out _, out _);
                if (d <= reach) near.Add(new KeyValuePair<float, Edge>(d, e));
            }
            return near;
        }

        private void Join()
        {
            var atNode = new List<List<Edge>>();
            _edges.RemoveAll(edge =>
            {
                edge.A = NodeAt(edge.Path[0]);
                edge.B = NodeAt(edge.Path[edge.Path.Length - 1]);
                while (atNode.Count < _nodes.Count) atNode.Add(new List<Edge>());
                // The same piece built twice on one spot would otherwise look like a junction.
                foreach (Edge o in atNode[edge.A])
                {
                    bool sameEnds = (o.A == edge.A && o.B == edge.B) || (o.A == edge.B && o.B == edge.A);
                    if (sameEnds && P3.Distance(Middle(o), Middle(edge)) < JoinTolerance) return true;
                }
                atNode[edge.A].Add(edge);
                if (edge.B != edge.A) atNode[edge.B].Add(edge);
                return false;
            });
        }

        private static P3 Middle(Edge edge) => PointAt(edge.Path, edge.Length / 2f, out _);

        /// <summary>The point at a distance along a path, and the index of the path point after it.</summary>
        private static P3 PointAt(P3[] path, float along, out int next)
        {
            for (next = 1; next < path.Length; next++)
            {
                float d = P3.Distance(path[next - 1], path[next]);
                if (d >= along && d > 0f) return P3.Lerp(path[next - 1], path[next], along / d);
                along -= d;
            }
            next = path.Length - 1;
            return path[next];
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

        /// <summary>The node for a marker: the end of the piece when it is there, otherwise a new one in the piece.</summary>
        private int NodeOn(Edge edge, float along)
        {
            if (along <= JoinTolerance) return edge.A;
            if (along >= edge.Length - JoinTolerance) return edge.B;
            P3 cut = PointAt(edge.Path, along, out int next);
            int node = _nodes.Count;
            _nodes.Add(cut);
            P3[] rest = new[] { cut }.Concat(edge.Path.Skip(next)).ToArray();
            _edges.Add(new Edge { Piece = edge.Piece, Kind = edge.Kind, Info = edge.Info, Branch = edge.Branch, Path = rest, A = node, B = edge.B, Length = edge.Length - along });
            edge.Path = edge.Path.Take(next).Concat(new[] { cut }).ToArray();
            edge.B = node;
            edge.Length = along;
            return node;
        }

        private void FindSections(List<KeyValuePair<int, LineMarkerInput>> markers)
        {
            _marked = new bool[_nodes.Count];
            foreach (var m in markers) _marked[m.Key] = true;
            _nodeEdges = new List<int>[_nodes.Count];
            _ends = new List<End>[_nodes.Count];
            for (int i = 0; i < _nodes.Count; i++) { _nodeEdges[i] = new List<int>(2); _ends[i] = new List<End>(2); }
            for (int i = 0; i < _edges.Count; i++)
            {
                _nodeEdges[_edges[i].A].Add(i);
                _nodeEdges[_edges[i].B].Add(i);
            }

            _sections = new List<Section>();
            // Sections start at track ends, junctions and markers. What is left after that can only be closed loops.
            for (int pass = 0; pass < 2; pass++)
            for (int node = 0; node < _nodes.Count; node++)
            {
                if (pass == 0 && !IsBreak(node)) continue;
                foreach (int first in _nodeEdges[node])
                {
                    if (_edges[first].Used) continue;
                    var s = new Section { StartNode = node };
                    int current = first, at = node;
                    while (true)
                    {
                        Edge e = _edges[current];
                        e.Used = true;
                        bool reversed = e.A != at;
                        for (int k = 0; k < e.Path.Length; k++)
                            s.Points.Add(e.Path[reversed ? e.Path.Length - 1 - k : k]);
                        e.Section = _sections.Count;
                        e.Offset = s.Length;
                        e.Reversed = reversed;
                        s.Edges.Add(e);
                        s.Length += e.Length;
                        at = reversed ? e.A : e.B;
                        if (IsBreak(at)) break;
                        int next = _nodeEdges[at][0] == current ? _nodeEdges[at][1] : _nodeEdges[at][0];
                        if (_edges[next].Used) break;
                        current = next;
                    }
                    s.EndNode = at;
                    _ends[s.StartNode].Add(new End(_sections.Count, true));
                    _ends[s.EndNode].Add(new End(_sections.Count, false));
                    _sections.Add(s);
                }
            }
        }

        private bool IsBreak(int node) => _marked[node] || _nodeEdges[node].Count != 2;

        private static float Dot(P3 a, P3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        /// <summary>Whether a train arriving over one section end can leave over another without reversing.</summary>
        private bool Continues(End from, End to)
        {
            if (from.Section == to.Section && from.Start == to.Start) return false;
            return Dot(_sections[from.Section].Leaving(from.Start), _sections[to.Section].Leaving(to.Start)) < 0f;
        }

        private void RunColors(List<LinePreset> presets, List<KeyValuePair<int, LineMarkerInput>> markers)
        {
            var starts = new Dictionary<int, List<End>>();
            foreach (var m in markers)
            {
                LineMarkerInput marker = m.Value;
                int color = presets.FindIndex(p => string.Equals(p.Name, marker.Line, StringComparison.OrdinalIgnoreCase));
                // A line that was removed from the list still stops other colors, but has none of its own.
                if (color < 0) continue;
                if (!starts.TryGetValue(color, out List<End> list)) starts[color] = list = new List<End>();
                foreach (End end in _ends[m.Key])
                {
                    bool forward = Dot(_sections[end.Section].Leaving(end.Start), marker.Forward) >= 0f;
                    if ((marker.Direction & (forward ? LineDirection.Forward : LineDirection.Backward)) != 0) list.Add(end);
                }
            }

            foreach (var color in starts)
            {
                var seen = new HashSet<End>();
                var open = new Stack<End>(color.Value);
                while (open.Count > 0)
                {
                    End enter = open.Pop();
                    if (!seen.Add(enter)) continue;
                    Section s = _sections[enter.Section];
                    if (!s.Colors.Contains(color.Key)) s.Colors.Add(color.Key);
                    int node = enter.Start ? s.EndNode : s.StartNode;
                    if (_marked[node]) continue;
                    var exit = new End(enter.Section, !enter.Start);
                    foreach (End next in _ends[node]) if (Continues(exit, next)) open.Push(next);
                }
            }
        }

        /// <summary>Gives sections without a color the color of the nearest switch.</summary>
        private void FillFromSwitches()
        {
            var open = new SortedSet<OpenNode>();
            int order = 0;
            for (int node = 0; node < _nodes.Count; node++)
            {
                if (_marked[node] || _ends[node].Count < 3) continue;
                var votes = _ends[node].SelectMany(e => _sections[e.Section].Colors).ToList();
                if (votes.Count == 0) continue;
                int color = votes.GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
                open.Add(new OpenNode { Order = order++, Node = node, Color = color });
            }
            var reached = new HashSet<int>();
            while (open.Count > 0)
            {
                OpenNode n = open.Min;
                open.Remove(n);
                if (!reached.Add(n.Node)) continue;
                foreach (End end in _ends[n.Node])
                {
                    Section s = _sections[end.Section];
                    if (s.Colors.Count > 0) continue;
                    s.Colors.Add(n.Color);
                    int far = end.Start ? s.EndNode : s.StartNode;
                    if (!_marked[far])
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

        /// <summary>Keeps shared colors on the same side of the track where one section runs on into the next.</summary>
        private void AlignSides()
        {
            var done = new bool[_sections.Count];
            var open = new Queue<int>();
            for (int first = 0; first < _sections.Count; first++)
            {
                if (done[first] || _sections[first].Colors.Count < 2) continue;
                done[first] = true;
                open.Enqueue(first);
                while (open.Count > 0)
                {
                    int index = open.Dequeue();
                    Section s = _sections[index];
                    foreach (bool start in new[] { true, false })
                    foreach (End next in _ends[start ? s.StartNode : s.EndNode])
                    {
                        Section o = _sections[next.Section];
                        if (done[next.Section] || !o.Colors.SequenceEqual(s.Colors) || !Continues(new End(index, start), next)) continue;
                        done[next.Section] = true;
                        // Two sections that both start here, or both end here, are drawn in opposite directions.
                        o.Flipped = start == next.Start ? !s.Flipped : s.Flipped;
                        open.Enqueue(next.Section);
                    }
                }
            }
        }
    }
}
