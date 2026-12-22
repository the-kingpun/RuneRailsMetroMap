using System.Collections.Generic;

namespace RuneRailsMetroMap.Core
{
    public sealed class CartInput
    {
        public string Id, Front, Back, ActiveEngine;
        public bool Powered;
        /// <summary>Stable sort key, so the icon does not jump between engines.</summary>
        public string Key;
    }

    public static class Trains
    {
        /// <summary>Groups coupled carts and picks one power cart per train.</summary>
        public static List<CartInput> LeadEngines(List<CartInput> carts)
        {
            var parent = new int[carts.Count];
            var byId = new Dictionary<string, int>();
            for (int i = 0; i < carts.Count; i++)
            {
                parent[i] = i;
                if (!string.IsNullOrEmpty(carts[i].Id)) byId[carts[i].Id] = i;
            }
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int i = 0; i < carts.Count; i++)
                foreach (string other in new[] { carts[i].Front, carts[i].Back })
                    if (!string.IsNullOrEmpty(other) && byId.TryGetValue(other, out int j)) parent[Find(i)] = Find(j);

            var lead = new Dictionary<int, CartInput>();
            for (int i = 0; i < carts.Count; i++)
            {
                CartInput c = carts[i];
                if (!c.Powered) continue;
                int root = Find(i);
                if (!lead.TryGetValue(root, out var best) || Better(c, best)) lead[root] = c;
            }
            return new List<CartInput>(lead.Values);
        }

        private static bool Better(CartInput a, CartInput b)
        {
            bool aActive = IsActive(a), bActive = IsActive(b);
            return aActive != bActive ? aActive : string.CompareOrdinal(a.Key, b.Key) < 0;
        }

        private static bool IsActive(CartInput c) => !string.IsNullOrEmpty(c.Id) && c.Id == c.ActiveEngine;
    }
}
