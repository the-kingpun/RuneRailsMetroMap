using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RuneRailsMetroMap.Core
{
    /// <summary>Building materials as text in the settings: "FineWood:2, BronzeNails:2".</summary>
    public static class MaterialList
    {
        /// <param name="warn">Gets a message for every part that cannot be read. That part is left out.</param>
        public static List<KeyValuePair<string, int>> Parse(string text, Action<string> warn = null)
        {
            var result = new List<KeyValuePair<string, int>>();
            foreach (string part in (text ?? "").Split(',', ';'))
            {
                string entry = part.Trim();
                if (entry.Length == 0) continue;
                int colon = entry.LastIndexOf(':');
                string name = (colon < 0 ? entry : entry.Substring(0, colon)).Trim();
                int amount = 1;
                if (name.Length == 0 || colon >= 0 && !int.TryParse(entry.Substring(colon + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out amount))
                {
                    warn?.Invoke("cannot read \"" + entry + "\". Write an item and a number, as in FineWood:2");
                    continue;
                }
                if (amount == 0) continue;
                if (result.Exists(r => r.Key == name)) warn?.Invoke(name + " is listed twice");
                else result.Add(new KeyValuePair<string, int>(name, amount));
            }
            return result;
        }
    }

    /// <summary>
    /// Players with full access, as text in the settings: "Steam_76561198000000000 = Bob; ...". The names are only there
    /// for people to read.
    /// </summary>
    public static class AccessList
    {
        private const string Steam = "Steam_";

        public static List<KeyValuePair<string, string>> Parse(string text)
        {
            var result = new List<KeyValuePair<string, string>>();
            foreach (string part in (text ?? "").Split(';', ','))
            {
                int equals = part.IndexOf('=');
                string id = (equals < 0 ? part : part.Substring(0, equals)).Trim();
                if (id.Length > 0 && !result.Exists(r => Same(r.Key, id)))
                    result.Add(new KeyValuePair<string, string>(id, equals < 0 ? "" : part.Substring(equals + 1).Trim()));
            }
            return result;
        }

        public static string Format(IEnumerable<KeyValuePair<string, string>> players) =>
            string.Join("; ", players.Select(p => p.Value.Length == 0 ? p.Key : p.Key + " = " + Clean(p.Value)));

        public static bool Contains(string text, string id) => !string.IsNullOrEmpty(id) && Parse(text).Exists(p => Same(p.Key, id));

        /// <summary>The number of a Steam player can stand alone, as in the game's own admin list.</summary>
        public static bool Same(string a, string b) => string.Equals(Short(a), Short(b), StringComparison.OrdinalIgnoreCase);

        private static string Short(string id) => id.StartsWith(Steam, StringComparison.OrdinalIgnoreCase) ? id.Substring(Steam.Length) : id;

        private static string Clean(string name) => new string(name.Where(c => c != ';' && c != ',' && c != '=' && !char.IsControl(c)).ToArray()).Trim();
    }
}
