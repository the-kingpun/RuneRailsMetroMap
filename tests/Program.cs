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
        for (int i = 0; i < n; i++) b.AddPiece(new[] { P3.Lerp(from, to, i / (float)n), P3.Lerp(from, to, (i + 1) / (float)n) });
    }
    // Forward is +X unless given.
    static LineMarkerInput M(string line, float x, float z, LineDirection d = LineDirection.Both, float fx = 1, float fz = 0) =>
        new LineMarkerInput { Line = line, Position = P(x, z), Direction = d, Forward = P(fx, fz) };
    static readonly StationInput[] NoStations = new StationInput[0];
    static List<LinePreset> Presets() => LinePresets.Parse(LinePresets.Default);
    static float Len(MapLine l) { float s = 0; for (int i = 0; i + 1 < l.Points.Count; i++) s += P3.Distance(P(l.Points[i].X, l.Points[i].Z), P(l.Points[i + 1].X, l.Points[i + 1].Z)); return s; }
    /// <summary>Length of track with exactly these colors, such as "Red+Blue", or "" for none.</summary>
    static float LenOf(RailMap m, string names) => m.Lines.Where(l => string.Join("+", l.Presets.OrderBy(p => p).Select(p => m.Presets[p].Name)) == (names ?? "")).Sum(Len);
    static bool Near(float a, float b) => Math.Abs(a - b) < 0.1f;

    static LabelItem L(float x, float y, float width = 80, bool major = false) =>
        new LabelItem { X = x, Y = y, Icon = major ? 14 : 10, Width = width, Height = width > 0 ? 20 : 0, Major = major };

    static bool Clean(IList<LabelItem> items, Box? area = null)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (!items[i].Shown) continue;
            if (area.HasValue && !area.Value.Contains(items[i].Label)) return false;
            for (int k = 0; k < items.Count; k++)
                if (items[i].Label.Overlaps(items[k].IconBox) || k != i && items[k].Shown && items[i].Label.Overlaps(items[k].Label)) return false;
        }
        return true;
    }

    static void TestLabels()
    {
        var one = new[] { L(0, 0) };
        LabelLayout.Arrange(one, null);
        Check(one[0].Shown && Near(one[0].Label.X0, 12) && Near(one[0].Label.CenterY, 0), "a lone name sits right of its station");
        LabelLayout.Arrange(one, new Box(-200, -50, 50, 50));
        Check(one[0].Label.X1 < 0 && Clean(one, new Box(-200, -50, 50, 50)), "a name at the right edge goes to the left");

        var crowd = new[] { L(0, 0), L(3, 4, 120), L(-2, -5), L(1, 2, 60) };
        LabelLayout.Arrange(crowd, null);
        Check(crowd.All(i => i.Shown) && Clean(crowd) && crowd.Select(i => i.Label.X0).Distinct().Count() == 1 &&
              crowd[1].Label.Y0 >= crowd[3].Label.Y1 && crowd[0].Label.Y0 >= crowd[2].Label.Y1, "stations on one spot get a list, north to south");

        var row = Enumerable.Range(0, 8).Select(i => L(i * 45, 0, 90)).ToArray();
        LabelLayout.Arrange(row, null);
        Check(row.All(i => i.Shown) && Clean(row), "a close row of stations keeps all names apart");

        var dots = new[] { L(0, 0), L(300, 0) };
        dots[0].Extra = 8;
        LabelLayout.Arrange(dots, null);
        Check(Near(dots[0].Label.X0, 20) && Near(dots[1].Label.X0, 312), "a name leaves room for the line colors");

        var random = new Random(3);
        var many = Enumerable.Range(0, 400).Select(i => L(random.Next(1900), random.Next(1000), i % 9 == 0 ? 0 : 50 + random.Next(120), i % 6 == 0)).ToArray();
        var area = new Box(0, 0, 1900, 1000);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        LabelLayout.Arrange(many, area);
        Console.WriteLine($"400 names: {watch.ElapsedMilliseconds} ms, {many.Count(i => i.Shown)} shown");
        Check(Clean(many, area), "400 crowded names never overlap");
    }

    static StationInput S(string name, float x, float z, float y = 0) => new StationInput { Name = name, Position = P(x, z, y) };

    /// <summary>"Name=seconds" for the departure of a station that heads the given way.</summary>
    static Departure To(RailMap m, string station, float x, float z, string line = null) =>
        m.Stations.Single(s => s.Name == station).Departures.SingleOrDefault(d => d.Heading.X * x + d.Heading.Z * z > 0.7f &&
            (line == null || d.Preset >= 0 && m.Presets[d.Preset].Name == line));
    static string Names(RailMap m, Departure d) => d == null ? "" : string.Join(",", d.Stops.Select(s => m.Stations[s.Station].Name));

    static float Time(TrackKind kind, float length, float rise = 0, Action<TrainPhysics> change = null)
    {
        var b = new RailMapBuilder();
        change?.Invoke(b.Physics);
        int n = (int)(length / 2f);
        for (int i = 0; i < n; i++) b.AddPiece(kind, new[] { P(i * 2f, 0, i * rise), P(i * 2f + 2f, 0, (i + 1) * rise) });
        RailMap m = b.Build(Presets(), new LineMarkerInput[0], new[] { S("A", 0, 0), S("B", length, 0, n * rise) }).Map;
        return To(m, "A", 1, 0).Stops.Single().Seconds;
    }

    /// <summary>Track in pieces of 2 m that have names: a prefix and a number.</summary>
    static void Named(RailMapBuilder b, string name, P3 from, P3 to, Func<int, PieceInfo> info = null)
    {
        int n = (int)Math.Round(P3.Distance(from, to) / 2f);
        for (int i = 0; i < n; i++)
        {
            PieceInfo piece = info?.Invoke(i) ?? new PieceInfo();
            piece.Id = name + i;
            b.AddPiece(TrackKind.Straight, piece, new[] { P3.Lerp(from, to, i / (float)n), P3.Lerp(from, to, (i + 1) / (float)n) });
        }
    }

    static void Switch(RailMapBuilder b, string name, P3 trunk, P3 straight, P3 branch, int set = 0) =>
        b.AddPiece(TrackKind.Other, new PieceInfo { Id = name, Switch = true, KeepClear = true, Branch = set }, new[] { trunk, straight }, new[] { trunk, branch });

    static StationInput S(string name, float x, float z) => new StationInput { Name = name, Position = P(x, z) };

    /// <summary>A route in short. A bar comes before the switches that only pushed carts reach.</summary>
    static string Text(TrainRoute r) => r == null ? "none" : string.Join(" / ", r.Legs.Select(l =>
        (l.Push ? "push " : "pull ") + string.Join(" ", l.Switches.Select((w, i) => (i == l.Passed ? "| " : "") + w.Rail + "=" + w.Branch)) + " > " + l.StopRail));

    static void TestTrips()
    {
        // A Y: Trunk runs west from the switch at 0,0. North leaves to the upper right, South to the lower right.
        Trip Go(out BuildResult built, string to, TripStart from, float trunk = 60, int set = 0, LineMarkerInput[] lines = null, Action<RailMapBuilder> more = null, StationInput[] extra = null, float reach = 5)
        {
            var b = new RailMapBuilder { StationReach = reach };
            Named(b, "t", P(0, 0), P(-trunk, 0));
            Switch(b, "Y", P(0, 0), P(4, 1), P(4, -1), set);
            Named(b, "n", P(4, 1), P(84, 21), i => i == 30 ? new PieceInfo { Stop = StopKind.Stop } : null);
            Named(b, "s", P(4, -1), P(84, -21));
            more?.Invoke(b);
            var stations = new[] { S("North", 64, 18), S("South", 64, -18), S("West", -50, 2) }.Concat(extra ?? new StationInput[0]).ToArray();
            built = b.Build(Presets(), lines ?? new[] { M("Red", -20, 0) }, stations);
            int target = Array.FindIndex(stations, x => x.Name == to);
            return b.Plan(new[] { from }, target, built.Map.Stations);
        }
        TripStart At(string rail, float x, float z, float hx, float hz = 0, float behind = 10) =>
            new TripStart { Rail = rail, Position = P(x, z), Heading = P(hx, hz), Behind = behind, Half = 1 };

        Trip t = Go(out _, "North", At("t24", -49, 0, 1));
        Check(t.Status == TripStatus.Ok && Text(t.Route) == "pull Y=0 > n30", "a trip sets the switch and ends at the stop rail");
        t = Go(out _, "South", At("t24", -49, 0, 1));
        Check(Text(t.Route).StartsWith("pull Y=1 > s"), "the other branch");
        TrainRoute copy = TrainRoute.Parse(t.Route.ToString());
        Check(Text(copy) == Text(t.Route) && copy.Station == "South" && copy.Final == "South" && copy.Marker.X == 64 && copy.Reach == 5 && copy.Wait == 60 && Near(copy.Legs[0].Stop.X, t.Route.Legs[0].Stop.X) && TrainRoute.Parse("") == null && TrainRoute.Parse("1|a|b|c|d") == null && TrainRoute.Parse("3|a|b|c|d|e|f|g|h|i|j|k|l|m|n|o") == null, "a route survives saving");

        // In from one branch, out of the other.
        t = Go(out _, "South", At("n29", 62, 15.5f, -1, -0.25f));
        Check(Text(t.Route).StartsWith("pull Y=0 > t") && t.Route.Legs.Count == 2 && t.Route.Legs[1].Push && t.Route.Legs[0].Stop.X <= -11 && t.Route.Legs[0].Stop.X > -13.1f &&
              t.Route.Legs[1].Switches[0].Branch == 1 && Near(t.Route.Legs[1].Stop.X, 63) | t.Route.Legs[1].Stop.X < 66 && t.Route.Legs[1].Stop.X > 58, "a Y: past the switch, then back over the other branch");
        t = Go(out _, "South", At("n29", 62, 15.5f, -1, -0.25f), 8);
        Check(t.Status == TripStatus.NoRoute, "a train that does not fit beyond the switch cannot turn there");
        t = Go(out _, "South", At("n29", 62, 15.5f, -1, -0.25f, 1), 8);
        Check(t.Status == TripStatus.Ok, "a single cart needs less room");
        t = Go(out _, "South", At("n29", 62, 15.5f, 1, 0.25f));
        Check(Text(t.Route).StartsWith("push Y=0 | > t") || t.Route.Legs.Count == 2 && t.Route.Legs[0].Push && !t.Route.Legs[1].Push && t.Route.Legs[0].Stop.X < -1.9f && t.Route.Legs[0].Stop.X > -4.1f, "pushed out of one branch, pulled into the other");
        t = Go(out _, "West", At("t10", -21, 0, 1));
        Check(t.Route.Legs.Count == 1 && t.Route.Legs[0].Push && t.Route.Legs[0].Stop.X <= -48 + 0.1f && t.Route.Legs[0].Stop.X > -52, "a station behind the train is reached backwards");
        t = Go(out _, "West", At("t10", -21, 0, 1, 0, 20));
        Check(Near(t.Route.Legs[0].Stop.X, -39.5f), "pushed carts do not run off the end of the track");

        // Standing across the switch: engine on the trunk, carts still on the north branch.
        t = Go(out _, "South", At("t1", -3, 0, -1));
        Check(t.Route.Legs.Count == 2 && !t.Route.Legs[0].Push && t.Route.Legs[0].Stop.X <= -11 && t.Route.Legs[1].Push && t.Route.Legs[1].Switches[0].Branch == 1, "a train across a switch clears it first");
        t = Go(out _, "North", At("t1", -3, 0, -1));
        Check(t.Route.Legs.Count == 1 && t.Route.Legs[0].Push, "but it can go straight back");

        t = Go(out _, "North", At("n29", 62, 15.5f, -1, -0.25f));
        Check(t.Status == TripStatus.AlreadyThere, "already there");

        // Blue and Green cross Red at stations.
        Action<RailMapBuilder> blue = b => { Named(b, "b", P(-40, 4), P(-40, 300)); Named(b, "g", P(-44, 290), P(-200, 290)); Named(b, "x", P(500, 500), P(600, 500)); };
        var colors = new[] { M("Red", -20, 0), M("Blue", -40, 100, LineDirection.Both, 0, 1), M("Green", -100, 290), M("Yellow", 550, 500) };
        var more = new[] { S("Cross", -40, 2), S("Hill", -40, 200), S("Top", -42, 290), S("End", -150, 291), S("Moon", 550, 500) };
        string Move(Trip x, BuildResult r) => x.Status + (x.Station < 0 ? "" : " " + r.Map.Stations[x.Station].Name + " " + r.Map.Presets[x.Line].Name);
        t = Go(out BuildResult map, "Hill", At("t2", -5, 0, 1), 60, 0, colors, blue, more);
        Check(Move(t, map) == "Transfer Cross Blue", "another line: where to change, and to which line");
        Check(t.Changes == 1 && t.Route.Station == "Cross" && t.Route.Final == "Hill" && t.Route.Changes == 1 && t.Route.Legs[0].Stop.X < -37 && t.Route.Legs[0].Stop.X > -43 && t.OwnLine == 0,
            "the train goes to the station where the player changes");
        t = Go(out map, "End", At("t2", -5, 0, 1), 60, 0, colors, blue, more);
        Check(Move(t, map) == "Transfer Cross Blue", "with two changes, the first one");
        Check(t.Changes == 2 && t.Route.Station == "Cross" && t.Route.Final == "End", "the changes are counted");
        t = Go(out map, "Hill", At("t19", -39, 0, 1), 60, 0, colors, blue, more);
        Check(Move(t, map) == "TransferHere Cross Blue", "change here");
        t = Go(out map, "Moon", At("t2", -5, 0, 1), 60, 0, colors, blue, more);
        Check(t.Status == TripStatus.NoRoute, "no line goes there");

        // Red and Blue meet at Cross. Trains of both stand there.
        var hub = new RailMapBuilder { StationReach = 5 };
        Named(hub, "t", P(0, 0), P(-60, 0)); Named(hub, "b", P(-40, 4), P(-40, 300)); Named(hub, "g", P(-44, 290), P(-200, 290));
        var hubStations = new[] { S("Cross", -40, 2), S("Hill", -40, 200), S("Top", -42, 290), S("End", -150, 291), S("East", -10, 0) };
        BuildResult hubMap = hub.Build(Presets(), new[] { M("Red", -20, 0), M("Blue", -40, 100, LineDirection.Both, 0, 1), M("Green", -100, 290) }, hubStations);
        IList<TripStart> red = new[] { At("t19", -39, 0, 1) }, blueTrain = new[] { new TripStart { Rail = "b0", Position = P(-40, 5), Heading = P(0, 1), Behind = 1, Half = 1 } };
        Trip Pick(int to, int most, params IList<TripStart>[] trains) => hub.Choose(trains, to, hubMap.Map.Stations, most);
        t = Pick(1, 9, red, blueTrain);
        Check(t.Status == TripStatus.Ok && t.Train == 1 && t.OwnLine == 3 && t.Changes == 0, "in a station with two lines, the train of the right line goes");
        t = Pick(4, 9, blueTrain, red);
        Check(t.Status == TripStatus.Ok && t.Train == 1, "also the other way round");
        t = Pick(3, 9, red, blueTrain);
        Check(t.Status == TripStatus.Transfer && t.Train == 1 && t.Route.Station == "Top" && t.Changes == 1, "the train with the fewest changes goes");
        Check(Pick(3, 0, red, blueTrain).Route == null && Pick(3, 1, red, blueTrain).Route != null, "no more changes than were left");
        t = Pick(1, 9, red);
        Check(t.Status == TripStatus.TransferHere && t.Route == null && t.Line == 3, "the right train is not here");
        Check(Pick(0, 9, red, blueTrain).Status == TripStatus.AlreadyThere && Pick(1, 9).Status == TripStatus.NoRoute, "already there, and no trains at all");
        Check(hubMap.Map.LinesAt(P(-30, 0.5f), 2.5f).SequenceEqual(new[] { 0 }) && hubMap.Map.LinesAt(P(-40, 50, 1), 2.5f).SequenceEqual(new[] { 3 }) && hubMap.Map.LinesAt(P(-30, 20), 2.5f).Length == 0, "the line under a cart");
        var shared = new RailMapBuilder();
        Track(shared, P(0, 0), P(100, 0));
        RailMap both = shared.Build(Presets(), new[] { M("Blue", 10, 0, LineDirection.Forward), M("Red", 90, 0, LineDirection.Backward) }, NoStations).Map;
        Check(both.LinesAt(P(50, 0), 2.5f).SequenceEqual(new[] { 0, 3 }), "all lines of a shared track under a cart");

        // A long way round is better than reversing only when it is not too long.
        var big = new RailMapBuilder();
        for (int i = 0; i < 40; i++) Named(big, "r" + i + "_", P(-5000, i * 50), P(5000, i * 50));
        BuildResult far = big.Build(Presets(), new[] { M("Red", 0, 0) }, new[] { S("A", 4900, 0), S("B", -4900, 0) });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        t = big.Plan(new[] { new TripStart { Rail = "r0_2500", Position = P(1, 0), Heading = P(1, 0), Behind = 10, Half = 1 } }, 0, far.Map.Stations);
        Console.WriteLine($"trip among 200000 pieces: {watch.ElapsedMilliseconds} ms");
        Check(t.Status == TripStatus.Ok, "a trip in a large network");
    }

    static void TestSummons()
    {
        // A line from -300 to 300 with a switch at 0, and a station at each end of it and in the middle of the branch.
        RailMapBuilder Net(out BuildResult built, float east = 300)
        {
            var b = new RailMapBuilder { StationReach = 10 };
            Named(b, "t", P(0, 0), P(-300, 0));
            Switch(b, "Y", P(0, 0), P(4, 0), P(4, -4));
            Named(b, "n", P(4, 0), P(4 + east, 0));
            Named(b, "s", P(4, -4), P(4, -304));
            Named(b, "b", P(-200, 6), P(-200, 200));
            built = b.Build(Presets(), new[] { M("Red", -20, 0), M("Blue", -200, 100, LineDirection.Both, 0, 1) }, new[] { S("West", -200, 2), S("Middle", 40, 2), S("Nowhere", 0, 500) });
            return b;
        }
        SummonTrain Train(string rail, float x, float z, float hx, bool running = false, bool busy = false, int carts = 3)
        {
            float behind = carts * 2 + 1;
            return new SummonTrain
            {
                Engines = new[] { new TripStart { Rail = rail, Position = P(x, z), Heading = P(hx, 0), Behind = behind, Half = 1 } },
                Offsets = Enumerable.Range(0, carts + 1).Select(i => i * 2f).ToArray(),
                Carts = Enumerable.Range(0, carts + 1).Select(i => P(x - hx * i * 2, z)).ToArray(), Running = running, Busy = busy
            };
        }
        SummonPlan Call(P3 place, float east, Func<P3, bool> loaded, params SummonTrain[] trains)
        {
            RailMapBuilder b = Net(out BuildResult built, east);
            return b.Summon(place, built.Map.Stations, trains, new[] { place }, loaded ?? (p => P3.Distance(p, place) < 160));
        }
        P3 middle = P(38, 3), west = P(-198, 1);

        SummonTrain called;
        SummonPlan s = Call(middle, 300, null, Train("t140", -281, 0, -1));
        Check(s.Status == SummonStatus.Place && s.Route.Halt && s.Route.Station == "Middle" && s.Places.Length == 4 && s.Places.All(p => p.Position.X < 0 && p.Heading.X > 0.9f), "a train from the west is put down in the west");
        Check(Math.Abs(s.Places[0].Position.X + 60) < 3 && Near(s.Places[3].Position.X, s.Places[0].Position.X - 6), "about 100 m out, with its carts behind");
        Check(Text(s.Route).StartsWith("pull Y=0 > n1") && Near(s.Route.Legs[0].Stop.X, 38), "it drives in over the switch and halts beside the player");
        s = Call(middle, 300, null, Train("n140", 285, 0, 1));
        Check(s.Status == SummonStatus.Place && s.Places[0].Position.X > 130 && s.Places[0].Heading.X < -0.9f && s.Places[1].Position.X > s.Places[0].Position.X, "and one from the east in the east, facing the station");
        s = Call(middle, 60, null, Train("s140", 4, -285, 1));
        Check(s.Status == SummonStatus.Place && s.Places.All(p => p.Position.X < 0), "a train on the branch comes in over the trunk");
        s = Call(west, 300, null, Train("t10", -21, 0, -1), Train("n100", 205, 0, -1));
        Check(s.Train == 0 && s.Status == SummonStatus.Place && s.Places[0].Position.X > -110 && s.Places[0].Position.X < -90, "the nearest train is the one that comes");
        s = Call(west, 300, p => true, Train("t10", -21, 0, -1));
        Check(s.Status == SummonStatus.Drive && s.Route.Halt && s.Route.Final == "" && Near(s.Route.Legs[0].Stop.X, -198), "a train that is close enough drives by itself");
        s = Call(west, 300, null, Train("b50", -200, 107, 1), Train("t10", -21, 0, -1));
        Check(s.Train == 1, "a train of another line stays where it is");
        Check(Call(west, 300, null, Train("b50", -200, 107, 1)).Status == SummonStatus.NoTrain, "no train on this line");
        Check(Call(P(-200, 8), 300, p => P3.Distance(p, P(-200, 8)) < 15, Train("b80", -200, 167, 1)).Status == SummonStatus.NoRoom, "no room where the player's game reaches");
        s = Call(P(150, 30), 300, null, Train("t140", -281, 0, -1));
        Check(s.Status == SummonStatus.Place && s.Route.Halt && s.Route.Station == "" && Near(s.Route.Legs[0].Stop.X, 150) && Near(s.Route.Marker.X, 150), "in the wild a train halts on the track nearest to the player");
        called = Train("n20", 45, 0, 1, true);
        called.CalledTo = P(145, 0);
        Check(Call(P(150, 30), 300, null, called).Status == SummonStatus.Coming, "it is on its way already, also after a few steps");
        called.CalledTo = P(100, 0);
        s = Call(P(150, 30), 300, null, called);
        Check(s.Status == SummonStatus.Drive && Near(s.Route.Legs[0].Stop.X, 150), "after a longer walk it is sent on");
        Check(Call(P(150, 3), 300, null, Train("n73", 151, 0, 1)).Status == SummonStatus.Here, "one beside the player is there");
        Check(Near(Call(P(330, 0), 300, null, Train("t140", -281, 0, -1)).Route.Legs[0].Stop.X, 303), "at the end of the track all of the engine stays on it");
        s = Call(P(2, 2), 300, null, Train("t140", -281, 0, -1));
        Check(s.Status == SummonStatus.Place && s.Route.Legs[0].StopRail != "Y", "it does not halt on a switch");
        Check(Call(P(-200, 80), 300, null, Train("t10", -21, 0, -1)).Status == SummonStatus.NoTrain, "the line of the nearest track counts");
        Check(Call(P(0, 2000), 300, null, Train("t10", -21, 0, -1)).Status == SummonStatus.NoTrack, "no track anywhere near");
        s = Call(P(0, 500), 300, p => true, Train("t10", -21, 0, -1));
        Check(s.Route == null || s.Route.Station == "Nowhere", "a station without track");
        s = Call(P(49, 6), 300, null, Train("t140", -281, 0, -1));
        Check(s.Route.Station == "Middle" && Near(s.Route.Legs[0].Stop.X, 49), "a station without a stop: the nearest track, also past the search radius");
        Check(Call(west, 300, null, Train("t10", -21, 0, -1, false, true)).Status == SummonStatus.Busy, "a train with a player aboard stays");
        s = Call(west, 300, null, Train("t10", -21, 0, -1, false, true), Train("n100", 205, 0, -1));
        Check(s.Status == SummonStatus.Place && s.Train == 1, "then the next one comes");
        s = Call(west, 300, null, Train("t10", -21, 0, -1), Train("t99", -199, 0, -1));
        Check(s.Status == SummonStatus.Here && s.Train == 1, "a train is at the station already");
        called = Train("t60", -121, 0, -1, true, true);
        called.CalledTo = P(-200, 2);
        Check(Call(west, 300, null, called, Train("t10", -21, 0, -1)).Status == SummonStatus.Coming, "a train is on its way already");

        // Another train stands 70 m out, and somebody else is on the other side.
        s = Call(middle, 300, null, Train("t140", -281, 0, -1), Train("t15", -31, 0, -1, false, true, 0));
        Check(s.Status == SummonStatus.Place && s.Train == 0 && s.Places.Last().Position.X > -30, "in front of a train that is in the way");
        // A hub: the marker stands at the switch where the line splits into two platforms. The stop rails are farther in.
        SummonPlan Hub(P3 place, StopKind kind, StopKind entry, SummonTrain train, bool off = false)
        {
            var b = new RailMapBuilder { StationReach = 25 };
            Named(b, "t", P(0, 0), P(-300, 0), i => i == 1 ? new PieceInfo { Stop = entry } : null);
            Switch(b, "Y", P(0, 0), P(4, 0), P(4, -4));
            Named(b, "n", P(4, 0), P(104, 0), i => i == 6 ? new PieceInfo { Stop = kind, Off = off } : null);
            Named(b, "s", P(4, -4), P(104, -4), i => i == 6 ? new PieceInfo { Stop = kind, Off = off } : null);
            BuildResult built = b.Build(Presets(), new[] { M("Red", -20, 0) }, new[] { S("Hub", 2, 1) });
            return b.Summon(place, built.Map.Stations, new[] { train }, new[] { place }, p => P3.Distance(p, place) < 160);
        }
        SummonTrain far = Train("t140", -281, 0, 1);
        s = Hub(P(14, -6), StopKind.Stop, StopKind.None, far);
        Check(s.Status == SummonStatus.Place && Text(s.Route) == "pull Y=1 > s6", "a hub: past the switch, to the stop rail of the player's platform");
        Check(Text(Hub(P(14, 2), StopKind.Stop, StopKind.Signal, far).Route) == "pull Y=0 > n6", "and to the other platform, past the signal before the switch");
        s = Hub(P(14, -6), StopKind.None, StopKind.Signal, far);
        Check(Text(s.Route).StartsWith("pull Y=1 > s") && Near(s.Route.Legs[0].Stop.X, 14), "a hub without stop rails: beside the player");
        Check(Text(Hub(P(14, -6), StopKind.Signal, StopKind.None, far).Route) == "pull Y=1 > s6" && Near(Hub(P(14, -6), StopKind.Signal, StopKind.None, far).Route.Legs[0].Stop.X, 17), "a signal that shows stop");
        s = Hub(P(14, -6), StopKind.Signal, StopKind.None, far, true);
        Check(Near(s.Route.Legs[0].Stop.X, 14), "one that lets trains pass does not count");
        s = Hub(P(14, -6), StopKind.Stop, StopKind.None, Train("t1", -3, 0, 1));
        Check(s.Status == SummonStatus.Drive && Text(s.Route) == "pull Y=1 > s6", "a train that stands before the switch drives the rest of the way");
        Check(Hub(P(14, -6), StopKind.Stop, StopKind.None, Train("s6", 17, -4, 1)).Status == SummonStatus.Here, "one at the platform is there");

        RailMapBuilder net = Net(out BuildResult map);
        s = net.Summon(middle, map.Map.Stations, new[] { Train("t140", -281, 0, -1) }, new[] { middle, P(-60, 5) }, p => P3.Distance(p, middle) < 160);
        Check(s.Status == SummonStatus.Place && s.Places.All(p => P3.Distance(p.Position, P(-60, 5)) > 30 && P3.Distance(p.Position, middle) > 60), "not in front of another player");
        Check(s.Places.All(p => p.Rail != "Y"), "never on a switch");

        Check(string.Join(" ", MaterialList.Parse(" FineWood:2, IronNails : 4 ;Silver, Bad:x,:3, Coal:0").Select(m => m.Key + m.Value)) == "FineWood2 IronNails4 Silver1", "materials from the settings");
        KeyValuePair<string, long> Engine(string id, long started) => new KeyValuePair<string, long>(id, started);
        Check(!HeadlightRules.IsNight(0.7499f) && HeadlightRules.IsNight(0.75f) && HeadlightRules.IsNight(0f) && HeadlightRules.IsNight(0.2499f) && !HeadlightRules.IsNight(0.25f), "headlights from 6 PM to 6 AM");
        Check(HeadlightRules.Leader("a", new[] { Engine("a", 1), Engine("b", 2) }) == "a" && HeadlightRules.Leader("", new[] { Engine("a", 1), Engine("b", 2) }) == "b", "the engine that drives, or the last one that did");
        Check(HeadlightRules.Leader("", new[] { Engine("a", 0) }) == "a" && HeadlightRules.Leader("", new[] { Engine("a", 0), Engine("b", 0) }) == null, "an engine that was never started");
        Check(MaterialList.Parse("").Count == 0 && MaterialList.Parse(null).Count == 0, "no materials");
        string players = AccessList.Format(new Dictionary<string, string> { { "Steam_123", "Bob; = the 2nd" }, { "Xbox_9", "" } });
        Check(players == "Steam_123 = Bob  the 2nd; Xbox_9" && AccessList.Contains(players, "123") && AccessList.Contains("123", "Steam_123") && AccessList.Contains(players, "Xbox_9") && !AccessList.Contains(players, "9") && !AccessList.Contains(players, ""), "players with full access");
    }

    static void TestTimes()
    {
        // 8 m/s, and 8 rising to 12 m/s on straight track.
        Check(Math.Abs(Time(TrackKind.Other, 800) - 100) < 0.1f, "800 m of plain track at 8 m/s");
        float straight = Time(TrackKind.Straight, 1200);
        Check(straight > 100 && straight < 102, "1200 m of straight track at nearly 12 m/s");
        Check(Math.Abs(Time(TrackKind.Straight, 800, 0, p => p.StraightRun = false) - 100) < 0.1f, "straight track without the bonus");
        Check(Math.Abs(Time(TrackKind.Other, 800, 0, p => p.SpeedMultiplier = 2) - 50) < 0.1f &&
              Math.Abs(Time(TrackKind.Other, 800, 0, p => p.SpeedMultiplier = 4) - 50) < 0.1f, "speed multiplier, up to the maximum speed");
        // 26 degrees: 8 * 0.8 - 1.5 = 4.9 m/s up, 8 * 1.5 + 1.5 = 13.5 m/s down.
        float slope = 800 * (float)Math.Sqrt(2), up = Time(TrackKind.Other, 800, 2), down = Time(TrackKind.Other, 800, -2);
        Check(Math.Abs(up - slope / 4.9f) < 2 && Math.Abs(down - slope / 13.5f) < 2, "uphill is slow and downhill fast");
        Check(Math.Abs(Time(TrackKind.Other, 800, 2, p => p.Slopes = false) - slope / 8) < 0.2f, "slope effects switched off");
        float boost = Time(TrackKind.SpeedBoost, 800), slow = Time(TrackKind.SpeedSlow, 800);
        Check(Math.Abs(boost - 41.5f) < 1.5f && Math.Abs(slow - 56.5f) < 1.5f, "speed rails that boost or slow down");

        // A line west to east with a branch at x=200, and a red and a blue part.
        Action<RailMapBuilder> tracks = x => { Track(x, P(0, 0), P(400, 0)); Track(x, P(200, 0), P(240, 60)); };
        var b = new RailMapBuilder();
        tracks(b);
        var stations = new[] { S("West", 0, 0), S("Mid", 101, 1), S("Branch", 240, 60), S("East", 400, 0), S("Far", 900, 900) };
        RailMap m = b.Build(Presets(), new[] { M("Red", 50, 0) }, stations).Map;
        Check(Names(m, To(m, "Mid", 1, 0)) == "Branch,East" && Names(m, To(m, "Mid", -1, 0)) == "West", "stops in both directions, nearest first");
        Check(Names(m, To(m, "West", 1, 0)) == "Mid,Branch,East" && To(m, "West", -1, 0) == null, "a terminus has one direction");
        Check(Names(m, To(m, "East", -1, 0)) == "Mid,West" && Names(m, To(m, "Branch", -0.5f, -0.8f)) == "Mid,West", "no reversing at a switch");
        Check(m.Stations.Single(s => s.Name == "Far").Departures.Count == 0, "a station without track has no departures");

        b = new RailMapBuilder();
        Track(b, P(0, 0), P(400, 0));
        m = b.Build(Presets(), new[] { M("Red", 200, 0, LineDirection.Backward), M("Blue", 200, 0, LineDirection.Forward) },
            new[] { S("West", 0, 0), S("Mid", 200, 0), S("East", 400, 0) }).Map;
        Check(Names(m, To(m, "West", 1, 0)) == "Mid" && Names(m, To(m, "Mid", 1, 0, "Blue")) == "East" &&
              Names(m, To(m, "Mid", -1, 0, "Red")) == "West", "only stations on the same line, with a change where two lines meet");
        RailMap copy = RailMap.Deserialize(m.Serialize());
        Check(Names(copy, To(copy, "Mid", 1, 0, "Blue")) == "East" && To(copy, "Mid", 1, 0).Stops[0].Seconds == To(m, "Mid", 1, 0).Stops[0].Seconds, "save and load with travel times");
        copy = m.WithPresets(LinePresets.Parse("New = #111111; blue = #0000FF"));
        Check(To(copy, "Mid", 1, 0, "blue") != null && To(copy, "Mid", -1, 0) == null, "travel times follow a changed line list");
        copy = RailMap.Deserialize(Convert.FromBase64String(Version2));
        Check(copy.Stations.Count == 5 && copy.Stations[0].Name == "Home" && copy.Ignored.Count == 1, "reads maps from version 2");
        Check(m.FindStation(200.5f, 1.5f, "Mid")?.Name == "Mid" && m.FindStation(200, 1, "Renamed")?.Name == "Mid" && m.FindStation(300, 0, "Mid") == null, "finds the station of a marker");

        b = new RailMapBuilder();
        Track(b, P(0, 0), P(40, 0)); Track(b, P(40, 0), P(40, 40)); Track(b, P(40, 40), P(0, 40)); Track(b, P(0, 40), P(0, 0));
        m = b.Build(Presets(), new[] { M("Green", 0, 20, LineDirection.Both, 0, 1) }, new[] { S("One", 20, 0), S("Two", 40, 21), S("Three", 21, 40) }).Map;
        Check(Names(m, To(m, "One", 1, 0)) == "Two" && Names(m, To(m, "One", -1, 0)) == "Three", "on a loop each station is listed only the quicker way");

        // A line that ends in a loop where trains turn around, with a station on the way, one behind it and one on the loop.
        b = new RailMapBuilder();
        Track(b, P(0, 0), P(200, 0)); Track(b, P(200, 0), P(240, 30)); Track(b, P(240, 30), P(290, 0));
        Track(b, P(290, 0), P(240, -30)); Track(b, P(240, -30), P(200, 0));
        m = b.Build(Presets(), new[] { M("Red", 10, 0) }, new[] { S("West", 0, 0), S("Mid", 100, 0), S("Loop", 240, 30) }).Map;
        Check(Names(m, To(m, "Mid", 1, 0)) == "Loop" && Names(m, To(m, "Mid", -1, 0)) == "West", "a turning loop does not list the stations behind the train");
        Check(m.Stations[2].Departures.Count == 1 && Names(m, To(m, "Loop", -0.8f, -0.6f)) == "Mid,West", "a station on a turning loop has one way back");

        // A large station: red with two tracks beside each other, blue crossing above, green too far away.
        b = new RailMapBuilder();
        Track(b, P(0, 0), P(300, 0)); Track(b, P(100, 0), P(110, 8)); Track(b, P(110, 8), P(190, 8)); Track(b, P(190, 8), P(200, 0));
        Track(b, P(150, -200, 6), P(150, 200, 6)); Track(b, P(0, 40), P(300, 40));
        var blue = new LineMarkerInput { Line = "Blue", Position = P(150, -190, 6), Forward = P(0, 1) };
        m = b.Build(Presets(), new[] { M("Red", 10, 0), blue, M("Green", 10, 40) },
            new[] { S("West", 0, 0), S("Hub", 150, 10), S("East", 300, 0), S("South", 150, -200, 6), S("North", 150, 200, 6) }).Map;
        Check(string.Join(",", m.Stations[1].Lines.Select(l => m.Presets[l].Name)) == "Red,Blue", "a station belongs to every line in reach");
        Check(Names(m, To(m, "Hub", 1, 0, "Red")) == "East" && Names(m, To(m, "Hub", -1, 0, "Red")) == "West" &&
              Names(m, To(m, "Hub", 0, 1, "Blue")) == "North" && Names(m, To(m, "Hub", 0, -1, "Blue")) == "South", "travel times on each line, both ways");
        Check(Names(m, To(m, "West", 1, 0)) == "Hub,East" && Names(m, To(m, "South", 0, 1)) == "Hub,North", "a large station is a stop on each of its lines");
        int red = m.Presets.FindIndex(p => p.Name == "Red"), blueIndex = m.Presets.FindIndex(p => p.Name == "Blue");
        var both = new[] { red, blueIndex };
        Check(m.NearestLine(P(130, 2), 20, both, both) == red && m.NearestLine(P(152, 30, 7), 40, both, both) == blueIndex &&
              m.NearestLine(P(150, 0, 5), 20, both, both) == blueIndex && m.NearestLine(P(150, 0, 1), 20, both, both) == red &&
              m.NearestLine(P(20, 39), 20, both, both) == -1, "a sign takes the line of the closest track, also above each other");
        copy = RailMap.Deserialize(m.Serialize());
        Check(copy.Stations[1].Lines.SequenceEqual(m.Stations[1].Lines) && copy.NearestLine(P(150, 0, 5), 20, both, both) == blueIndex, "save and load with several lines");
        copy = m.WithPresets(LinePresets.Parse("Blue = #0000FF; Other = #111111"));
        Check(copy.Stations[1].Lines.Single() == 0, "a removed line leaves its stations");
        copy = RailMap.Deserialize(Convert.FromBase64String(Version3));
        Check(copy.Stations.Count == 2 && copy.Stations[0].Lines.Length == 1 && copy.Stations[0].Departures.Count == 1 &&
              copy.NearestLine(P(20, 3, 70), 5, copy.Stations[0].Lines, new int[0]) == copy.Stations[0].Lines[0], "reads maps from version 3");

        Check(string.Join("|", new[] { 1f, 43, 58, 61, 80, 119, 594, 600, 4000 }.Select(TravelTime.Format)) ==
              "5s|45s|1m|1m|1m 20s|2m|9m 50s|10m|67m", "rounded times");

        b = new RailMapBuilder();
        Track(b, P(0, 0), P(20000, 0));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        m = b.Build(Presets(), new[] { M("Red", 1, 0) }, Enumerable.Range(0, 60).Select(i => S("S" + i, i * 330, 0)).ToArray()).Map;
        Console.WriteLine($"60 stations on 20 km: {watch.ElapsedMilliseconds} ms, {m.Serialize().Length} bytes");
    }

    const string Version3 = "H4sIAAAAAAAAA2NmYGBgB2LmoNQUGc1bDKzuRampebYtDAxskak5OfnlOsf/M7A45ZSm7ggHivkXJealpzJ0v2VgC87MKUstWrtqEQNbQGlRQU5qjnoDAxPQKEaQcUAMYiOAhxMDhhxEjIHhBJgG63WEa4ApZWBosEcWA+GOcl5HRie4TiSl+5GVMkCVgmgAOtYkNOkAAAA=";
    const string Version2 = "H4sIAAAAAAAAA2NiYGBgB2LmoNQUGc1bDKzuRampebYtDAxskak5OfnlOsf/M7A45ZSm7ggHivkXJealpzJ0v2VgC87MKUstWrtqEQNbQGlRQU5qjnoDAzPQKEYGCGACk9MOQ3jTnBmgciDMwoAOPjgxMJwA4higuiZnEA1Sx4yh9sMhBC4Amu3hDKJZQeo88nNTGZHVwuyG2Q4CELNBLIhORrhLG+yBhAMQAXEDEC8A4gMOAIAAg1shAQAA";

    static int Main()
    {
        var presets = Presets();
        Check(string.Join(",", presets.Select(p => p.Name)) == "Red,Green,Yellow,Blue,Orange,Silver,Purple", "default presets");
        var warnings = new List<string>();
        var custom = LinePresets.Parse("Red=#f00\r\nBay Line : 00ff10\nbad\nred = #000000\nX = #12\n", warnings.Add);
        Check(custom.Count == 2 && custom[0].Color == 0xff0000 && custom[1].Name == "Bay Line" && custom[1].Color == 0x00ff10 && warnings.Count == 3, "custom presets and warnings");

        Check(LinePresets.Format(Presets()) == LinePresets.Default, "line list is written the way it is read");
        Check(LinePresets.Parse(LinePresets.Row("Bay; =Line", "#0f0;")).Single().Name == "Bay Line", "separators cannot get into a name");

        var b = new RailMapBuilder();
        Track(b, P(0, 0), P(100, 0));
        var r = b.Build(presets, new LineMarkerInput[0], NoStations);
        Check(r.Map.Lines.Count == 1 && r.Map.Lines[0].Points.Count == 2 && r.Map.Lines[0].Presets.Length == 0, "straight track is one default segment");

        b = new RailMapBuilder(); // main line, branch at x=50
        Track(b, P(0, 0), P(100, 0)); Track(b, P(50, 0), P(50, 40));
        r = b.Build(presets, new[] { M("Red", 10, 0.5f) }, NoStations);
        Check(Near(LenOf(r.Map, "Red"), 140), "one marker colors the whole network");
        Action<RailMapBuilder> straight = x => Track(x, P(0, 0), P(100, 0));
        const LineDirection fwd = LineDirection.Forward, back = LineDirection.Backward;
        r = Rebuild(straight, M("Red", 20, 0), M("Blue", 80, 0));
        Check(Near(LenOf(r.Map, "Red"), 20) && Near(LenOf(r.Map, "Blue"), 20) && Near(LenOf(r.Map, "Red+Blue"), 60), "colors running towards each other share the stretch between the markers");
        r = Rebuild(straight, M("Blue", 80, 0), M("Red", 20, 0));
        Check(Near(LenOf(r.Map, "Red+Blue"), 60), "the order of building does not matter");
        r = Rebuild(straight, M("Red", 20, 0, fwd), M("Blue", 80, 0, fwd));
        Check(Near(LenOf(r.Map, null), 20) && Near(LenOf(r.Map, "Red"), 60) && Near(LenOf(r.Map, "Blue"), 20), "a color runs one way and changes at the next marker");
        r = Rebuild(straight, M("Red", 20, 0, back), M("Blue", 80, 0, fwd));
        Check(Near(LenOf(r.Map, "Red"), 20) && Near(LenOf(r.Map, null), 60) && Near(LenOf(r.Map, "Blue"), 20), "nothing runs into the stretch between two markers that point away");
        r = Rebuild(straight, M("Red", 50, 0, back), M("Blue", 50, 0, fwd));
        Check(Near(LenOf(r.Map, "Red"), 50) && Near(LenOf(r.Map, "Blue"), 50), "two markers on one joint split the line there");
        r = Rebuild(straight, M("Red", 50, 0, fwd, -1));
        Check(Near(LenOf(r.Map, "Red"), 50) && r.Map.Lines.Single(l => l.Presets.Length == 1).Points.All(p => p.X <= 50.01f), "a marker turned around runs the other way");
        r = Rebuild(straight, M("Red", 21, 0, fwd));
        Check(Near(LenOf(r.Map, "Red"), 79), "marker in the middle of a piece");
        r = Rebuild(straight, M("Red", 20, 0), M("Red", 80, 0));
        Check(Near(LenOf(r.Map, "Red"), 100), "same color from both sides stays one color");
        r = Rebuild(straight, M("Red", 20, 0, fwd), M("Gone", 60, 0));
        Check(Near(LenOf(r.Map, "Red"), 40) && Near(LenOf(r.Map, null), 60), "a marker with a removed line still stops others");

        // Switch at x=50: trunk to the left, main line and branch to the right.
        Action<RailMapBuilder> junction = x =>
        {
            Track(x, P(0, 0), P(50, 0)); Track(x, P(54, 0), P(100, 0)); Track(x, P(54, 3), P(54, 43));
            x.AddPiece(new[] { P(50, 0), P(54, 0) }, new[] { P(50, 0), P(53, 0.2f), P(54, 3) });
        };
        r = Rebuild(junction, M("Red", 80, 0));
        Check(r.Map.Lines.All(l => l.Presets.Length == 1), "one marker still colors a whole network");
        r = Rebuild(junction, M("Red", 80, 0), M("Blue", 54, 23, LineDirection.Both, 0, 1));
        var trunk = r.Map.Lines.Single(l => l.Points.Any(p => p.X == 0));
        Check(trunk.Presets.Length == 2 && Near(LenOf(r.Map, "Red+Blue"), 50) && Near(LenOf(r.Map, "Red"), 50), "two branches share the trunk and not each other");
        r = Rebuild(junction, M("Red", 10, 0), M("Blue", 54, 5, fwd, 0, 1));
        Check(Near(LenOf(r.Map, "Blue"), 38) && LenOf(r.Map, "Red+Blue") == 0, "a marker just past the switch colors only the branch");

        // The same two colors on both sides of a switch keep their sides.
        r = Rebuild(x => { junction(x); Track(x, P(120, 0), P(100, 0)); }, M("Red", 0, 0), M("Blue", 120, 0), M("Blue", 54, 43));
        var a0 = r.Map.Lines.Where(l => l.Presets.Length == 2).ToList();
        int LeftOutward(MapLine l) => l.Points[0].X + l.Points[0].Z < l.Points[l.Points.Count - 1].X + l.Points[l.Points.Count - 1].Z ? l.Presets[0] : l.Presets[1];
        Check(a0.Count == 3 && a0.Select(LeftOutward).Distinct().Count() == 1, "shared colors keep their sides across a switch");

        b = new RailMapBuilder(); Track(b, P(0, 0), P(100, 0)); Track(b, P(0, 30), P(6, 30));
        r = b.Build(presets, new[] { M("Red", 50, 0) }, NoStations, new[] { P(2, 30), P(4, 30), P(500, 0) });
        Check(r.IgnoredPieces == 3 && r.LooseIgnoreMarkers == 1 && r.Map.Lines.Count == 2 && r.Map.Ignored.Count == 3, "ignored pieces are left out");

        // The network: a line with a siding at 100, a station at 200 and a line marker at 300. Beside it a system without markers.
        BuildResult Hide(StationInput[] at, params P3[] ignore)
        {
            b = new RailMapBuilder { StationReach = 20 };
            Named(b, "n", P(0, 0), P(400, 0));
            Switch(b, "Y", P(400, 0), P(404, 0), P(404, -4));
            Named(b, "e", P(404, 0), P(504, 0));
            Named(b, "s", P(404, -4), P(404, -104));
            Named(b, "base", P(200, 12), P(260, 12)); Switch(b, "Z", P(260, 12), P(264, 12), P(264, 16)); Named(b, "in", P(264, 16), P(264, 60));
            return b.Build(presets, new[] { M("Red", 300, 0) }, at, ignore);
        }
        float Length(BuildResult x) => x.Map.Lines.Sum(l => Geometry.Length(l.Points.ToArray()));
        StationInput[] mid = { S("Mid", 200, 8) };
        float all = Length(Hide(mid));
        r = Hide(mid, P(230, 13));
        Check(r.Map.Lines.All(l => l.Points.All(p => p.Z < 5)) && Near(LenOf(r.Map, null), 0) && r.IgnoredPieces == 53, "one marker hides rails of their own, also close to a station");
        SummonPlan none = b.Summon(P(230, 0), r.Map.Stations, new[] { new SummonTrain { Engines = new[] { new TripStart { Rail = "base2", Position = P(205, 2), Heading = P(1, 0), Behind = 3, Half = 1 } }, Carts = new[] { P(205, 2) } } }, new P3[0], p => true);
        Check(none.Status == SummonStatus.NoTrack || none.Status == SummonStatus.NoTrain, "a train on them does not come");
        Check(r.Map.IsIgnored(P(230, 12), 1.5f) && !r.Map.IsIgnored(P(230, 0), 1.5f), "trains on hidden and on shown track");
        Check(Near(all - Length(Hide(mid, P(404, -50))), 100), "a siding is hidden up to its switch");
        Check(Near(all - Length(Hide(mid, P(404, -4))), 100), "also when the marker stands beside the switch");
        Check(Near(all - Length(Hide(mid, P(350, 0))), 100), "on a line, between a line marker and a switch");
        float cut = all - Length(Hide(mid, P(250, 0)));
        Check(cut > 97 && cut < 101, "between a station and a line marker");
        b = new RailMapBuilder { StationReach = 20 };
        Track(b, P(-50, 0), P(-2, 0)); b.AddPiece(new[] { P(-2, 0), P(2, 0) }, new[] { P(0, -2), P(0, 2) }); Track(b, P(2, 0), P(50, 0)); Track(b, P(0, 2), P(0, 40)); Track(b, P(0, -2), P(0, -40));
        r = b.Build(presets, new[] { M("Red", 40, 0) }, NoStations, new[] { P(0, 30) });
        Check(Near(LenOf(r.Map, "Red"), 100) && Near(LenOf(r.Map, null), 0) && !r.Map.IsIgnored(P(0.5f, 0), 1.5f) && r.Map.IsIgnored(P(0, 1.5f), 1.5f), "hidden track that crosses the network");

        r = Rebuild(x => { Track(x, P(-10, 0), P(0, 0)); Track(x, P(0, 0), P(10, 0)); Track(x, P(0, -10), P(0, 0) ); }, M("Red", -5, 0));
        Check(Near(LenOf(r.Map, "Red"), 30), "T junction");

        r = Rebuild(x => { x.AddPiece(new[] { P(-2, 0), P(2, 0) }, new[] { P(0, -2), P(0, 2) }); Track(x, P(2, 0), P(10, 0)); Track(x, P(0, 2), P(0, 10)); }, M("Red", 8, 0));
        Check(Near(LenOf(r.Map, "Red"), 12) && Near(LenOf(r.Map, null), 12), "a crossing does not join its two tracks");

        r = Rebuild(x => { Track(x, P(0, 0), P(20, 0)); Track(x, new P3(0, 6, 0), new P3(20, 6, 0)); }, M("Red", 10, 0));
        Check(Near(LenOf(r.Map, "Red"), 20) && Near(LenOf(r.Map, null), 20), "bridge above is separate");

        Action<RailMapBuilder> square = x => { Track(x, P(0, 0), P(40, 0)); Track(x, P(40, 0), P(40, 40)); Track(x, P(40, 40), P(0, 40)); Track(x, P(0, 40), P(0, 0)); };
        r = Rebuild(square, M("Green", 20, 0));
        Check(Near(LenOf(r.Map, "Green"), 160), "closed loop");
        r = Rebuild(square, M("Green", 20, 0), M("Red", 20, 40));
        Check(Near(LenOf(r.Map, "Red+Green"), 160), "closed loop with two markers");

        r = Rebuild(x => { Track(x, P(0, 0), P(10, 0)); Track(x, P(0, 0), P(10, 0)); }, M("Red", 5, 0));
        Check(Near(LenOf(r.Map, "Red"), 10), "stacked duplicate pieces count once");

        r = Rebuild(x => Track(x, P(0, 0), P(10, 0)), M("Red", 5, 20), M("Removed line", 4, 0));
        Check(r.LooseLineMarkers == 1 && Near(LenOf(r.Map, null), 10), "loose marker and removed preset");

        b = new RailMapBuilder(); Track(b, P(0, 0), P(10, 0));
        r = b.Build(presets, new LineMarkerInput[0], new[] { new StationInput { Name = "Høyvik", Major = true, Position = P(4, 1.5f) }, new StationInput { Name = "Far", Position = P(4, 50) } });
        Check(r.Map.Stations[0].Position.Z == 0 && r.LooseStations == 1, "station snaps to its track");

        var copy = RailMap.Deserialize(r.Map.Serialize());
        Check(copy.Stations[0].Name == "Høyvik" && copy.Stations[0].Major && copy.Lines.Count == r.Map.Lines.Count && copy.Presets.Count == 7, "save and load");

        b = new RailMapBuilder(); Track(b, P(0, 0), P(10, 0));
        copy = RailMap.Deserialize(b.Build(presets, new[] { M("Red", 0, 0), M("Blue", 8, 0) }, NoStations, new[] { P(9, 0) }).Map.Serialize());
        Check(copy.Ignored.Count == 1 && copy.Ignored[0][1].X == 10 && copy.Lines.Count == 1 && copy.Lines[0].Presets.Length >= 1, "save and load with ignored tracks");
        copy = RailMap.Deserialize(Convert.FromBase64String(Version1));
        Check(copy.Lines.Count == 2 && copy.Lines[0].Presets.Single() == 0 && copy.Lines[1].Presets.Length == 0 && copy.Stations.Single().Name == "Old", "maps saved by 0.1.0 still load");

        var changed = Rebuild(x => Track(x, P(0, 0), P(100, 0)), M("Red", 40, 0, LineDirection.Backward), M("Blue", 60, 0, LineDirection.Forward))
            .Map.WithPresets(LinePresets.Parse("New = #111111; blue = #0000FF"));
        Check(Near(LenOf(changed, "blue"), 40) && Near(LenOf(changed, null), 60), "a changed line list keeps lines by name and drops removed ones");

        Check(string.Join("|", CategoryList.Parse(" Transport, my rails ,, transport")) == "Transport|my rails" && CategoryList.Parse(" ").Single() == "Misc" && CategoryList.Parse("Misc.").Single() == "Misc", "build menu categories");
        TestLabels();
        TestTrips();
        TestSummons();
        TestTimes();

        // A long name on the right-hand station must stay inside.
        var items = new List<FitItem> { new FitItem(new P2(0, 0), 10, 10, 10, 10), new FitItem(new P2(1000, 300), 10, 250, 10, 10) };
        MapFit.Solve(items, 1000, 1000, 10, out float scale, out float ox, out float oz);
        Check(Near(scale, 0.74f) && Near(1000 * scale + ox + 250, 500) && Near(0 * scale + ox - 10, -500), "names are part of the fit");
        MapFit.Solve(items, 1000, 100, 10, out scale, out ox, out oz);
        Check(Near(300 * scale + oz + 10, 50) && Near(oz - 10, -50), "height can be the limit");
        var beside = new List<FitItem> { new FitItem(new P2(0, 0), 10, 100, 10, 10), new FitItem(new P2(1000, 0), 10, 400, 10, 10) };
        var below = new List<FitItem> { new FitItem(new P2(0, 0), 50, 50, 40, 10), new FitItem(new P2(1000, 0), 200, 200, 40, 10) };
        bool[] moved = MapFit.Arrange(beside, below, new List<FitItem>(), 1000, 1000, 10, out scale, out ox, out oz);
        Check(!moved[0] && moved[1] && Near(scale, 0.79f), "a long name at the edge goes below its station");
        MapFit.Solve(new List<FitItem>(), 100, 100, 2, out scale, out ox, out oz);
        Check(scale == 2 && ox == 0, "empty map fits");

        Check(GameClock.Format(0f) == "12:00 AM" && GameClock.Format(0.5f) == "12:00 PM" && GameClock.Format(0.25f) == "6:00 AM" && GameClock.Format(0.5835f) == "2:00 PM" && GameClock.Format(0.9999f) == "11:59 PM", "12 hour clock");

        Check(BrakeCurve.Speed(8, 10, 10) == 8 && BrakeCurve.Speed(8, 12, 10) == 8 && BrakeCurve.Speed(8, 0, 10) == BrakeCurve.Slowest, "full speed at one end, almost none at the other");
        Check(Near(BrakeCurve.Speed(8, 5, 10), 5.28f) && Near(BrakeCurve.Speed(8, 50, 100), 5.28f), "the curve gets as long as the way");
        Check(BrakeCurve.Speed(0.1f, 1, 10) == 0.1f, "braking never makes a train faster");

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

    // In the format of 0.1.0: a red line, a line without a preset and one station.
    const string Version1 = "H4sIAAAAAAAC/2NkYGBgBGLmoNQUGc1bDEwMEACjIWCBAwj/BwKIeIM9BDM4gDBYv39OCpB2AAo0OAAAwflBdVUAAAA=";

    static BuildResult Rebuild(Action<RailMapBuilder> add, params LineMarkerInput[] markers)
    { var b = new RailMapBuilder(); add(b); return b.Build(Presets(), markers, NoStations); }
}
