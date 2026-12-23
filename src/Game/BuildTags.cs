using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RuneRailsMetroMap.Core;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// Puts the pieces under the build menu categories from the settings. The game calls them usage tags, and a piece
    /// can have several. Names that the game does not have are added to the menu here.
    /// </summary>
    [HarmonyPatch(typeof(ByUsagePieceList))]
    internal static class BuildTags
    {
        /// <summary>Far above the numbers that the game and Jotunn give out.</summary>
        private const int FirstId = 52000;

        public static readonly List<Piece> Pieces = new List<Piece>();
        private static List<string> _others = new List<string>();
        private static readonly Dictionary<int, string> Added = new Dictionary<int, string>();
        /// <summary>Every category in the open menu that is ours by name: new ones, and those that other mods added.</summary>
        private static readonly HashSet<int> Ours = new HashSet<int>();

        public static void Apply()
        {
            var flags = (Piece.UsageTagFlags)0;
            var others = new List<string>();
            foreach (string name in CategoryList.Parse(Settings.BuildCategories.Value))
            {
                string known = Array.Find(Enum.GetNames(typeof(Piece.UsageTagFlags)),
                    n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                if (known != null) flags |= (Piece.UsageTagFlags)Enum.Parse(typeof(Piece.UsageTagFlags), known);
                else others.Add(name);
            }
            _others = others;
            foreach (Piece piece in Pieces) if (piece != null) piece.m_usage = flags;
        }

        private static bool IsOurs(Piece piece) => MapPieces.IsOurs(piece.gameObject.name);

        // Jotunn guesses categories for pieces that have none of the game's own, so set them again.
        [HarmonyPatch("UpdateAvailableTags"), HarmonyPrefix]
        private static void BeforeTags() => Apply();

        // Last, so that categories from other mods are in the list by now.
        [HarmonyPatch("UpdateAvailableTags"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void AfterTags(ByUsagePieceList __instance, PieceTable pieceTable)
        {
            Added.Clear();
            Ours.Clear();
            if (_others.Count == 0 || pieceTable == null || !pieceTable.m_availablePieces.Any(IsOurs)) return;
            for (int k = 0; k < _others.Count; k++)
            {
                int id = -1;
                for (int i = 0; i < __instance.TagCount && id < 0; i++)
                    if (string.Equals(Localization.instance.Localize(__instance.GetTagDisplayName(i)), _others[k], StringComparison.OrdinalIgnoreCase))
                        id = __instance.GetTagIdByIndex(i);
                if (id < 0)
                {
                    id = FirstId + k;
                    Added[id] = _others[k];
                    __instance.m_availableTags.Add(id);
                }
                Ours.Add(id);
            }
        }

        [HarmonyPatch("GetTagDisplayName"), HarmonyPrefix]
        private static bool TagName(ByUsagePieceList __instance, int index, ref string __result)
        {
            if (!Added.TryGetValue(__instance.m_availableTags[index], out string name)) return true;
            __result = name;
            return false;
        }

        [HarmonyPatch("GetAvailablePiecesWithTag"), HarmonyPostfix]
        private static void PiecesWithTag(int tagId, PieceTable pieceTable, IList<Piece> resultOut)
        {
            if (!Ours.Contains(tagId)) return;
            foreach (Piece piece in pieceTable.m_availablePieces)
                if (IsOurs(piece) && !resultOut.Contains(piece)) resultOut.Add(piece);
        }
    }
}
