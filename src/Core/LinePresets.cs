using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Reads the rail line list: one "Name = #RRGGBB" per row.</summary>
    public static class LinePresets
    {
        public const string DefaultFile =
            "# Rail lines for Rune Rails Metro Map.\n" +
            "# One line per row: Name = #RRGGBB\n" +
            "# Add a row to add a line. The order here is the order the line marker cycles through.\n" +
            "# Changes are picked up the next time a Rail Map is used. On a server, the server's file counts.\n" +
            "\n" +
            "Red = #DA291C\n" +
            "Green = #00843D\n" +
            "Yellow = #FFC72C\n" +
            "Blue = #0057B8\n" +
            "Orange = #ED8B00\n" +
            "Silver = #A2AAAD\n" +
            "Purple = #80276C\n";

        public static List<LinePreset> Parse(string text, Action<string> warn = null)
        {
            var result = new List<LinePreset>();
            int row = 0;
            foreach (string raw in text.Split('\n'))
            {
                row++;
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#') continue;
                int split = line.LastIndexOfAny(new[] { '=', ',', ':' });
                string name = split < 0 ? "" : line.Substring(0, split).Trim();
                int color = 0;
                if (name.Length == 0 || !TryParseColor(line.Substring(split + 1), out color))
                {
                    warn?.Invoke($"Row {row} is not in the form Name = #RRGGBB and was skipped: {line}");
                    continue;
                }
                if (result.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    warn?.Invoke($"Row {row} repeats the line name {name} and was skipped.");
                    continue;
                }
                result.Add(new LinePreset(name, color));
            }
            return result;
        }

        public static bool TryParseColor(string text, out int color)
        {
            string hex = (text ?? "").Trim().Trim('"').TrimStart('#');
            if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
            color = 0;
            return hex.Length == 6 &&
                   int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
        }
    }
}
