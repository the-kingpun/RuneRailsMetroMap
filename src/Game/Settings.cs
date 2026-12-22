using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    internal static class Settings
    {
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> AlwaysShowLabels;
        public static ConfigEntry<string> DefaultLineColor;
        public static ConfigEntry<string> MinorStationIcon;
        public static ConfigEntry<string> MajorStationIcon;
        public static ConfigEntry<string> TrainIcon;

        public static string LinesFile => Path.Combine(Paths.ConfigPath, "RuneRailsMetroMap.lines.txt");

        /// <summary>Raised when any setting changes, so open maps can redraw.</summary>
        public static event Action Changed;

        public static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enable", true,
                "Master switch. Turns the rail map overlay on or off.");
            AlwaysShowLabels = config.Bind("General", "Always display station labels", true,
                "Always show station names on the map. When off, a name shows only while you point at its station.");
            DefaultLineColor = config.Bind("General", "Default color for undefined rail lines", "#404040",
                "Hex color for tracks that no line marker is connected to.");

            const string iconHelp = " Leave empty for the built-in icon. PNG, square, transparent background, " +
                                    "128x128 recommended (64 to 256 works). Full path, or a path relative to BepInEx/config.";
            MinorStationIcon = config.Bind("Icons", "Minor station icon", "", "Image for minor stations." + iconHelp);
            MajorStationIcon = config.Bind("Icons", "Major station icon", "", "Image for major stations." + iconHelp);
            TrainIcon = config.Bind("Icons", "Train icon", "", "Image for trains." + iconHelp);

            config.SettingChanged += (_, __) =>
            {
                Icons.Clear();
                Changed?.Invoke();
            };
            LoadPresets();
        }

        public static Color DefaultColor =>
            ToColor(LinePresets.TryParseColor(DefaultLineColor.Value, out int c) ? c : 0x404040);

        public static Color ToColor(int rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public static List<LinePreset> LoadPresets()
        {
            try
            {
                if (!File.Exists(LinesFile)) File.WriteAllText(LinesFile, LinePresets.DefaultFile);
                var presets = LinePresets.Parse(File.ReadAllText(LinesFile), m => Plugin.Log.LogWarning("Rail lines: " + m));
                if (presets.Count > 0) return presets;
                Plugin.Log.LogWarning("No rail lines in " + LinesFile + ". Using the built-in lines.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Plugin.Log.LogWarning("Could not read " + LinesFile + ". Using the built-in lines. " + e.Message);
            }
            return LinePresets.Parse(LinePresets.DefaultFile);
        }
    }

    internal static class Icons
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Minor => Get(Settings.MinorStationIcon.Value, "station_minor.png");
        public static Sprite Major => Get(Settings.MajorStationIcon.Value, "station_major.png");
        public static Sprite Train => Get(Settings.TrainIcon.Value, "train.png");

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

        public static Sprite BuiltIn(string name)
        {
            using (Stream s = typeof(Icons).Assembly.GetManifestResourceStream(name))
            {
                var data = new MemoryStream();
                s.CopyTo(data);
                return ToSprite(data.ToArray());
            }
        }

        private static Sprite ToSprite(byte[] png)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!texture.LoadImage(png)) return null;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }
    }
}
