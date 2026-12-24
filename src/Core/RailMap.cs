using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace RuneRailsMetroMap.Core
{
    public sealed class LinePreset
    {
        public string Name;
        /// <summary>0xRRGGBB</summary>
        public int Color;
        public LinePreset(string name, int color) { Name = name; Color = color; }
    }

    public sealed class MapLine
    {
        /// <summary>
        /// Indexes into <see cref="RailMap.Presets"/>, empty for a track without a line. Several lines share the width,
        /// from left to right in the direction of <see cref="Points"/>.
        /// </summary>
        public int[] Presets = new int[0];
        public List<P3> Points;

        /// <summary>The points, at a given height when they have none. Maps from before version 4 do not.</summary>
        public IReadOnlyList<P3> Level(float y) => float.IsNaN(Points[0].Y) ? Points.ConvertAll(p => new P3(p.X, y, p.Z)) : Points;
    }

    public sealed class MapStation
    {
        public string Name;
        public bool Major;
        public P2 Position;
        /// <summary>The lines that stop here, as indexes into <see cref="RailMap.Presets"/>.</summary>
        public int[] Lines = new int[0];
        /// <summary>Where trains can go from here: one entry for each line and direction that leads to a station.</summary>
        public List<Departure> Departures = new List<Departure>();
    }

    public sealed class Departure
    {
        /// <summary>Index into <see cref="RailMap.Presets"/>, or -1 for track without a line.</summary>
        public int Preset;
        /// <summary>The way the track leaves the station, with a length of 1.</summary>
        public P3 Heading;
        /// <summary>Nearest first.</summary>
        public List<Stop> Stops = new List<Stop>();
    }

    public struct Stop
    {
        /// <summary>Index into <see cref="RailMap.Stations"/>.</summary>
        public int Station;
        /// <summary>Travel time in real seconds, without waiting anywhere on the way.</summary>
        public float Seconds;
    }

    /// <summary>The finished map: what is saved on the server and sent to every player.</summary>
    public sealed class RailMap
    {
        private const int FormatVersion = 4;
        private const int MaxCount = 1000000;

        public List<LinePreset> Presets = new List<LinePreset>();
        public List<MapLine> Lines = new List<MapLine>();
        public List<MapStation> Stations = new List<MapStation>();
        /// <summary>Tracks left off the map. Trains on them are left off too.</summary>
        public List<P3[]> Ignored = new List<P3[]>();

        /// <summary>Takes over a changed list of lines. Tracks keep their line by name.</summary>
        public RailMap WithPresets(List<LinePreset> presets)
        {
            int[] moved = Presets.Select(old => presets.FindIndex(p =>
                string.Equals(p.Name, old.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
            return new RailMap
            {
                Presets = presets,
                Lines = Lines.ConvertAll(l => new MapLine
                {
                    Points = l.Points, Presets = l.Presets.Select(i => moved[i]).Where(i => i >= 0).ToArray()
                }),
                Stations = Stations.ConvertAll(s => new MapStation
                {
                    Name = s.Name, Major = s.Major, Position = s.Position,
                    Lines = s.Lines.Select(i => moved[i]).Where(i => i >= 0).ToArray(),
                    Departures = s.Departures.Where(d => d.Preset < 0 || moved[d.Preset] >= 0).Select(d => new Departure
                    {
                        Preset = d.Preset < 0 ? -1 : moved[d.Preset], Heading = d.Heading, Stops = d.Stops
                    }).ToList()
                }),
                Ignored = Ignored
            };
        }

        /// <summary>The station on the map that a marker in the world stands for, or null when the map is older.</summary>
        public MapStation FindStation(float x, float z, string name)
        {
            // Markers beside a track are moved onto it.
            const float reach = RailMapBuilder.AttachDistance + 0.5f;
            MapStation best = null;
            float bestScore = float.MaxValue;
            foreach (MapStation s in Stations)
            {
                float dx = s.Position.X - x, dz = s.Position.Z - z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d > reach) continue;
                // It may have been renamed since. With several to choose from, the name decides.
                if (s.Name != name) d += reach;
                if (d < bestScore) { bestScore = d; best = s; }
            }
            return best;
        }

        /// <summary>The line of the track closest to a place, or -1.</summary>
        /// <param name="wanted">The lines to choose from.</param>
        /// <param name="first">Decides where several lines share the closest track: earlier ones win.</param>
        public int NearestLine(P3 place, float reach, ICollection<int> wanted, IList<int> first)
        {
            MapLine nearest = null;
            foreach (MapLine line in Lines)
            {
                if (!line.Presets.Any(wanted.Contains) || line.Points.Count < 2) continue;
                IReadOnlyList<P3> path = line.Level(place.Y);
                float d = Geometry.ClosestOnPath(path, place, out _, out _);
                if (d > reach) continue;
                reach = d;
                nearest = line;
            }
            if (nearest == null) return -1;
            int[] shared = nearest.Presets.Where(wanted.Contains).ToArray();
            foreach (int line in first) if (shared.Contains(line)) return line;
            return shared.Min();
        }

        /// <summary>
        /// Whether a place is on track that is left off the map. Where that crosses track of the map, the map's track counts.
        /// </summary>
        public bool IsIgnored(P3 place, float reach)
        {
            float nearest = float.MaxValue;
            foreach (P3[] path in Ignored) nearest = Math.Min(nearest, Geometry.ClosestOnPath(path, place, out _, out _));
            // Lines are drawn a little simpler than the track is.
            return nearest <= reach && !Lines.Exists(l => l.Points.Count > 1 && Geometry.ClosestOnPath(l.Level(place.Y), place, out _, out _) <= nearest + 0.1f);
        }

        /// <summary>
        /// All lines of the track at a place, in the order of the settings. Empty when there is no track or it has no line.
        /// </summary>
        public int[] LinesAt(P3 place, float reach)
        {
            MapLine nearest = null;
            foreach (MapLine line in Lines)
            {
                if (line.Points.Count < 2) continue;
                IReadOnlyList<P3> path = line.Level(place.Y);
                float d = Geometry.ClosestOnPath(path, place, out _, out _);
                if (d > reach) continue;
                reach = d;
                nearest = line;
            }
            return nearest == null ? new int[0] : nearest.Presets.OrderBy(p => p).ToArray();
        }

        /// <summary>A small made-up network, shown on a Rail Map while it is being placed.</summary>
        public static RailMap Sample(string station)
        {
            MapLine Line(int preset, params float[] xz)
            {
                var line = new MapLine { Presets = new[] { preset }, Points = new List<P3>() };
                for (int i = 0; i < xz.Length; i += 2) line.Points.Add(new P3(xz[i], 0f, xz[i + 1]));
                return line;
            }
            MapStation Stop(string name, bool major, float x, float z, params int[] lines) =>
                new MapStation { Name = name, Major = major, Position = new P2(x, z), Lines = lines };
            return new RailMap
            {
                Presets = LinePresets.Parse(LinePresets.Default),
                Lines =
                {
                    Line(0, -300, 0, 300, 0),
                    Line(1, 0, 0, 0, 120, 100, 220, 260, 220),
                    Line(3, 0, 0, -120, -120, -120, -240, 200, -240)
                },
                Stations =
                {
                    Stop(station, true, 0, 0, 0, 1, 3), Stop("", false, -300, 0), Stop("", false, 300, 0),
                    Stop("", false, 260, 220), Stop("", false, 200, -240)
                }
            };
        }

        public byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(new GZipStream(ms, CompressionLevel.Optimal, true), Encoding.UTF8))
                {
                    w.Write(FormatVersion);
                    w.Write(Presets.Count);
                    foreach (var p in Presets) { w.Write(p.Name); w.Write(p.Color); }
                    w.Write(Lines.Count);
                    foreach (var l in Lines)
                    {
                        w.Write(l.Presets.Length);
                        foreach (int preset in l.Presets) w.Write(preset);
                        w.Write(l.Points.Count);
                        foreach (var p in l.Points) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
                    }
                    w.Write(Stations.Count);
                    foreach (var s in Stations)
                    {
                        w.Write(s.Name); w.Write(s.Major); w.Write(s.Position.X); w.Write(s.Position.Z);
                        w.Write(s.Lines.Length);
                        foreach (int line in s.Lines) w.Write(line);
                        w.Write(s.Departures.Count);
                        foreach (var d in s.Departures)
                        {
                            w.Write(d.Preset); w.Write(d.Heading.X); w.Write(d.Heading.Y); w.Write(d.Heading.Z);
                            w.Write(d.Stops.Count);
                            foreach (var stop in d.Stops) { w.Write(stop.Station); w.Write(stop.Seconds); }
                        }
                    }
                    w.Write(Ignored.Count);
                    foreach (var path in Ignored)
                    {
                        w.Write(path.Length);
                        foreach (var p in path) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
                    }
                }
                return ms.ToArray();
            }
        }

        public static RailMap Deserialize(byte[] data)
        {
            var map = new RailMap();
            using (var r = new BinaryReader(new GZipStream(new MemoryStream(data), CompressionMode.Decompress), Encoding.UTF8))
            {
                int version = r.ReadInt32();
                if (version < 1 || version > FormatVersion) throw new InvalidDataException("Unknown rail map version " + version);
                for (int i = 0, n = Count(r); i < n; i++) map.Presets.Add(new LinePreset(r.ReadString(), r.ReadInt32()));
                for (int i = 0, n = Count(r); i < n; i++)
                {
                    var line = new MapLine { Points = new List<P3>() };
                    // Version 1 had exactly one line per track, or -1.
                    var presets = new int[version == 1 ? 1 : Count(r)];
                    for (int k = 0; k < presets.Length; k++) presets[k] = r.ReadInt32();
                    line.Presets = Array.FindAll(presets, p => p >= 0 && p < map.Presets.Count);
                    for (int k = 0, m = Count(r); k < m; k++) 
                        line.Points.Add(new P3(r.ReadSingle(), version < 4 ? float.NaN : r.ReadSingle(), r.ReadSingle()));
                    map.Lines.Add(line);
                }
                int stations = Count(r);
                for (int i = 0; i < stations; i++)
                {
                    var station = new MapStation
                    {
                        Name = r.ReadString(), Major = r.ReadBoolean(), Position = new P2(r.ReadSingle(), r.ReadSingle())
                    };
                    map.Stations.Add(station);
                    station.Lines = new int[version < 4 ? 0 : Count(r)];
                    for (int k = 0; k < station.Lines.Length; k++) station.Lines[k] = r.ReadInt32();
                    station.Lines = Array.FindAll(station.Lines, l => l >= 0 && l < map.Presets.Count);
                    for (int k = 0, m = version < 3 ? 0 : Count(r); k < m; k++)
                    {
                        var d = new Departure { Preset = r.ReadInt32(), Heading = new P3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
                        for (int j = 0, stops = Count(r); j < stops; j++)
                        {
                            var stop = new Stop { Station = r.ReadInt32(), Seconds = r.ReadSingle() };
                            if (stop.Station >= 0 && stop.Station < stations) d.Stops.Add(stop);
                        }
                        if (d.Preset < map.Presets.Count) station.Departures.Add(d);
                    }
                    if (version == 3) station.Lines = station.Departures.Select(d => d.Preset).Where(l => l >= 0).Distinct().ToArray();
                }
                if (version == 1) return map;
                for (int i = 0, n = Count(r); i < n; i++)
                {
                    var path = new P3[Count(r)];
                    for (int k = 0; k < path.Length; k++) path[k] = new P3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    map.Ignored.Add(path);
                }
            }
            return map;
        }

        private static int Count(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > MaxCount) throw new InvalidDataException("Corrupt rail map");
            return n;
        }
    }
}
