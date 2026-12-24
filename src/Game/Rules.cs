using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>What players may do with this mod, besides building.</summary>
    internal enum Right { NameStations, LineMarkers, Signs, UpdateMap, Destination, StopTrains, SummonTrains }

    /// <summary>
    /// The server's rules: what everything costs, who may build it and who may use it. They are settings of the server,
    /// which sends them to every player, so all of them go by the same ones. Only admins can change them.
    /// </summary>
    internal static class Rules
    {
        /// <summary>The token of the Cart Remote. All others are pieces.</summary>
        public const string Remote = "remote";

        public sealed class Item
        {
            public string Token, Title, Default;
            public ConfigEntry<string> Materials;
            public ConfigEntry<bool> Allowed;
            public Item(string token, string title, string materials) { Token = token; Title = title; Default = materials; }
        }

        private static readonly Item[] Items =
        {
            new Item("line", "Rail Line Marker", "FineWood:2, BronzeNails:2"),
            new Item("station", "Rail Station Marker", "FineWood:4, BronzeNails:4"),
            new Item("ignore", "Rail Ignore Track", "FineWood:1, BronzeNails:1"),
            new Item("map2", "Rail Map 2x2", "FineWood:4, BronzeNails:4, DeerHide:1"),
            new Item("map4", "Rail Map 4x4", "FineWood:10, BronzeNails:10, DeerHide:4"),
            new Item("map8", "Rail Map 8x8", "FineWood:20, BronzeNails:20, DeerHide:10"),
            new Item("plaque05", "Rail Station Name Plaque 0.5x2", "FineWood:2, BronzeNails:2, DeerHide:1"),
            new Item("plaque1", "Rail Station Name Plaque 1x4", "FineWood:4, BronzeNails:4, DeerHide:1"),
            new Item("plaque2", "Rail Station Name Plaque 2x8", "FineWood:10, BronzeNails:10, DeerHide:4"),
            new Item("plaque4", "Rail Station Name Plaque 4x16", "FineWood:20, BronzeNails:20, DeerHide:10"),
            new Item("eta1", "Rail ETA Sign 1x2", "FineWood:3, BronzeNails:3, DeerHide:1"),
            new Item("eta2", "Rail ETA Sign 2x4", "FineWood:6, BronzeNails:6, DeerHide:2"),
            new Item("eta3", "Rail ETA Sign 3x6", "FineWood:10, BronzeNails:10, DeerHide:4"),
            new Item("eta4", "Rail ETA Sign 4x8", "FineWood:16, BronzeNails:16, DeerHide:8"),
            new Item("pillar", "Rail Station Pillar 0.5x4", "FineWood:8, BronzeNails:8, DeerHide:2"),
            new Item(Remote, "Cart Remote", "FineWood:2, Silver:2, IronNails:4")
        };

        private static readonly Dictionary<Right, ConfigEntry<bool>> Rights = new Dictionary<Right, ConfigEntry<bool>>();
        private static ConfigEntry<string> _fullAccess;

        private static readonly Dictionary<string, string> TokenOfPrefab = new Dictionary<string, string>();
        private static readonly List<KeyValuePair<Item, Piece>> Pieces = new List<KeyValuePair<Item, Piece>>();
        private static Recipe _remote;
        private static bool _changed = true;

        private static Item Get(string token) => Array.Find(Items, i => i.Token == token);

        public static void Bind(ConfigFile config)
        {
            const string materials = "Server - Building materials", building = "Server - Who may build", functions = "Server - Who may use", access = "Server - Full access";
            for (int i = 0; i < Items.Length; i++)
            {
                Item item = Items[i];
                int order = Items.Length - i;
                item.Materials = config.Bind(materials, item.Title, item.Default, new ConfigDescription(
                    "What it takes to " + (item.Token == Remote ? "craft" : "build") + " this: item names as the game uses them internally, and amounts, as in " +
                    "FineWood:2, BronzeNails:2. Empty for nothing. The server's setting counts, and only admins can change it.",
                    null, new ConfigurationManagerAttributes { IsAdminOnly = true, Order = order }));
                item.Allowed = config.Bind(building, item.Title, true, new ConfigDescription(
                    "Whether ordinary players may " + (item.Token == Remote ? "craft" : "build") + " this. Admins and players with full access always may. " +
                    "The server's setting counts.",
                    null, new ConfigurationManagerAttributes { IsAdminOnly = true, Order = order }));
            }

            int left = 7;
            void Add(Right right, string title, string help) => Rights[right] = config.Bind(functions, title, true, new ConfigDescription(
                "Whether ordinary players may " + help + " Admins and players with full access always may. The server's setting counts.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = true, Order = left-- }));
            Add(Right.NameStations, "Name stations", "name and rename stations, and make them minor or major.");
            Add(Right.LineMarkers, "Change line markers", "change the color and the direction of line markers.");
            Add(Right.Signs, "Change signs and maps", "change the background of signs, pillars and Rail Maps, and the line of an ETA sign.");
            Add(Right.UpdateMap, "Update the rail map", "update the rail map with a Rail Map.");
            Add(Right.Destination, "Destination mode", "send a train to a station with a Rail Map.");
            Add(Right.StopTrains, "Stop trains with the Cart Remote", "stop moving trains with a Cart Remote.");
            Add(Right.SummonTrains, "Summon trains", "call a train to a station with a Cart Remote or a Rail Map.");

            _fullAccess = config.Bind(access, "Players with full access", "", new ConfigDescription(
                "Players who may build and use everything of this mod without being an admin of the server: their IDs, with a " +
                "semicolon between players, as in Steam_76561198000000000 = Bob. The name is only a note. In the game, admins " +
                "can pick from the players who are online. They cannot change settings, only admins can.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = true, CustomDrawer = new AccessDrawer().Draw, HideDefaultButton = true }));
        }

        // What everything costs

        /// <summary>For the time until the settings of the server are known.</summary>
        public static IEnumerable<KeyValuePair<string, int>> DefaultMaterials(string token) => MaterialList.Parse(Get(token).Default);

        public static void AddPiece(string token, Piece piece)
        {
            Pieces.Add(new KeyValuePair<Item, Piece>(Get(token), piece));
            TokenOfPrefab[piece.gameObject.name] = token;
        }

        public static void SetRemote(Recipe recipe) => _remote = recipe;

        /// <summary>
        /// A setting or the player's standing has changed. When a player joins, the server's settings arrive one by one, so
        /// they are put into the game together, with the next frame.
        /// </summary>
        public static void Changed() => _changed = true;

        /// <summary>Puts the settings into the game. Before a world has started there is nothing to put them into.</summary>
        public static void Update()
        {
            if (!_changed || ObjectDB.instance == null || ObjectDB.instance.m_items.Count == 0 || ZNet.instance == null) return;
            _changed = false;
            var prices = new Dictionary<string, Piece.Requirement[]>();
            foreach (var p in Pieces)
            {
                if (p.Value == null) continue;
                Piece.Requirement[] needs = Needs(p.Key);
                p.Value.m_resources = prices[p.Value.m_name] = needs;
            }
            // What is standing already gives back by the same list.
            foreach (Piece built in Piece.s_allPieces)
                if (built != null && prices.TryGetValue(built.m_name, out Piece.Requirement[] now)) built.m_resources = now;
            if (_remote == null) return;
            _remote.m_resources = Needs(Get(Remote));
            _remote.m_enabled = MayBuild(Get(Remote));
        }

        private static Piece.Requirement[] Needs(Item item)
        {
            string name = item.Title;
            List<KeyValuePair<string, int>> list = MaterialList.Parse(item.Materials.Value, m => Plugin.Log.LogWarning("Materials for " + name + ": " + m));
            Piece.Requirement[] needs = Find(list, name);
            // Nothing that can be used, although something is written there: better the usual price than none.
            return needs.Length > 0 || item.Materials.Value.Trim().Length == 0 ? needs : Find(MaterialList.Parse(item.Default), name);
        }

        private static Piece.Requirement[] Find(List<KeyValuePair<string, int>> list, string name)
        {
            var needs = new List<Piece.Requirement>();
            foreach (var material in list)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(material.Key);
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (drop == null) Plugin.Log.LogWarning("Materials for " + name + ": there is no item called " + material.Key);
                else needs.Add(new Piece.Requirement { m_resItem = drop, m_amount = material.Value, m_amountPerLevel = 0, m_recover = true });
            }
            return needs.ToArray();
        }

        // Who may do what

        /// <summary>Admins, whoever runs the world, and the players on the list. For the player at this computer.</summary>
        private static bool FullAccess
        {
            get
            {
                if (ZNet.instance == null || ZNet.instance.IsServer() || SynchronizationManager.Instance.PlayerIsAdmin) return true;
                return AccessList.Contains(_fullAccess.Value, UserInfo.GetLocalUser().UserId.ToString());
            }
        }

        private static bool MayBuild(Item item) => item.Allowed.Value || FullAccess;

        public static bool MayBuild(string prefab) => !TokenOfPrefab.TryGetValue(prefab, out string token) || MayBuild(Get(token));

        public static bool May(Right right) => Rights[right].Value || FullAccess;

        /// <summary>Tells the player when the answer is no.</summary>
        public static bool Allows(Right right)
        {
            if (May(right)) return true;
            MapNetwork.ShowMessage("$rrmm_denied");
            return false;
        }

        /// <summary>The same for another player, on the server.</summary>
        public static bool Allows(Right right, long sender)
        {
            if (Rights[right].Value) return true;
            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            if (peer == null) return sender == ZDOMan.GetSessionID();
            string id = peer.m_socket.GetHostName();
            return ZNet.instance.IsAdmin(id) || AccessList.Contains(_fullAccess.Value, id);
        }

        /// <summary>A line of help, in grey when the player may not do it.</summary>
        public static string Help(Right right, string key, string text) =>
            May(right) ? "\n[<color=yellow><b>" + key + "</b></color>] " + text : "\n<color=#808080>[" + key + "] " + text + "</color>";
    }

    /// <summary>The players with full access, in the in-game settings window (Configuration Manager).</summary>
    internal sealed class AccessDrawer
    {
        private string _id = "";

        public void Draw(ConfigEntryBase entry)
        {
            var value = (string)entry.BoxedValue;
            List<KeyValuePair<string, string>> players = AccessList.Parse(value);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && (ZNet.instance == null || SynchronizationManager.Instance.PlayerIsAdmin);
            GUILayout.BeginVertical();
            int remove = -1;
            for (int i = 0; i < players.Count; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(players[i].Value.Length > 0 ? players[i].Value + "  (" + players[i].Key + ")" : players[i].Key);
                if (GUILayout.Button("Remove", GUILayout.Width(70f))) remove = i;
                GUILayout.EndHorizontal();
            }
            if (players.Count == 0) GUILayout.Label("Only admins have full access.");

            KeyValuePair<string, string>? add = null;
            if (ZNet.instance != null)
                foreach (ZNet.PlayerInfo player in ZNet.instance.GetPlayerList())
                {
                    string id = player.m_userInfo.m_id.ToString();
                    if (!player.m_userInfo.m_id.IsValid || players.Exists(p => AccessList.Same(p.Key, id))) continue;
                    if (GUILayout.Button("Give full access to " + player.m_name)) add = new KeyValuePair<string, string>(id, player.m_name);
                }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Player ID", GUILayout.Width(70f));
            _id = GUILayout.TextField(_id, 60);
            if (GUILayout.Button("Add", GUILayout.Width(70f)) && _id.Trim().Length > 0)
            {
                add = new KeyValuePair<string, string>(_id.Trim(), "");
                _id = "";
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUI.enabled = enabled;

            if (remove < 0 && add == null) return;
            if (remove >= 0) players.RemoveAt(remove);
            if (add != null) players.Add(add.Value);
            entry.BoxedValue = AccessList.Format(players);
        }
    }
}
