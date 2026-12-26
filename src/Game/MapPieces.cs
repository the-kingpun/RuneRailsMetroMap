using System.Collections.Generic;
using System.Linq;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>Builds the hammer pieces out of simple shapes, so no asset bundle is needed.</summary>
    internal static class MapPieces
    {
        public const string LineMarkerName = "rrmm_line_marker";
        public const string StationMarkerName = "rrmm_station_marker";
        public const string IgnoreMarkerName = "rrmm_ignore_marker";
        /// <summary>The 4x4 map. It had this name before there were other sizes, and placed maps depend on it.</summary>
        private const string RailMapName = "rrmm_rail_map";
        private const string SmallRailMapName = "rrmm_rail_map_2";
        private const string LargeRailMapName = "rrmm_rail_map_8";
        /// <summary>The 1x4 plaque. Placed plaques depend on the name.</summary>
        private const string PlaqueName = "rrmm_name_plaque";
        /// <summary>The 2x4 sign. Placed signs depend on the name.</summary>
        private const string EtaSignName = "rrmm_eta_sign";
        private const string PillarName = "rrmm_station_pillar";

        /// <summary>Distance from the middle of the track to the sign post, so trains pass beside it.</summary>
        public const float PostOffset = 1.5f;
        private const float PostRadius = 0.065f;
        private const float SignDepth = 0.16f;
        /// <summary>Writing and symbols stand out from the wood by this much on both sides.</summary>
        private const float Raised = 0.012f;

        /// <summary>
        /// Thickness of maps and signs: enough to overlap small trim, and little enough to stay inside a frame of poles.
        /// The game bends its own building pieces a little, so such a frame is never quite straight.
        /// </summary>
        public static float BoardDepth => 0.08f;
        /// <summary>Space along the edge of maps and plaques that a frame of poles or beams may cover.</summary>
        public static float FrameMargin { get; private set; } = 0.3f;

        private static readonly List<string> Names = new List<string>();
        private static Material _wood;
        /// <summary>For things that change their color, by their texture.</summary>
        public static Material Paint { get; private set; }
        private static readonly Dictionary<Material, Texture> Materials = new Dictionary<Material, Texture>();

        public static void Register()
        {
            AddTexts();
            PrefabManager.OnVanillaPrefabsAvailable += Create;
            PrefabManager.OnPrefabsRegistered += AddToRailwayHammer;
            PrefabManager.OnPrefabsRegistered += UseStandardShader;
            Settings.Changed += BuildTags.Apply;
            // The price list needs the items of the world, and admins are only known after a player has joined.
            ItemManager.OnItemsRegistered += Rules.Changed;
            PrefabManager.OnPrefabsRegistered += Rules.Changed;
            SynchronizationManager.OnAdminStatusChanged += Rules.Changed;
            Settings.Changed += Rules.Changed;
        }

        private static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;

            MeasurePole();

            GameObject line = Clone(LineMarkerName, "wood_pole");
            Paint = Plain(0.5f, 0.5f, 0.5f);
            BuildLineMarker(line);
            line.AddComponent<LineMarker>();
            Add(line, "line", "piece_line.png", true);

            GameObject station = Clone(StationMarkerName, "wood_pole");
            BuildStationMarker(station);
            station.AddComponent<StationMarker>();
            Add(station, "station", "piece_station.png", true);

            GameObject ignore = Clone(IgnoreMarkerName, "wood_pole");
            BuildIgnoreMarker(ignore);
            ignore.AddComponent<IgnoreMarker>();
            Add(ignore, "ignore", "piece_ignore.png", true);

            foreach (var map in new[]
                     {
                         new { Name = SmallRailMapName, Size = 2 },
                         new { Name = RailMapName, Size = 4 },
                         new { Name = LargeRailMapName, Size = 8 }
                     })
            {
                GameObject board = Clone(map.Name, "woodwall");
                BuildBoard<RailMapBoard>(board, map.Size, map.Size);
                Add(board, "map" + map.Size, "piece_map" + map.Size + ".png", false);
            }

            foreach (var sign in new[]
                     {
                         new { Name = PlaqueName + "_05", Token = "plaque05", Height = 0.5f },
                         new { Name = PlaqueName, Token = "plaque1", Height = 1f },
                         new { Name = PlaqueName + "_2", Token = "plaque2", Height = 2f },
                         new { Name = PlaqueName + "_4", Token = "plaque4", Height = 4f }
                     })
            {
                GameObject plaque = Clone(sign.Name, "woodwall");
                BuildBoard<NamePlaque>(plaque, sign.Height * 4f, sign.Height);
                Add(plaque, sign.Token, "piece_" + sign.Token + ".png", false);
            }

            foreach (var sign in new[]
                     {
                         new { Name = EtaSignName + "_1", Height = 1 },
                         new { Name = EtaSignName, Height = 2 },
                         new { Name = EtaSignName + "_3", Height = 3 },
                         new { Name = EtaSignName + "_4", Height = 4 }
                     })
            {
                GameObject eta = Clone(sign.Name, "woodwall");
                BuildBoard<EtaSign>(eta, sign.Height * 2f, sign.Height);
                Add(eta, "eta" + sign.Height, "piece_eta" + sign.Height + ".png", false);
            }

            GameObject pillar = Clone(PillarName, "woodwall");
            BuildPillar(pillar);
            Add(pillar, "pillar", "piece_pillar.png", false);

            CartRemote.Create();
        }

        public static bool IsOurs(string prefab) => Names.Contains(prefab);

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
            foreach (string name in Names)
            {
                GameObject piece = ZNetScene.instance.GetPrefab(name);
                if (piece != null && !table.m_pieces.Contains(piece)) table.m_pieces.Add(piece);
            }
        }

        private static void Add(GameObject prefab, string token, string icon, bool marker)
        {
            var config = new PieceConfig
            {
                Name = "$rrmm_piece_" + token,
                Description = "$rrmm_piece_" + token + "_desc",
                PieceTable = "Hammer",
                Category = "Misc",
                CraftingStation = "piece_workbench",
                Icon = Icons.BuiltIn(icon),
                Requirements = Rules.DefaultMaterials(token).Select(m => new RequirementConfig(m.Key, m.Value, 0, true)).ToArray()
            };
            PieceManager.Instance.AddPiece(new CustomPiece(prefab, false, config));
            Names.Add(prefab.name);
            BuildTags.Pieces.Add(prefab.GetComponent<Piece>());
            Rules.AddPiece(token, prefab.GetComponent<Piece>());
            BuildTags.Apply();
            // Jotunn puts pieces on the solid layer. Markers must not block trains or players.
            if (marker) prefab.layer = LayerMask.NameToLayer("piece_nonsolid");
        }

        /// <summary>Copies a vanilla piece for its build, damage and network behaviour, and strips its looks.</summary>
        private static GameObject Clone(string name, string source)
        {
            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (_wood == null)
                _wood = Surface(prefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterial, Icons.Surface("wood.png"));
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
            // These still pointed at the parts removed above. The game then failed half way through removing a piece,
            // which left it standing.
            wear.m_autoCreateFragments = false;
            wear.m_fragmentRoots = new GameObject[0];
            var piece = prefab.GetComponent<Piece>();
            piece.m_clipEverything = true;
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            return prefab;
        }

        private static Transform Looks(GameObject prefab) => prefab.transform.Find("New");

        /// <summary>
        /// A material that gets its color from its texture. It borrows the game's wood material until
        /// <see cref="UseStandardShader"/> runs.
        /// </summary>
        private static Material Surface(Material source, Texture texture)
        {
            var material = new Material(source) { mainTexture = texture };
            Materials[material] = texture;
            return material;
        }

        public static Material Plain(float r, float g, float b) => Surface(_wood, Icons.Solid(new Color(r, g, b)));

        /// <summary>
        /// The game's own piece shader bends every surface at random and does not show material colors, whatever the
        /// material says. Unity's Standard shader does neither. The game has no copy that can be looked up by name, but
        /// Rune Rails uses it for its carts.
        /// </summary>
        private static void UseStandardShader()
        {
            if (GUIManager.IsHeadless()) return;
            Shader shader = FindStandard(ZNetScene.instance.m_prefabs, "Rail") ?? FindStandard(ZNetScene.instance.m_prefabs, "");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Plugin.Log.LogWarning("Standard shader not found. The rail map pieces will look bent.");
                return;
            }
            var clean = new Material(shader);
            clean.SetFloat("_Glossiness", 0.08f);
            clean.SetFloat("_Metallic", 0f);
            foreach (var m in Materials)
            {
                m.Key.shader = shader;
                m.Key.CopyPropertiesFromMaterial(clean);
                m.Key.mainTexture = m.Value;
            }
            Object.Destroy(clean);
        }

        private static Shader FindStandard(List<GameObject> prefabs, string prefix)
        {
            foreach (GameObject prefab in prefabs)
            {
                if (prefab == null || !prefab.name.StartsWith(prefix)) continue;
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && material.shader != null && material.shader.name == "Standard") return material.shader;
            }
            return null;
        }

        private static void MeasurePole()
        {
            GameObject pole = PrefabManager.Instance.GetPrefab("wood_pole");
            float width = 0f;
            foreach (MeshFilter filter in pole.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Vector3 size = filter.sharedMesh.bounds.size;
                // The pole is the long way up, whichever way its model lies.
                float longest = Mathf.Max(size.x, size.y, size.z), shortest = Mathf.Min(size.x, size.y, size.z);
                width = (size.x + size.y + size.z - longest - shortest) * filter.transform.lossyScale.x;
                break;
            }
            // Outside this range the model is not what it was when this was written.
            if (width < 0.15f || width > 0.6f) width = 0.3f;
            FrameMargin = Mathf.Max(0.25f, width / 2f + 0.1f);
            Plugin.Log.LogInfo($"Wood pole {width:0.00} m, frame margin {FrameMargin:0.00} m.");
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

        /// <summary>
        /// A pole beside the track. It goes a little below the rails, because the ground there is often lower. The sign
        /// faces the track, so its plane runs along the direction of travel.
        /// </summary>
        private static Transform Post(GameObject prefab, float height, float signWidth, float signTop)
        {
            const float below = 0.5f;
            Transform looks = Looks(prefab);
            new ShapeMesh().Pole(new Vector3(PostOffset, -below, 0f), PostRadius, height + below).Build(looks, "Post", _wood);
            Collider(prefab, new Vector3(PostOffset, signTop / 2f, 0f), new Vector3(0.25f, signTop, signWidth));
            SnapPoint(prefab, Vector3.zero);
            Guide(prefab);
            return looks;
        }

        /// <summary>A red line from the snap point to the pole. The game shows it only while the piece is being placed.</summary>
        private static void Guide(GameObject prefab)
        {
            if (GUIManager.IsHeadless()) return;
            const float thick = 0.05f, knob = 0.16f;
            GameObject guide = new ShapeMesh()
                .Box(new Vector3(PostOffset / 2f, 0f, 0f), new Vector3(PostOffset, thick, thick))
                .Box(Vector3.zero, new Vector3(knob, knob, knob))
                .Build(prefab.transform, TrackMarker.GuideName, GuideLine.Material);
            guide.AddComponent<GuideLine>();
            guide.SetActive(false);
        }

        private static void BuildLineMarker(GameObject prefab)
        {
            const float radius = 0.45f, height = LineMarker.DotCenter - 0.1f;
            Transform looks = Post(prefab, height - radius + 0.05f, radius * 2f, height + radius);
            var center = new Vector3(PostOffset, height, 0f);
            new ShapeMesh().Disc(center, radius, SignDepth).Build(looks, "Sign", _wood);
            // These go right through the sign, so both sides show the same thing.
            const float depth = LineMarker.DotDepth;
            new ShapeMesh().Disc(new Vector3(PostOffset, LineMarker.DotCenter, 0f), LineMarker.DotRadius, depth).Build(looks, LineMarker.DotName, Plain(0.5f, 0.5f, 0.5f));
            Material dark = Plain(0.07f, 0.06f, 0.05f);
            foreach (int way in new[] { 1, -1 })
            {
                Vector3 arrow = center + new Vector3(0f, -0.26f, way * 0.04f);
                new ShapeMesh()
                    .Plate(arrow, depth, new Vector2(0f, 0.025f), new Vector2(way * 0.09f, 0.025f), new Vector2(way * 0.09f, -0.025f), new Vector2(0f, -0.025f))
                    .Plate(arrow, depth, new Vector2(way * 0.09f, 0.075f), new Vector2(way * 0.19f, 0f), new Vector2(way * 0.09f, -0.075f))
                    .Build(looks, way > 0 ? LineMarker.ForwardName : LineMarker.BackwardName, dark);
            }
        }

        private static void BuildStationMarker(GameObject prefab)
        {
            const float width = StationMarker.PlateWidth + 0.16f, tall = StationMarker.PlateHeight + 0.16f;
            const float height = StationMarker.PlateCenter;
            Transform looks = Post(prefab, height - tall / 2f + 0.05f, width, height + tall / 2f);
            var center = new Vector3(PostOffset, height, 0f);
            new ShapeMesh().Box(center, new Vector3(SignDepth, tall, width)).Build(looks, "Sign", _wood);
            new ShapeMesh().Box(center, new Vector3(StationMarker.PlateDepth, StationMarker.PlateHeight, StationMarker.PlateWidth))
                .Build(looks, "NamePlate", Plain(0.92f, 0.92f, 0.9f));
        }

        private static void BuildIgnoreMarker(GameObject prefab)
        {
            const float radius = 0.3f, height = 1.1f;
            Transform looks = Post(prefab, height - radius + 0.05f, radius * 2f, height + radius);
            var center = new Vector3(PostOffset, height, 0f);
            new ShapeMesh().Disc(center, radius, SignDepth).Build(looks, "Sign", _wood);
            Vector2 Turned(float x, float y) => new Vector2(x - y, x + y) * 0.7071f;
            const float length = 0.18f, half = 0.035f;
            new ShapeMesh()
                .Plate(center, SignDepth + Raised * 2f, Turned(-length, -half), Turned(length, -half), Turned(length, half), Turned(-length, half))
                .Plate(center, SignDepth + Raised * 2f, Turned(-half, -length), Turned(half, -length), Turned(half, length), Turned(-half, length))
                .Build(looks, "Cross", Plain(0.6f, 0.08f, 0.06f));
        }

        /// <summary>A flat board standing on its bottom edge, with a snap point in each corner.</summary>
        private static void BuildBoard<T>(GameObject prefab, float width, float height) where T : Board
        {
            var center = new Vector3(0f, height / 2f, 0f);
            var size = new Vector3(width, height, BoardDepth);
            new ShapeMesh().Box(center, size).Build(Looks(prefab), Board.SlabName, Plain(0.86f, 0.84f, 0.8f));
            // A little more than what is seen, so it is still easy to point at.
            Collider(prefab, center, new Vector3(width, height, Mathf.Max(BoardDepth, 0.1f)));
            foreach (float x in new[] { -width / 2f, width / 2f })
            foreach (float y in new[] { 0f, height })
                SnapPoint(prefab, new Vector3(x, y, 0f));
            var board = prefab.AddComponent<T>();
            board.Width = width;
            board.Height = height;
        }

        /// <summary>A square pillar with snap points in the middle of its top and bottom.</summary>
        private static void BuildPillar(GameObject prefab)
        {
            const float width = 0.5f, height = 4f;
            var center = new Vector3(0f, height / 2f, 0f);
            var size = new Vector3(width, height, width);
            new ShapeMesh().Box(center, size).Build(Looks(prefab), Board.SlabName, Plain(0.06f, 0.06f, 0.06f));
            new ShapeMesh().Box(center, size).Build(Looks(prefab), StationPillar.LightSlabName, Plain(0.86f, 0.84f, 0.8f)).SetActive(false);
            Collider(prefab, center, size);
            SnapPoint(prefab, Vector3.zero);
            SnapPoint(prefab, new Vector3(0f, height, 0f));
            var pillar = prefab.AddComponent<StationPillar>();
            pillar.Width = width;
            pillar.Height = height;
        }

        private static void AddTexts()
        {
            LocalizationManager.Instance.GetLocalization().AddTranslation("English", new Dictionary<string, string>
            {
                { "rrmm_piece_line", "Rail Line Marker" },
                { "rrmm_piece_line_desc", "Attach to a track to give its rail line a color on the map. The arrows show which way the color runs." },
                { "rrmm_piece_station", "Rail Station Marker" },
                { "rrmm_piece_station_desc", "Shows a named stop on the map. Snaps to a track, but works anywhere, so you can plan a station first." },
                { "rrmm_piece_ignore", "Rail Ignore Track" },
                { "rrmm_piece_ignore_desc", "Attach to a track to leave the whole line of track, and the trains on it, off the map." },
                { "rrmm_piece_map2", "Rail Map 2x2" },
                { "rrmm_piece_map2_desc", "Shows all rail lines, stations and trains. Use it to update the rail map." },
                { "rrmm_piece_map4", "Rail Map 4x4" },
                { "rrmm_piece_map4_desc", "Shows all rail lines, stations and trains. Use it to update the rail map." },
                { "rrmm_piece_map8", "Rail Map 8x8" },
                { "rrmm_piece_map8_desc", "Shows all rail lines, stations and trains. Use it to update the rail map." },
                { "rrmm_piece_plaque", "Rail Station Name Plaque" },
                { "rrmm_piece_plaque05", "Rail Station Name Plaque 0.5x2" },
                { "rrmm_piece_plaque05_desc", "Shows the name and line colors of the nearest rail station." },
                { "rrmm_piece_plaque1", "Rail Station Name Plaque 1x4" },
                { "rrmm_piece_plaque1_desc", "Shows the name and line colors of the nearest rail station." },
                { "rrmm_piece_plaque2", "Rail Station Name Plaque 2x8" },
                { "rrmm_piece_plaque2_desc", "Shows the name and line colors of the nearest rail station." },
                { "rrmm_piece_plaque4", "Rail Station Name Plaque 4x16" },
                { "rrmm_piece_plaque4_desc", "Shows the name and line colors of the nearest rail station." },
                { "rrmm_piece_pillar", "Rail Station Pillar 0.5x4" },
                { "rrmm_piece_pillar_desc", "Marks a station from afar. Shows the system logo, the line colors and the name of the nearest rail station on all four sides." },
                { "rrmm_piece_eta", "Rail ETA Sign" },
                { "rrmm_piece_eta1", "Rail ETA Sign 1x2" },
                { "rrmm_piece_eta1_desc", "Lists the stations on the line of the nearest rail station, in both directions, with the travel time by train." },
                { "rrmm_piece_eta2", "Rail ETA Sign 2x4" },
                { "rrmm_piece_eta2_desc", "Lists the stations on the line of the nearest rail station, in both directions, with the travel time by train." },
                { "rrmm_piece_eta3", "Rail ETA Sign 3x6" },
                { "rrmm_piece_eta3_desc", "Lists the stations on the line of the nearest rail station, in both directions, with the travel time by train." },
                { "rrmm_piece_eta4", "Rail ETA Sign 4x8" },
                { "rrmm_piece_eta4_desc", "Lists the stations on the line of the nearest rail station, in both directions, with the travel time by train." },
                { "rrmm_eta_unknown", "This station is not on the rail map yet.\nUse a Rail Map to update it." },
                { "rrmm_eta_none", "No travel times to other stations on this line.\nUse a Rail Map after building tracks." },
                { "rrmm_sample_stop", "Station" },
                { "rrmm_map", "Rail Map" },
                { "rrmm_line_next", "Next line" },
                { "rrmm_line_direction", "Change direction" },
                { "rrmm_line_left", "Runs to the left" },
                { "rrmm_line_right", "Runs to the right" },
                { "rrmm_line_both", "Runs both ways" },
                { "rrmm_station_rename", "Name the station" },
                { "rrmm_station_type", "Minor or major station" },
                { "rrmm_station_minor", "Minor station" },
                { "rrmm_station_major", "Major station" },
                { "rrmm_station_unnamed", "Unnamed station" },
                { "rrmm_station_topic", "Station name" },
                { "rrmm_ignore_help", "This line of track is left off the rail map" },
                { "rrmm_loose", "Not attached to a track" },
                { "rrmm_trip_go", "Send the train to this station" },
                { "rrmm_trip_cancel", "Cancel the trip to this station" },
                { "rrmm_trip_set", "Next stop:" },
                { "rrmm_trip_later", "Transfer there to the" },
                { "rrmm_trip_board", "Take a seat on the" },
                { "rrmm_trip_within", "to leave. It waits for" },
                { "rrmm_trip_cancelled", "Trip cancelled" },
                { "rrmm_trip_arrived", "Arrived at" },
                { "rrmm_trip_lost", "The train has left its route. Trip cancelled." },
                { "rrmm_trip_obstacle", "Something is in the way. Clear the track, then start the train again." },
                { "rrmm_trip_blocked", "The track ends here. Trip cancelled." },
                { "rrmm_trip_expired", "The train has stood still for too long. Trip cancelled." },
                { "rrmm_trip_left", "The train has just left" },
                { "rrmm_trip_moving", "Wait until the train has stopped" },
                { "rrmm_trip_notrain", "No train with an engine nearby" },
                { "rrmm_trip_here", "The train is already at this station" },
                { "rrmm_trip_noroute", "No route currently possible" },
                { "rrmm_trip_change", "Transfer here to the" },
                { "rrmm_trip_nochange", "None of its trains is standing here right now." },
                { "rrmm_trip_later_none", "The trip has ended. No train came for the" },
                { "rrmm_trip_line", "line" },
                { "rrmm_trip_otherline", "train without a line color" },
                { "rrmm_item_remote", "Cart Remote" },
                { "rrmm_item_remote_desc", "Attack: stop all moving trains within 100 m.\nSecondary attack: in a station, call the nearest train of this line." },
                { "rrmm_remote_nothing", "No moving train within 100 m" },
                { "rrmm_remote_stopped", "Train stopped" },
                { "rrmm_remote_stopped_more", "trains stopped" },
                { "rrmm_remote_broken", "The remote does not work with this version of Rune Rails" },
                { "rrmm_summon", "Summon the nearest train" },
                { "rrmm_summon_ok", "A train is coming to" },
                { "rrmm_summon_ok_here", "A train is coming to you" },
                { "rrmm_summon_none", "There are no trains on this line" },
                { "rrmm_summon_busy", "All trains are in use on this line" },
                { "rrmm_summon_noroom", "The track to this place is blocked or too short for the train" },
                { "rrmm_summon_notrack", "There is no track near you" },
                { "rrmm_summon_here", "A train is already here" },
                { "rrmm_summon_coming", "A train is already on its way" },
                { "rrmm_summon_failed", "The train did not arrive. Try again." },
                { "rrmm_denied", "An admin of this server has reserved this" },
                { "rrmm_denied_build", "An admin of this server has reserved this piece" },
                { "rrmm_map_update", "Update the rail map" },
                { "rrmm_map_background", "White or world map background" },
                { "rrmm_plaque_colors", "White or black background" },
                { "rrmm_sample_station", "My Station" },
                { "rrmm_always_names", "Always Display Station Names" },
                { "rrmm_plaque_empty", "No named station marker nearby" },
                { "rrmm_hide_icons", "Rail lines only" },
                { "rrmm_show_icons", "Show all icons" },
                { "rrmm_msg_scanning", "Surveying the rails..." },
                { "rrmm_msg_done", "Rail map updated" },
                { "rrmm_msg_uptodate", "The rail map was updated a moment ago" },
                { "rrmm_msg_failed", "The rail map could not be updated. See the server log." },
                { "rrmm_msg_noserver", "No answer. The server needs Rune Rails Metro Map too." },
                { "rrmm_tracks", "tracks" },
                { "rrmm_stations", "stations" },
                { "rrmm_ignored", "tracks ignored" },
                { "rrmm_loose_markers", "markers are not attached to a track" }
            });
        }
    }
}
