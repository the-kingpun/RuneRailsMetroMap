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
        private const string Version = "3";
        private const int Fields = 15;

        /// <summary>Where this train goes. The same as <see cref="Final"/> without a transfer.</summary>
        public string Station = "";
        /// <summary>The station marker, and how far from it the station begins.</summary>
        public P3 Marker;
        public float Reach;
        /// <summary>The station that the player has chosen, and where the map shows it.</summary>
        public string Final = "";
        public P2 FinalPosition;
        /// <summary>How often the player has to change trains after this one.</summary>
        public int Changes;
        /// <summary>The player who has chosen the station.</summary>
        public long Player;
        /// <summary>How long the train waits for someone to sit down, in seconds.</summary>
        public int Wait = 60;
        /// <summary>The line of this train, and of the one to change to, ready to show.</summary>
        public string Line = "", NextLine = "";
        /// <summary>Called to the station: the train halts there and stays until someone starts it.</summary>
        public bool Halt;
        public readonly List<RouteLeg> Legs = new List<RouteLeg>();

        public override string ToString()
        {
            var parts = new List<string>
            {
                Version, Uri.EscapeDataString(Station), Text(Marker.X), Text(Marker.Y), Text(Marker.Z), Text(Reach),
                Uri.EscapeDataString(Final), Text(FinalPosition.X), Text(FinalPosition.Z), Changes.ToString(CultureInfo.InvariantCulture),
                Player.ToString(CultureInfo.InvariantCulture), Wait.ToString(CultureInfo.InvariantCulture),
                Uri.EscapeDataString(Line), Uri.EscapeDataString(NextLine), Halt ? "1" : "0"
            };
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
            if (parts.Length <= Fields || parts[0] != Version) return null;
            try
            {
                var route = new TrainRoute
                {
                    Station = Uri.UnescapeDataString(parts[1]), Marker = new P3(Number(parts[2]), Number(parts[3]), Number(parts[4])), Reach = Number(parts[5]),
                    Final = Uri.UnescapeDataString(parts[6]), FinalPosition = new P2(Number(parts[7]), Number(parts[8])),
                    Changes = int.Parse(parts[9], CultureInfo.InvariantCulture), Player = long.Parse(parts[10], CultureInfo.InvariantCulture),
                    Wait = int.Parse(parts[11], CultureInfo.InvariantCulture), Line = Uri.UnescapeDataString(parts[12]), NextLine = Uri.UnescapeDataString(parts[13]), Halt = parts[14] == "1"
                };
                foreach (string part in parts.Skip(Fields))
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
