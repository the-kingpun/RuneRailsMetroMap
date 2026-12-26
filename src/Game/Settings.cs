using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using AssetUtils = Jotunn.Utils.AssetUtils;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    internal static class Settings
    {
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> AlwaysShowLabels;
        public static ConfigEntry<int> SelfIllumination;
        public static ConfigEntry<int> MainMapNameSize;
        public static ConfigEntry<int> BoardNameSize;
        public static ConfigEntry<int> MainMapIconSize;
        public static ConfigEntry<int> BoardIconSize;
        public static ConfigEntry<int> MainMapLineSize;
        public static ConfigEntry<int> BoardLineSize;
        public static ConfigEntry<bool> CartStripes;
        public static ConfigEntry<int> StripeLight;
        public static ConfigEntry<bool> CartLogo;
        public static ConfigEntry<bool> Headlights;
        public static ConfigEntry<int> HeadlightBrightness;
        public static ConfigEntry<Color> HeadlightColor;
        public static ConfigEntry<int> HeadlightBeamSize;
        public static ConfigEntry<bool> SmoothStops;
        public static ConfigEntry<int> DepartureTimer;
        public static ConfigEntry<int> TransferTimer;
        public static ConfigEntry<string> BuildCategories;
        public static ConfigEntry<string> DefaultLineColor;
        public static ConfigEntry<float> StationRadius;
        public static ConfigEntry<string> MinorStationIcon;
        public static ConfigEntry<string> MajorStationIcon;
        public static ConfigEntry<string> TrainIcon;
        public static ConfigEntry<string> LightLogo;
        public static ConfigEntry<string> DarkLogo;

        private static ConfigEntry<string> _lines;

        /// <summary>Where 0.1.0 and 0.2.0 kept the lines.</summary>
        private static string OldLinesFile => Path.Combine(Paths.ConfigPath, "RuneRailsMetroMap.lines.txt");

        /// <summary>Raised when any setting changes, so open maps can redraw.</summary>
        public static event Action Changed;

        public static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enable", true,
                "Master switch. Turns the rail map overlay on or off.");
            AlwaysShowLabels = config.Bind("General", "Always display station labels", true, new ConfigDescription(
                "Always show station names on the main map and on Rail Maps. When off, a name shows only while you point " +
                "at its station. The checkbox on the main map is the same setting.",
                null, new ConfigurationManagerAttributes { DispName = "Always display station names" }));
            SelfIllumination = config.Bind("General", "Sign and Map Self-Illumination", 50, new ConfigDescription(
                "How much signs and Rail Maps ignore the light around them, in percent. At 0 they are as bright as the " +
                "day and dark at night. At 100 they always have the same medium brightness.",
                new AcceptableValueRange<int>(0, 100)));
            var size = new AcceptableValueRange<int>(50, 300);
            MainMapNameSize = config.Bind("General", "Station name size on the main map", 100,
                new ConfigDescription("Size of the letters in percent.", size));
            BoardNameSize = config.Bind("General", "Station name size on Rail Maps", 100,
                new ConfigDescription("Size of the letters on the map object, in percent.", size));
            MainMapIconSize = config.Bind("General", "Main Map Station Icon Size", 100,
                new ConfigDescription("Size of the station icons on the main map and the corner map, in percent.", size));
            BoardIconSize = config.Bind("General", "Map Object Station Icon Size", 100,
                new ConfigDescription("Size of the station icons on Rail Maps, in percent.", size));
            MainMapLineSize = config.Bind("General", "Main Map Line Thickness", 100,
                new ConfigDescription("Thickness of the rail lines on the main map and the corner map, in percent.", size));
            BoardLineSize = config.Bind("General", "Map Object Line Thickness", 100,
                new ConfigDescription("Thickness of the rail lines on Rail Maps, in percent.", size));
            // The order keeps these three together. Settings with a lower number are farther down.
            CartStripes = config.Bind("General", "Line Color Stripe on Carts", true, new ConfigDescription(
                "Paints a stripe around every train cart in the color of the line it is on. Carts on track without a line stay as they are.",
                null, new ConfigurationManagerAttributes { Order = -1 }));
            StripeLight = config.Bind("General", "Cart Stripes Emit Light", 0, new ConfigDescription(
                "How much the stripes on carts glow and light up what is around them, each in its own color. At 0 they give no light.",
                new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { Order = -2 }));
            CartLogo = config.Bind("General", "System Logo on Carts", true, new ConfigDescription(
                "Shows the system logo on both sides of every train cart, in the middle of the stripe. Carts on track without a line stay as they are.",
                null, new ConfigurationManagerAttributes { Order = -3 }));
            Headlights = config.Bind("Headlights", "Headlights", true, new ConfigDescription(
                "Puts headlights on the front of power carts. They are on from 6 PM to 6 AM. In a train with several power carts, " +
                "only the one that drives, or drove last, has them on. The one at the other end has red tail lights instead, brighter while the train stands.", null, new ConfigurationManagerAttributes { Order = 4 }));
            HeadlightBrightness = config.Bind("Headlights", "Headlight Brightness", 50, new ConfigDescription(
                "Brightness of the headlights and tail lights, in percent.", new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { Order = 3 }));
            HeadlightColor = config.Bind("Headlights", "Headlight Color", new Color(1f, 0.9f, 0.7f), new ConfigDescription(
                "Color of the headlights, as hex numbers for red, green, blue and alpha. Alpha does nothing.", null, new ConfigurationManagerAttributes { Order = 2 }));
            HeadlightBeamSize = config.Bind("Headlights", "Headlight Beam Size", 60, new ConfigDescription(
                "How wide the beam of the headlights is, in degrees.", new AcceptableValueRange<int>(10, 120), new ConfigurationManagerAttributes { Order = 1 }));
            SmoothStops = config.Bind("Trains", "Smooth Stops and Starts", true, new ConfigDescription(
                "Trains slow down before they stop, and speed up after it. Slow speed rails connected to the stop make the way longer. " +
                "When off, trains stop and start at full speed, as in Rune Rails. On a server, the server's setting counts.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            var minutes = new AcceptableValueRange<int>(1, 60);
            DepartureTimer = config.Bind("Destination mode", "Departure Timer", 1, new ConfigDescription(
                "How many minutes a train waits for someone to take a seat after a station was chosen on a Rail Map. " +
                "On a server, the server's setting counts.", minutes, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            TransferTimer = config.Bind("Destination mode", "Transfer Departure Timer", 5, new ConfigDescription(
                "The same for the next train of a trip, when passengers have to change to another line. " +
                "A trip also ends when its train has not moved for this long. " +
                "On a server, the server's setting counts.", minutes, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BuildCategories = config.Bind("General", "Build menu categories", "", new ConfigDescription(
                "Categories of the build menu that show the pieces of this mod, with commas in between, as in " +
                "Transport, Decor. A name that is not in the menu yet becomes a new category. Empty for Misc."));
            DefaultLineColor = config.Bind("General", "Default color for undefined rail lines", "#404040",
                "Hex color for tracks that no line marker is connected to.");
            StationRadius = config.Bind("General", "Station search radius", 20f, new ConfigDescription(
                "How far, in metres, maps and signs look for station and line markers. A station also belongs to every " +
                "rail line that comes this close to it. The server's setting counts.",
                new AcceptableValueRange<float>(1f, 60f), new ConfigurationManagerAttributes { IsAdminOnly = true }));

            _lines = config.Bind("Rail lines", "Lines", LinePresets.Default, new ConfigDescription(
                "The lines a line marker cycles through, in this order. Each one is a name and a hex color, as in " +
                "Red = #DA291C, with a semicolon between lines. On a server, the server's list counts.",
                null, new ConfigurationManagerAttributes { CustomDrawer = new LineListDrawer().Draw, HideSettingName = true, HideDefaultButton = true }));
            ImportOldLines();
            _lines.SettingChanged += (_, __) => MapNetwork.LinesChanged();

            Rules.Bind(config);

            const string iconHelp = " Leave empty for the built-in icon. PNG, square, transparent background, " +
                                    "128x128 recommended (64 to 256 works). Full path, or a path relative to BepInEx/config.";
            MinorStationIcon = config.Bind("Icons", "Minor station icon", "", "Image for minor stations." + iconHelp);
            MajorStationIcon = config.Bind("Icons", "Major station icon", "", "Image for major stations." + iconHelp);
            TrainIcon = config.Bind("Icons", "Train icon", "", "Image for trains." + iconHelp);

            const string logoHelp = " Leave empty for the built-in logo. If only one of the two logos is set, it is used on " +
                                    "all signs. PNG or JPG, up to 1 MB, 256 pixels tall recommended. Full path, or a path relative " +
                                    "to BepInEx/config. On a server, the server's logo counts, and players get it from there.";
            LightLogo = config.Bind("Icons", "System logo for light signs", "", "The logo of the rail system on signs with a white background." + logoHelp);
            DarkLogo = config.Bind("Icons", "System logo for dark signs", "", "The logo of the rail system on signs with a black background, and on Rail Maps with the world map." + logoHelp);

            config.SettingChanged += (_, __) =>
            {
                Icons.Clear();
                Changed?.Invoke();
            };
        }

        /// <summary>Moves the lines from the old separate file into the settings, once.</summary>
        private static void ImportOldLines()
        {
            try
            {
                if (!File.Exists(OldLinesFile)) return;
                List<LinePreset> old = LinePresets.Parse(File.ReadAllText(OldLinesFile), WarnAboutLine);
                if (old.Count > 0) _lines.Value = LinePresets.Format(old);
                string done = OldLinesFile + ".imported";
                File.Copy(OldLinesFile, done, true);
                File.Delete(OldLinesFile);
                Plugin.Log.LogInfo("The rail lines are now in the settings. The old list is kept as " + done);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Plugin.Log.LogWarning("Could not take over " + OldLinesFile + ". " + e.Message);
            }
        }

        /// <summary>Picks up changes made to the file by hand, as on a dedicated server.</summary>
        public static void Reload()
        {
            try
            {
                _lines.ConfigFile.Reload();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Plugin.Log.LogWarning("Could not read the settings again. " + e.Message);
            }
        }

        private static void WarnAboutLine(string message) => Plugin.Log.LogWarning("Rail lines: " + message);

        public static Color DefaultColor =>
            ToColor(LinePresets.TryParseColor(DefaultLineColor.Value, out int c) ? c : 0x404040);

        public static Color ToColor(int rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public static List<LinePreset> LoadPresets()
        {
            List<LinePreset> presets = LinePresets.Parse(_lines.Value, WarnAboutLine);
            if (presets.Count > 0) return presets;
            Plugin.Log.LogWarning("There are no rail lines in the settings. Using the built-in lines.");
            return LinePresets.Parse(LinePresets.Default);
        }
    }

    internal static class Icons
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Minor => Get(Settings.MinorStationIcon.Value, "station_minor.png");
        public static Sprite Major => Get(Settings.MajorStationIcon.Value, "station_major.png");
        public static Sprite Train => Get(Settings.TrainIcon.Value, "train.png");

        public static Sprite Here => Get("", "here.png");
        public static Sprite Dot => Get("", "dot.png");
        public static Sprite Arrow => Get("", "arrow.png");

        public static void Clear() => Cache.Clear();

        private static Sprite Get(string custom, string builtIn)
        {
            string key = builtIn + "|" + custom;
            if (Cache.TryGetValue(key, out Sprite sprite) && sprite) return sprite;
            sprite = null;
            string path = (custom ?? "").Trim().Trim('"');
            if (path.Length > 0)
            {
                try
                {
                    sprite = ToSprite(File.ReadAllBytes(Path.Combine(Paths.ConfigPath, path)));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                          e is ArgumentException || e is NotSupportedException)
                {
                    Plugin.Log.LogWarning(e.Message);
                }
                if (sprite == null) Plugin.Log.LogWarning("Could not load icon " + path + ". Using the built-in icon.");
            }
            if (sprite == null) sprite = BuiltIn(builtIn);
            return Cache[key] = sprite;
        }

        public static Sprite BuiltIn(string name) => ToSprite(Read(name));

        /// <summary>
        /// A small repeating texture for models. It looks blocky close up, like the game's own. Every pixel becomes a block
        /// of pixels, because a texture that is blocky by its filter flickers from far away.
        /// </summary>
        public static Texture2D Surface(string name)
        {
            const int block = 8;
            var small = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            AssetUtils.LoadImage(small, Read(name));
            Color32[] from = small.GetPixels32();
            int width = small.width, wide = width * block, tall = small.height * block;
            UnityEngine.Object.Destroy(small);
            var pixels = new Color32[wide * tall];
            for (int y = 0; y < tall; y++)
            for (int x = 0; x < wide; x++)
                pixels[y * wide + x] = from[y / block * width + x / block];
            var texture = new Texture2D(wide, tall, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }

        private static readonly Dictionary<Color, Texture2D> Solids = new Dictionary<Color, Texture2D>();

        /// <summary>A texture of one color.</summary>
        public static Texture2D Solid(Color color)
        {
            if (Solids.TryGetValue(color, out Texture2D texture) && texture) return texture;
            texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            texture.SetPixels(pixels);
            texture.Apply();
            return Solids[color] = texture;
        }

        private static byte[] Read(string name)
        {
            using (Stream s = typeof(Icons).Assembly.GetManifestResourceStream(name))
            {
                var data = new MemoryStream();
                s.CopyTo(data);
                return data.ToArray();
            }
        }

        public static Sprite ToSprite(byte[] png)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!AssetUtils.LoadImage(texture, png)) return null;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 8;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }
    }
}
