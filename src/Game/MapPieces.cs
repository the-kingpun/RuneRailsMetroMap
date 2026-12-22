using System.Collections.Generic;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>Builds the three hammer pieces out of simple shapes and vanilla wood, so no asset bundle is needed.</summary>
    internal static class MapPieces
    {
        public const string LineMarkerName = "rrmm_line_marker";
        public const string StationMarkerName = "rrmm_station_marker";
        public const string RailMapName = "rrmm_rail_map";

        /// <summary>Distance from the middle of the track to the sign post, so trains pass beside it.</summary>
        private const float PostOffset = 1.5f;

        public static void Register()
        {
            AddTexts();
            PrefabManager.OnVanillaPrefabsAvailable += Create;
            PrefabManager.OnPrefabsRegistered += AddToRailwayHammer;
        }

        private static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;

            GameObject line = Clone(LineMarkerName, "wood_pole", out Material wood);
            BuildLineMarker(line, wood);
            line.AddComponent<LineMarker>();
            Add(line, "line", "piece_line.png", Need("FineWood", 2), Need("BronzeNails", 2));

            GameObject station = Clone(StationMarkerName, "wood_pole", out wood);
            BuildStationMarker(station, wood);
            station.AddComponent<StationMarker>();
            Add(station, "station", "piece_station.png", Need("FineWood", 4), Need("BronzeNails", 4));

            GameObject map = Clone(RailMapName, "woodwall", out wood);
            BuildRailMap(map, wood);
            map.AddComponent<RailMapBoard>();
            Add(map, "map", "piece_map.png", Need("FineWood", 10), Need("BronzeNails", 10), Need("DeerHide", 4));
        }

        /// <summary>Rune Rails has its own hammer. Offer the pieces there too.</summary>
        private static void AddToRailwayHammer()
        {
            GameObject hammer = ZNetScene.instance.GetPrefab("RailwayHammer_bal");
            PieceTable table = hammer != null ? hammer.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_buildPieces : null;
            if (table == null)
            {
                Plugin.Log.LogWarning("Railway Hammer not found. The rail map pieces are only in the normal Hammer.");
                return;
            }
            foreach (string name in new[] { LineMarkerName, StationMarkerName, RailMapName })
            {
                GameObject piece = ZNetScene.instance.GetPrefab(name);
                if (piece != null && !table.m_pieces.Contains(piece)) table.m_pieces.Add(piece);
            }
        }

        private static RequirementConfig Need(string item, int amount) => new RequirementConfig(item, amount, 0, true);

        private static void Add(GameObject prefab, string token, string icon, params RequirementConfig[] requirements)
        {
            var config = new PieceConfig
            {
                Name = "$rrmm_piece_" + token,
                Description = "$rrmm_piece_" + token + "_desc",
                PieceTable = "Hammer",
                Category = "Misc",
                CraftingStation = "piece_workbench",
                Icon = Icons.BuiltIn(icon),
                Requirements = requirements
            };
            PieceManager.Instance.AddPiece(new CustomPiece(prefab, false, config));
            // Jotunn puts pieces on the solid layer. Markers must not block trains or players.
            if (token != "map") prefab.layer = LayerMask.NameToLayer("piece_nonsolid");
        }

        /// <summary>Copies a vanilla piece for its build, damage and network behaviour, and strips its looks.</summary>
        private static GameObject Clone(string name, string source, out Material wood)
        {
            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            wood = prefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            for (int i = prefab.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(prefab.transform.GetChild(i).gameObject);
            foreach (Component c in prefab.GetComponents<Component>())
                if (c is Collider || c is Renderer || c is MeshFilter || c is LODGroup) Object.DestroyImmediate(c);

            Transform looks = new GameObject("New").transform;
            looks.SetParent(prefab.transform, false);
            var wear = prefab.GetComponent<WearNTear>();
            wear.m_new = wear.m_worn = wear.m_broken = looks.gameObject;
            wear.m_noRoofWear = false;
            wear.m_noSupportWear = false;
            var piece = prefab.GetComponent<Piece>();
            piece.m_clipEverything = true;
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            return prefab;
        }

        private static Transform Looks(GameObject prefab) => prefab.transform.Find("New");

        private static GameObject Shape(Transform parent, PrimitiveType type, string name, Material material,
            Vector3 position, Vector3 size, Vector3 angles = default)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            shape.layer = parent.gameObject.layer;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localEulerAngles = angles;
            shape.transform.localScale = size;
            shape.GetComponent<MeshRenderer>().sharedMaterial = material;
            return shape;
        }

        private static Material Plain(Material source, Color color)
        {
            var material = new Material(source) { mainTexture = Texture2D.whiteTexture, color = color };
            return material;
        }

        private static void Collider(GameObject prefab, Vector3 center, Vector3 size)
        {
            var box = prefab.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        private static void SnapPoint(GameObject prefab, Vector3 position)
        {
            var snap = new GameObject("_snappoint") { tag = "snappoint" };
            snap.transform.SetParent(prefab.transform, false);
            snap.transform.localPosition = position;
            snap.SetActive(false);
        }

        /// <summary>Clamp on the track, arm to the side and an upright post.</summary>
        private static void Post(GameObject prefab, Material wood, float height)
        {
            Transform looks = Looks(prefab);
            Shape(looks, PrimitiveType.Cube, "Clamp", wood, new Vector3(0f, 0.03f, 0f), new Vector3(0.3f, 0.06f, 0.2f));
            Shape(looks, PrimitiveType.Cube, "Arm", wood, new Vector3(PostOffset / 2f, 0.03f, 0f), new Vector3(PostOffset, 0.06f, 0.1f));
            Shape(looks, PrimitiveType.Cube, "Post", wood, new Vector3(PostOffset, height / 2f, 0f), new Vector3(0.12f, height, 0.12f));
            Collider(prefab, new Vector3(PostOffset, height / 2f + 0.2f, 0f), new Vector3(0.7f, height + 0.4f, 0.25f));
            SnapPoint(prefab, Vector3.zero);
        }

        private static void BuildLineMarker(GameObject prefab, Material wood)
        {
            Post(prefab, wood, 1.5f);
            Transform looks = Looks(prefab);
            var center = new Vector3(PostOffset, 1.6f, 0f);
            var facing = new Vector3(90f, 0f, 0f);
            Shape(looks, PrimitiveType.Cylinder, "Rim", wood, center, new Vector3(0.6f, 0.07f, 0.6f), facing);
            Shape(looks, PrimitiveType.Cylinder, LineMarker.DiscName, Plain(wood, Color.gray), center,
                new Vector3(0.5f, 0.08f, 0.5f), facing);
        }

        private static void BuildStationMarker(GameObject prefab, Material wood)
        {
            Post(prefab, wood, 2.1f);
            Transform looks = Looks(prefab);
            var center = new Vector3(PostOffset, 2.3f, 0f);
            var facing = new Vector3(90f, 0f, 0f);
            Material black = Plain(wood, new Color(0.05f, 0.05f, 0.05f)), white = Plain(wood, new Color(0.9f, 0.9f, 0.9f));
            Shape(looks, PrimitiveType.Cylinder, "Ring", black, center, new Vector3(0.6f, 0.06f, 0.6f), facing);
            Shape(looks, PrimitiveType.Cylinder, "Center", white, center, new Vector3(0.4f, 0.07f, 0.4f), facing);
            Shape(looks, PrimitiveType.Cylinder, StationMarker.MajorName, black, center, new Vector3(0.24f, 0.08f, 0.24f), facing);
            Shape(looks, PrimitiveType.Cylinder, StationMarker.MajorName + "Center", white, center, new Vector3(0.12f, 0.09f, 0.12f), facing);
            Shape(looks, PrimitiveType.Cube, "NamePlate", white, new Vector3(PostOffset, 1.75f, 0f), new Vector3(1.3f, 0.3f, 0.16f));
        }

        private static void BuildRailMap(GameObject prefab, Material wood)
        {
            const float size = RailMapBoard.BaseSize, half = size / 2f, beam = 0.15f, depth = 0.2f;
            Transform looks = Looks(prefab);
            Shape(looks, PrimitiveType.Cube, "Back", wood, new Vector3(0f, half, 0f), new Vector3(size, size, 0.1f));
            Shape(looks, PrimitiveType.Cube, "Left", wood, new Vector3(-half + beam / 2f, half, 0f), new Vector3(beam, size, depth));
            Shape(looks, PrimitiveType.Cube, "Right", wood, new Vector3(half - beam / 2f, half, 0f), new Vector3(beam, size, depth));
            Shape(looks, PrimitiveType.Cube, "Bottom", wood, new Vector3(0f, beam / 2f, 0f), new Vector3(size, beam, depth));
            Shape(looks, PrimitiveType.Cube, "Top", wood, new Vector3(0f, size - beam / 2f, 0f), new Vector3(size, beam, depth));
            Collider(prefab, new Vector3(0f, half, 0f), new Vector3(size, size, depth));
            foreach (float x in new[] { -half, half })
            foreach (float y in new[] { 0f, half, size })
                SnapPoint(prefab, new Vector3(x, y, 0f));
        }

        private static void AddTexts()
        {
            LocalizationManager.Instance.GetLocalization().AddTranslation("English", new Dictionary<string, string>
            {
                { "rrmm_piece_line", "Rail Line Marker" },
                { "rrmm_piece_line_desc", "Attach to a track to give its rail line a color on the map." },
                { "rrmm_piece_station", "Rail Station Marker" },
                { "rrmm_piece_station_desc", "Attach to a track to show a named stop on the map." },
                { "rrmm_piece_map", "Rail Map" },
                { "rrmm_piece_map_desc", "Shows all rail lines, stations and trains. Use it to update the rail map." },
                { "rrmm_line_next", "Next line" },
                { "rrmm_station_rename", "Name the station" },
                { "rrmm_station_type", "Minor or major station" },
                { "rrmm_station_minor", "Minor station" },
                { "rrmm_station_major", "Major station" },
                { "rrmm_station_unnamed", "Unnamed station" },
                { "rrmm_station_topic", "Station name" },
                { "rrmm_loose", "Not attached to a track" },
                { "rrmm_map_update", "Update the rail map" },
                { "rrmm_map_size", "Change size" },
                { "rrmm_msg_scanning", "Surveying the rails..." },
                { "rrmm_msg_done", "Rail map updated" },
                { "rrmm_msg_uptodate", "The rail map was updated a moment ago" },
                { "rrmm_msg_failed", "The rail map could not be updated. See the server log." },
                { "rrmm_msg_noserver", "No answer. The server needs Rune Rails Metro Map too." },
                { "rrmm_tracks", "tracks" },
                { "rrmm_stations", "stations" },
                { "rrmm_loose_markers", "markers are not attached to a track" }
            });
        }
    }
}
