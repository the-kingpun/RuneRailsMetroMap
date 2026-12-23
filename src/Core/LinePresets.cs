using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Reads and writes the rail line list: "Name = #RRGGBB" with semicolons or new lines in between.</summary>
    public static class LinePresets
    {
        public const string Default =
            "Red = #DA291C; Green = #00843D; Yellow = #FFC72C; Blue = #0057B8; Orange = #ED8B00; " +
            "Silver = #A2AAAD; Purple = #80276C";

        public static string Format(IEnumerable<LinePreset> presets) =>
            string.Join("; ", presets.Select(p => Row(p.Name, "#" + p.Color.ToString("X6"))));

        /// <summary>One entry. The characters that separate entries cannot be part of a name.</summary>
        public static string Row(string name, string color) =>
            Clean(name).Replace("=", "").Trim() + " = " + Clean(color).Trim();

        private static string Clean(string text) =>
            new string((text ?? "").Where(c => c != ';' && !char.IsControl(c)).ToArray());

        public static List<LinePreset> Parse(string text, Action<string> warn = null)
        {
            var result = new List<LinePreset>();
            int row = 0;
            foreach (string raw in text.Split('\n', ';'))
            {
                row++;
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#') continue;
                int split = line.LastIndexOfAny(new[] { '=', ',', ':' });
                string name = split < 0 ? "" : line.Substring(0, split).Trim();
                int color = 0;
                if (name.Length == 0 || !TryParseColor(line.Substring(split + 1), out color))
                {
                    warn?.Invoke($"Line {row} is not in the form Name = #RRGGBB and was skipped: {line}");
                    continue;
                }
                if (result.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    warn?.Invoke($"Line {row} repeats the line name {name} and was skipped.");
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
