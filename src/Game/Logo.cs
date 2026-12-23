using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// The logo of the rail system, one image for light signs and one for dark signs. The server reads its image files
    /// and sends them to the players, so nobody else has to install them.
    /// </summary>
    internal static class Logo
    {
        /// <summary>Largest image file, in bytes. Every player downloads it when joining.</summary>
        private const int LargestFile = 1024 * 1024;
        /// <summary>A path in the settings changes with every key, so wait for the end of it.</summary>
        private const float SettingDelay = 1f;

        private static readonly byte[] None = new byte[0];
        private static readonly byte[] PngStart = { 0x89, 0x50, 0x4E, 0x47 }, JpgStart = { 0xFF, 0xD8, 0xFF };

        private static CustomRPC _rpc;
        /// <summary>The images in use. Empty for the built-in ones.</summary>
        private static byte[] _light = None, _dark = None;
        private static Sprite _lightSprite, _darkSprite;
        private static float _timer;

        public static void Register()
        {
            // Jotunn sends large images in parts.
            _rpc = NetworkManager.Instance.AddRPC("Logo", Ignore, Receive);
            Settings.LightLogo.SettingChanged += (_, __) => _timer = SettingDelay;
            Settings.DarkLogo.SettingChanged += (_, __) => _timer = SettingDelay;
        }

        /// <summary>The logo for a dark or a light sign.</summary>
        public static Sprite Get(bool dark)
        {
            if (dark) return _darkSprite ? _darkSprite : _darkSprite = Load(_dark, "logo_dark.png");
            return _lightSprite ? _lightSprite : _lightSprite = Load(_light, "logo_light.png");
        }

        private static Sprite Load(byte[] image, string builtIn)
        {
            Sprite sprite = image.Length > 0 ? Icons.ToSprite(image) : null;
            if (image.Length > 0 && sprite == null) Plugin.Log.LogWarning("Could not show the system logo. Using the built-in logo.");
            return sprite != null ? sprite : Icons.BuiltIn(builtIn);
        }

        public static void OnWorldStart(bool server)
        {
            _timer = 0f;
            if (server) Read();
            else Use(None, None);
        }

        // Server side

        public static void Update(float dt)
        {
            if (_timer > 0f && (_timer -= dt) <= 0f) Reload();
        }

        /// <summary>Reads the files again, and sends them to everybody when they are different.</summary>
        public static void Reload()
        {
            if (Read()) Send(ZRoutedRpc.Everybody);
        }

        public static void Send(long target)
        {
            var package = new ZPackage();
            package.Write(_light);
            package.Write(_dark);
            _rpc.SendPackage(target, package);
        }

        private static bool Read()
        {
            byte[] light = ReadFile(Settings.LightLogo.Value), dark = ReadFile(Settings.DarkLogo.Value);
            // One image is enough for both kinds of signs.
            return Use(light.Length > 0 ? light : dark, dark.Length > 0 ? dark : light);
        }

        private static byte[] ReadFile(string setting)
        {
            string path = (setting ?? "").Trim().Trim('"');
            if (path.Length == 0) return None;
            string problem;
            try
            {
                var file = new FileInfo(Path.Combine(Paths.ConfigPath, path));
                if (!file.Exists) problem = "The file does not exist.";
                else if (file.Length > LargestFile) problem = "The file is larger than 1 MB.";
                else
                {
                    byte[] image = File.ReadAllBytes(file.FullName);
                    if (StartsWith(image, PngStart) || StartsWith(image, JpgStart)) return image;
                    problem = "It is not a PNG or JPG image.";
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                      e is ArgumentException || e is NotSupportedException)
            {
                problem = e.Message;
            }
            Plugin.Log.LogWarning("Could not load the system logo " + path + ". " + problem);
            return None;
        }

        private static bool StartsWith(byte[] data, byte[] start) => data.Length > start.Length && data.Take(start.Length).SequenceEqual(start);

        // Player side

        private static IEnumerator Ignore(long sender, ZPackage package)
        {
            yield break;
        }

        private static IEnumerator Receive(long sender, ZPackage package)
        {
            if (sender != ZRoutedRpc.instance.GetServerPeerID()) yield break;
            byte[] light = package.ReadByteArray(), dark = package.ReadByteArray();
            Use(light, dark);
        }

        /// <summary>Returns whether the images are different from the ones before.</summary>
        private static bool Use(byte[] light, byte[] dark)
        {
            if (light.SequenceEqual(_light) && dark.SequenceEqual(_dark)) return false;
            _light = light;
            _dark = dark;
            Drop(ref _lightSprite);
            Drop(ref _darkSprite);
            return true;
        }

        private static void Drop(ref Sprite sprite)
        {
            if (sprite)
            {
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
            sprite = null;
        }
    }

    /// <summary>The system logo on a sign. It keeps the proportions of the image.</summary>
    internal sealed class LogoImage
    {
        private readonly Image _image;
        private readonly Vector2 _room;
        /// <summary>Its size in canvas units.</summary>
        public Vector2 Size { get; private set; }

        /// <param name="room">The largest size it may have.</param>
        public LogoImage(Transform parent, Vector2 room)
        {
            _image = WorldUi.Add<Image>("Logo", parent);
            _room = room;
        }

        /// <summary>Shows the right image. Returns true when its size has changed, so that the sign has to be laid out again.</summary>
        public bool Refresh(bool dark)
        {
            Sprite sprite = Logo.Get(dark);
            if (_image.sprite == sprite) return false;
            _image.sprite = sprite;
            Vector2 image = sprite.rect.size, before = Size;
            Size = image * Mathf.Min(_room.x / image.x, _room.y / image.y);
            return Size != before;
        }

        public void Place(Vector2 center) => WorldUi.Place(_image.rectTransform, center, Size);

        public void Draw(float light) => _image.color = WorldUi.Tint(Color.white, light);
    }
}
