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
        public List<P2> Points;
    }

    public sealed class MapStation
    {
        public string Name;
        public bool Major;
        public P2 Position;
    }

    /// <summary>The finished map: what is saved on the server and sent to every player.</summary>
    public sealed class RailMap
    {
        private const int FormatVersion = 2;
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
                Stations = Stations,
                Ignored = Ignored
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
                        foreach (var p in l.Points) { w.Write(p.X); w.Write(p.Z); }
                    }
                    w.Write(Stations.Count);
                    foreach (var s in Stations)
                    {
                        w.Write(s.Name); w.Write(s.Major); w.Write(s.Position.X); w.Write(s.Position.Z);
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
                    var line = new MapLine { Points = new List<P2>() };
                    // Version 1 had exactly one line per track, or -1.
                    var presets = new int[version == 1 ? 1 : Count(r)];
                    for (int k = 0; k < presets.Length; k++) presets[k] = r.ReadInt32();
                    line.Presets = Array.FindAll(presets, p => p >= 0 && p < map.Presets.Count);
                    for (int k = 0, m = Count(r); k < m; k++) line.Points.Add(new P2(r.ReadSingle(), r.ReadSingle()));
                    map.Lines.Add(line);
                }
                for (int i = 0, n = Count(r); i < n; i++)
                    map.Stations.Add(new MapStation
                    {
                        Name = r.ReadString(), Major = r.ReadBoolean(), Position = new P2(r.ReadSingle(), r.ReadSingle())
                    });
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
