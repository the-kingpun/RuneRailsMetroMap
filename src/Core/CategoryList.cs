using System;
using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Reads the comma-separated list of build menu categories.</summary>
    public static class CategoryList
    {
        public const string Default = "Misc";

        public static List<string> Parse(string text)
        {
            List<string> names = (text ?? "").Split(',').Select(n => n.Trim().TrimEnd('.').Trim())
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0) names.Add(Default);
            return names;
        }
    }
}
