using System;
using System.Collections.Generic;
using System.Linq;
using RuneRailsMetroMap.Core;

static class Program
{
    static int _failed;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "ok   " : "FAIL ") + name); if (!ok) _failed++; }
    static P3 P(float x, float z, float y = 0) => new P3(x, y, z);
    static void Track(RailMapBuilder b, P3 from, P3 to, float step = 2f)
    {
        int n = (int)Math.Round(P3.Distance(from, to) / step);
        for (int i = 0; i < n; i++) b.AddPath(new[] { P3.Lerp(from, to, i / (float)n), P3.Lerp(from, to, (i + 1) / (float)n) });
    }
    static LineMarkerInput M(string line, float x, float z) => new LineMarkerInput { Line = line, Position = P(x, z) };
    static readonly StationInput[] NoStations = new StationInput[0];
    static List<LinePreset> Presets() => LinePresets.Parse(LinePresets.DefaultFile);
    static float Len(MapLine l) { float s = 0; for (int i = 0; i + 1 < l.Points.Count; i++) s += P3.Distance(P(l.Points[i].X, l.Points[i].Z), P(l.Points[i + 1].X, l.Points[i + 1].Z)); return s; }
    static float LenOf(RailMap m, string name) => m.Lines.Where(l => (l.Preset < 0 ? null : m.Presets[l.Preset].Name) == name).Sum(Len);
    static bool Near(float a, float b) => Math.Abs(a - b) < 0.1f;

    static int Main()
    {
        var presets = Presets();
        Check(string.Join(",", presets.Select(p => p.Name)) == "Red,Green,Yellow,Blue,Orange,Silver,Purple", "default presets");
        var warnings = new List<string>();
        var custom = LinePresets.Parse("Red=#f00\r\nBay Line : 00ff10\nbad\nred = #000000\nX = #12\n", warnings.Add);
        Check(custom.Count == 2 && custom[0].Color == 0xff0000 && custom[1].Name == "Bay Line" && custom[1].Color == 0x00ff10 && warnings.Count == 3, "custom presets and warnings");

        var b = new RailMapBuilder();
        Track(b, P(0, 0), P(100, 0));
        var r = b.Build(presets, new LineMarkerInput[0], NoStations);
        Check(r.Map.Lines.Count == 1 && r.Map.Lines[0].Points.Count == 2 && r.Map.Lines[0].Preset == -1, "straight track is one default segment");

        b = new RailMapBuilder(); // main line, branch at x=50
        Track(b, P(0, 0), P(100, 0)); Track(b, P(50, 0), P(50, 40));
        r = b.Build(presets, new[] { M("Red", 10, 0.5f) }, NoStations);
        Check(Near(LenOf(r.Map, "Red"), 140), "one marker colors the whole network");
        r = Rebuild(x => { Track(x, P(0, 0), P(100, 0)); Track(x, P(50, 0), P(50, 40)); }, M("Red", 10, 0), M("Blue", 50, 30));
        Check(Near(LenOf(r.Map, "Red"), 100) && Near(LenOf(r.Map, "Blue"), 40), "branch marker recolors from the junction");

        r = Rebuild(x => Track(x, P(0, 0), P(100, 0)), M("Red", 0, 0), M("Blue", 100, 0));
        Check(Near(LenOf(r.Map, "Red"), 50) && Near(LenOf(r.Map, "Blue"), 50), "two markers on one stretch meet halfway");

        r = Rebuild(x => { Track(x, P(-10, 0), P(0, 0)); Track(x, P(0, 0), P(10, 0)); Track(x, P(0, -10), P(0, 0) ); }, M("Red", -5, 0));
        Check(Near(LenOf(r.Map, "Red"), 30), "T junction");

        r = Rebuild(x => { x.AddPath(new[] { P(-2, 0), P(2, 0) }); x.AddPath(new[] { P(0, -2), P(0, 2) }); Track(x, P(2, 0), P(10, 0)); Track(x, P(0, 2), P(0, 10)); }, M("Red", 8, 0));
        Check(Near(LenOf(r.Map, "Red"), 12) && Near(LenOf(r.Map, null), 12), "a crossing does not join its two tracks");

        r = Rebuild(x => { Track(x, P(0, 0), P(20, 0)); Track(x, new P3(0, 6, 0), new P3(20, 6, 0)); }, M("Red", 10, 0));
        Check(Near(LenOf(r.Map, "Red"), 20) && Near(LenOf(r.Map, null), 20), "bridge above is separate");

        Action<RailMapBuilder> square = x => { Track(x, P(0, 0), P(40, 0)); Track(x, P(40, 0), P(40, 40)); Track(x, P(40, 40), P(0, 40)); Track(x, P(0, 40), P(0, 0)); };
        r = Rebuild(square, M("Green", 20, 0));
        Check(Near(LenOf(r.Map, "Green"), 160), "closed loop");
        r = Rebuild(square, M("Green", 20, 0), M("Red", 20, 40));
        Check(Near(LenOf(r.Map, "Green"), 80) && Near(LenOf(r.Map, "Red"), 80), "closed loop with two markers");

        r = Rebuild(x => { Track(x, P(0, 0), P(10, 0)); Track(x, P(0, 0), P(10, 0)); }, M("Red", 5, 0));
        Check(Near(LenOf(r.Map, "Red"), 10), "stacked duplicate pieces count once");

        r = Rebuild(x => Track(x, P(0, 0), P(10, 0)), M("Red", 5, 20), M("Removed line", 5, 0));
        Check(r.LooseLineMarkers == 1 && Near(LenOf(r.Map, null), 10), "loose marker and removed preset");

        b = new RailMapBuilder(); Track(b, P(0, 0), P(10, 0));
        r = b.Build(presets, new LineMarkerInput[0], new[] { new StationInput { Name = "Høyvik", Major = true, Position = P(4, 1.5f) }, new StationInput { Name = "Far", Position = P(4, 50) } });
        Check(r.Map.Stations[0].Position.Z == 0 && r.LooseStations == 1, "station snaps to its track");

        var copy = RailMap.Deserialize(r.Map.Serialize());
        Check(copy.Stations[0].Name == "Høyvik" && copy.Stations[0].Major && copy.Lines.Count == r.Map.Lines.Count && copy.Presets.Count == 7, "save and load");

        CartInput C(string id, string f, string bk, bool pow, string active = null) => new CartInput { Id = id, Front = f, Back = bk, Powered = pow, ActiveEngine = active, Key = id };
        var lead = Trains.LeadEngines(new List<CartInput> { C("a", null, "c", true, "d"), C("c", "a", "d", false), C("d", "c", null, true, "d"), C("e", null, null, true), C("f", null, null, false) });
        Check(lead.Count == 2 && lead.Any(t => t.Id == "d") && lead.Any(t => t.Id == "e"), "one icon per train, on the active engine");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        r = Rebuild(x => { for (int i = 0; i < 40; i++) Track(x, P(-5000, i * 50), P(5000, i * 50)); }, Enumerable.Range(0, 40).Select(i => M("Red", 0, i * 50)).ToArray());
        Console.WriteLine($"200000 pieces: {sw.ElapsedMilliseconds} ms, {r.Map.Serialize().Length} bytes");
        Check(Near(LenOf(r.Map, "Red") / 400000f, 1), "large network");
        Console.WriteLine(_failed == 0 ? "all passed" : _failed + " failed");
        return _failed;
    }

    static BuildResult Rebuild(Action<RailMapBuilder> add, params LineMarkerInput[] markers)
    { var b = new RailMapBuilder(); add(b); return b.Build(Presets(), markers, NoStations); }
}
