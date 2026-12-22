using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
        /// <summary>Index into <see cref="RailMap.Presets"/>, or -1 for a track without a line.</summary>
        public int Preset;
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
        private const int FormatVersion = 1;
        private const int MaxCount = 1000000;

        public List<LinePreset> Presets = new List<LinePreset>();
        public List<MapLine> Lines = new List<MapLine>();
        public List<MapStation> Stations = new List<MapStation>();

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
                        w.Write(l.Preset);
                        w.Write(l.Points.Count);
                        foreach (var p in l.Points) { w.Write(p.X); w.Write(p.Z); }
                    }
                    w.Write(Stations.Count);
                    foreach (var s in Stations)
                    {
                        w.Write(s.Name); w.Write(s.Major); w.Write(s.Position.X); w.Write(s.Position.Z);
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
                if (version != FormatVersion) throw new InvalidDataException("Unknown rail map version " + version);
                for (int i = 0, n = Count(r); i < n; i++) map.Presets.Add(new LinePreset(r.ReadString(), r.ReadInt32()));
                for (int i = 0, n = Count(r); i < n; i++)
                {
                    var line = new MapLine { Preset = r.ReadInt32(), Points = new List<P2>() };
                    if (line.Preset >= map.Presets.Count) line.Preset = -1;
                    for (int k = 0, m = Count(r); k < m; k++) line.Points.Add(new P2(r.ReadSingle(), r.ReadSingle()));
                    map.Lines.Add(line);
                }
                for (int i = 0, n = Count(r); i < n; i++)
                    map.Stations.Add(new MapStation
                    {
                        Name = r.ReadString(), Major = r.ReadBoolean(), Position = new P2(r.ReadSingle(), r.ReadSingle())
                    });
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
