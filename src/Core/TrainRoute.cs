using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    public struct SwitchSetting
    {
        public string Rail;
        /// <summary>0 for the first path of the switch and 1 for the second.</summary>
        public int Branch;
    }

    /// <summary>A part of a trip that a train drives without changing direction.</summary>
    public sealed class RouteLeg
    {
        /// <summary>The engine is at the back and pushes its carts.</summary>
        public bool Push;
        /// <summary>The track piece where the middle of the engine stops, and the place on it.</summary>
        public string StopRail = "";
        public P3 Stop;
        /// <summary>Every switch on the way, in order.</summary>
        public readonly List<SwitchSetting> Switches = new List<SwitchSetting>();
        /// <summary>How many of the switches the engine passes before it stops. Only pushed carts reach the others.</summary>
        public int Passed;
    }

    /// <summary>What a train needs to know to get to a station. It is saved with the engine, as text.</summary>
    public sealed class TrainRoute
    {
        private const string Version = "1";

        public string Station = "";
        /// <summary>Where the map shows the station.</summary>
        public P2 Position;
        public readonly List<RouteLeg> Legs = new List<RouteLeg>();

        public override string ToString()
        {
            var parts = new List<string> { Version, Uri.EscapeDataString(Station), Text(Position.X), Text(Position.Z) };
            foreach (RouteLeg leg in Legs)
                parts.Add(string.Join(",", new[]
                {
                    leg.Push ? "1" : "0", leg.StopRail, Text(leg.Stop.X), Text(leg.Stop.Y), Text(leg.Stop.Z),
                    leg.Passed.ToString(CultureInfo.InvariantCulture)
                }.Concat(leg.Switches.Select(s => s.Rail + ":" + s.Branch))));
            return string.Join("|", parts);
        }

        /// <summary>Null when the text is empty or not a route.</summary>
        public static TrainRoute Parse(string text)
        {
            string[] parts = (text ?? "").Split('|');
            if (parts.Length < 5 || parts[0] != Version) return null;
            try
            {
                var route = new TrainRoute { Station = Uri.UnescapeDataString(parts[1]), Position = new P2(Number(parts[2]), Number(parts[3])) };
                foreach (string part in parts.Skip(4))
                {
                    string[] f = part.Split(',');
                    var leg = new RouteLeg
                    {
                        Push = f[0] == "1", StopRail = f[1], Stop = new P3(Number(f[2]), Number(f[3]), Number(f[4])),
                        Passed = int.Parse(f[5], CultureInfo.InvariantCulture)
                    };
                    foreach (string s in f.Skip(6))
                    {
                        int colon = s.LastIndexOf(':');
                        leg.Switches.Add(new SwitchSetting { Rail = s.Substring(0, colon), Branch = s.EndsWith(":1") ? 1 : 0 });
                    }
                    route.Legs.Add(leg);
                }
                return route;
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException || e is ArgumentException)
            {
                return null;
            }
        }

        private static string Text(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }
}
