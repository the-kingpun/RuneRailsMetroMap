using System.Collections.Generic;
using BalrondCargoSystems;
using HarmonyLib;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// A stripe around a train cart in the color of the line it is on, or one band for each line where several share the track,
    /// and the system logo in the middle of both sides. The stripe can also give light. Every player's game paints its own, from the map.
    /// </summary>
    public sealed class CartStripe : MonoBehaviour
    {
        private const float LookInterval = 0.5f;
        /// <summary>How far the middle of a cart may be from a track of the map. The map leaves out small bends.</summary>
        private const float OnTrack = 2.5f;

        // All carts of Rune Rails have the same body. The stripe covers the plank below its iron edge, in metres. The game
        // bends the wood by up to 3 cm, differently at every place, so the stripe stands out 4 cm from the straight plank.
        private const float Bottom = 0.705f, Top = 0.807f, Thick = 0.07f;
        private const float SideX = 0.655f, SideLength = 1.62f, EndLength = 0.98f, FrontZ = 0.923f, BackZ = -0.95f;

        /// <summary>The logo is higher than the stripe, and stays between the wheel guards and the top of the side. Wide ones get longer.</summary>
        private const float LogoHeight = 0.28f, LogoLength = 0.84f, LogoLift = 0.005f, LogoUnits = 500f, LogoDistance = 100f;

        /// <summary>Lights of the stripe at full strength: how bright, how far they reach, and where they fade out, in metres.</summary>
        private const float GlowLight = 2f, GlowReach = 5f, GlowNear = 35f, GlowFar = 50f;
        /// <summary>How bright the stripe itself is at full strength.</summary>
        private const float GlowPaint = 1.8f;

        /// <summary>The bands and the paint are the same for all carts. A band goes by how many there are and its number.</summary>
        private static readonly Dictionary<Vector2Int, Mesh> Meshes = new Dictionary<Vector2Int, Mesh>();
        private static readonly Dictionary<int, Material> Paints = new Dictionary<int, Material>();
        /// <summary>The strength of the light that the paints show now, from 0 to 1.</summary>
        private static float _painted;

        private ZNetView _view;
        private readonly List<MeshRenderer> _bands = new List<MeshRenderer>();
        private readonly List<Light> _lights = new List<Light>();
        private readonly LogoImage[] _logos = new LogoImage[2];
        private GameObject _sides;
        private Vector3 _lookedAt;
        private int _revision = -1;
        private int[] _lines = new int[0];
        private float _next;

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            // A cart that is only being placed has no saved object behind it.
            if (GUIManager.IsHeadless() || _view == null || _view.GetZDO() == null) enabled = false;
        }

        private void Update()
        {
            if (Time.time < _next || !_view.IsValid()) return;
            _next = Time.time + LookInterval;
            bool moved = (transform.position - _lookedAt).sqrMagnitude > 0.04f;
            if (moved || _revision != MapNetwork.Revision)
            {
                _lookedAt = transform.position;
                _revision = MapNetwork.Revision;
                P3 place = RailGeometry.ToP3(_lookedAt);
                _lines = MapNetwork.Map.IsIgnored(place, OnTrack) ? new int[0] : MapNetwork.Map.LinesAt(place, OnTrack);
            }
            List<LinePreset> presets = MapNetwork.Map.Presets;
            bool onLine = Settings.Enabled.Value && _lines.Length > 0 && System.Array.TrueForAll(_lines, l => l < presets.Count);
            ShowLogo(onLine && Settings.CartLogo.Value);
            int count = onLine && Settings.CartStripes.Value ? _lines.Length : 0;
            if (_bands.Count != count) Create(count);
            for (int i = 0; i < count; i++)
            {
                Material paint = PaintOf(presets[_lines[i]].Color);
                if (_bands[i].sharedMaterial != paint) _bands[i].sharedMaterial = paint;
            }
            Shine(count, presets);
        }

        private void ShowLogo(bool show)
        {
            Camera camera = Utils.GetMainCamera();
            show = show && camera != null && Vector3.Distance(camera.transform.position, transform.position) < LogoDistance;
            if (show && _sides == null) CreateLogo();
            if (_sides != null && _sides.activeSelf != show) _sides.SetActive(show);
            if (!show) return;
            foreach (LogoImage logo in _logos)
            {
                // The stripe can have any color and the cart is dark, so this is the logo for dark signs.
                if (logo.Refresh(true)) logo.Place(Vector2.zero);
                logo.Draw(WorldUi.Light());
            }
        }

        private void CreateLogo()
        {
            _sides = new GameObject("rrmm_logo") { layer = gameObject.layer };
            _sides.transform.SetParent(transform, false);
            Vector2 room = new Vector2(LogoLength, LogoHeight) * LogoUnits;
            for (int i = 0; i < _logos.Length; i++)
            {
                float side = i == 0 ? -1f : 1f;
                RectTransform front = WorldUi.Canvas("Side", _sides.transform, room, LogoUnits);
                front.localPosition = new Vector3(side * (SideX + LogoLift), (Bottom + Top) / 2f, 0.01f);
                // The front of a canvas is its -Z side.
                front.localRotation = Quaternion.Euler(0f, -90f * side, 0f);
                _logos[i] = new LogoImage(front, room);
            }
        }

        /// <summary>
        /// One light for every color, in a row inside the cart. They cast no shadows, so they light what is around the cart.
        /// Together they are as bright as a single one.
        /// </summary>
        private void Shine(int count, List<LinePreset> presets)
        {
            float strength = 0f;
            Camera camera = Utils.GetMainCamera();
            if (count > 0 && camera != null && Settings.StripeLight.Value > 0)
                strength = Settings.StripeLight.Value / 100f * Mathf.InverseLerp(GlowFar, GlowNear, Vector3.Distance(camera.transform.position, transform.position));
            int needed = strength > 0f ? count : 0;
            while (_lights.Count > needed)
            {
                Destroy(_lights[_lights.Count - 1].gameObject);
                _lights.RemoveAt(_lights.Count - 1);
            }
            while (_lights.Count < needed)
            {
                var light = new GameObject("rrmm_stripe_light").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.type = LightType.Point;
                light.range = GlowReach;
                light.shadows = LightShadows.None;
                _lights.Add(light);
            }
            for (int i = 0; i < needed; i++)
            {
                _lights[i].transform.localPosition = new Vector3(0f, (Bottom + Top) / 2f, SideLength * (0.5f - (i + 0.5f) / needed));
                _lights[i].color = Settings.ToColor(presets[_lines[i]].Color);
                _lights[i].intensity = GlowLight * strength / needed;
            }
        }

        private static Material PaintOf(int color)
        {
            float glow = Settings.StripeLight.Value / 100f;
            if (_painted != glow)
            {
                _painted = glow;
                foreach (var p in Paints) if (p.Value != null) Glow(p.Value, p.Key);
            }
            if (Paints.TryGetValue(color, out Material paint) && paint != null) return paint;
            Paints[color] = paint = new Material(MapPieces.Paint) { mainTexture = Icons.Solid(Settings.ToColor(color)) };
            Glow(paint, color);
            return paint;
        }

        private static void Glow(Material paint, int color)
        {
            if (_painted > 0f) paint.EnableKeyword("_EMISSION");
            else paint.DisableKeyword("_EMISSION");
            paint.SetColor("_EmissionColor", Settings.ToColor(color).linear * (_painted * GlowPaint));
        }

        /// <summary>One band around the cart for every line. Together they are always as tall as a single one.</summary>
        private void Create(int count)
        {
            foreach (MeshRenderer band in _bands) if (band != null) Destroy(band.gameObject);
            _bands.Clear();
            for (int i = 0; i < count; i++)
            {
                var band = new GameObject("rrmm_stripe") { layer = gameObject.layer };
                band.transform.SetParent(transform, false);
                band.AddComponent<MeshFilter>().sharedMesh = MeshOf(count, i);
                _bands.Add(band.AddComponent<MeshRenderer>());
            }
        }

        private static Mesh MeshOf(int count, int number)
        {
            var key = new Vector2Int(count, number);
            if (Meshes.TryGetValue(key, out Mesh mesh) && mesh != null) return mesh;
            // The first line is at the top, as beside a station on the map.
            float tall = (Top - Bottom) / count, y = Top - (number + 0.5f) * tall;
            var shape = new ShapeMesh();
            foreach (float x in new[] { -SideX, SideX })
                shape.Box(new Vector3(x - Mathf.Sign(x) * Thick / 2f, y, 0.01f), new Vector3(Thick, tall, SideLength));
            shape.Box(new Vector3(0f, y, FrontZ - Thick / 2f), new Vector3(EndLength, tall, Thick));
            shape.Box(new Vector3(0f, y, BackZ + Thick / 2f), new Vector3(EndLength, tall, Thick));
            return Meshes[key] = shape.ToMesh("rrmm_stripe");
        }
    }

    [HarmonyPatch]
    internal static class CartPatches
    {
        [HarmonyPatch(typeof(BCSCartRoot), "Awake"), HarmonyPostfix]
        private static void AddStripe(BCSCartRoot __instance)
        {
            if (__instance.GetComponent<CartStripe>() == null) __instance.gameObject.AddComponent<CartStripe>();
        }
    }
}
