using System.Collections.Generic;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>When the headlights of a train are on, and on which of its engines.</summary>
    public static class HeadlightRules
    {
        /// <summary>From 6 PM to 6 AM, by the clock on the signs.</summary>
        public static bool IsNight(float dayFraction) => dayFraction < 0.25f || dayFraction >= 0.75f;

        /// <summary>The engine that drives the train, or the one that did so last. Null when nobody knows.</summary>
        /// <param name="active">The engine that drives now, or empty.</param>
        /// <param name="engines">The engines at the ends of the train, and when each was started last. 0 for never.</param>
        public static string Leader(string active, ICollection<KeyValuePair<string, long>> engines)
        {
            if (!string.IsNullOrEmpty(active)) return active;
            if (engines.Count == 1) return engines.First().Key;
            return engines.Where(e => e.Value > 0).OrderByDescending(e => e.Value).ThenBy(e => e.Key, System.StringComparer.Ordinal).FirstOrDefault().Key;
        }
    }
}
