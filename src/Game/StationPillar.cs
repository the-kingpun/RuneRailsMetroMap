using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// A tall square pillar that marks a station from afar, the same on all four sides: the system logo, a ring for every
    /// line, and the name of the station, which reads downwards.
    /// </summary>
    public sealed class StationPillar : Board
    {
        /// <summary>The slab for white signs. The usual one is black. Only the top of it is seen from close up.</summary>
        public const string LightSlabName = "LightSlab";
        /// <summary>Distance between the drawing and the slab, in metres.</summary>
        private const float Lift = 0.01f;
        /// <summary>Sizes as parts of the width, taken from the pillars of the Washington metro.</summary>
        private const float Edge = 0.08f, LogoSize = 0.84f, Space = 0.1f, RingHeight = 0.18f, AllRings = 0.8f, NameWidth = 0.8f;
        private const float UnitsPerWidth = 200f;
        private static readonly int LightKey = "rrmm_pillar_light".GetStableHashCode();

        private sealed class Side
        {
            public RectTransform Front;
            public Image Background;
            public LogoImage Logo;
            public Text Name;
            public readonly List<Image> Rings = new List<Image>();
        }

        private readonly Side[] _sides = new Side[4];
        private List<Color> _colors = new List<Color>();
        private Transform _darkSlab, _lightSlab;

        protected override float UnitsPerMetre => UnitsPerWidth / Width;
        protected override float ViewDistance => 150f;

        private bool Dark => !Saved(LightKey);

        /// <summary>The sides meet at the edges, so the rings run all the way round.</summary>
        private Vector2 SideSize => new Vector2(Width + Lift * 2f, Height) * Units;

        protected override RectTransform CreateFront()
        {
            var sides = (RectTransform)new GameObject("Sides", typeof(RectTransform)) { layer = gameObject.layer }.transform;
            sides.SetParent(transform, false);
            sides.localPosition = new Vector3(0f, Height / 2f, 0f);
            return sides;
        }

        protected override bool SeenFrom(Vector3 place) => true;

        protected override void Create()
        {
            _darkSlab = transform.Find("New/" + SlabName);
            _lightSlab = transform.Find("New/" + LightSlabName);
            for (int i = 0; i < _sides.Length; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, i * 90f, 0f);
                var side = _sides[i] = new Side { Front = WorldUi.Canvas("Side", Canvas, SideSize, Units) };
                side.Front.localRotation = turn;
                side.Front.localPosition = turn * new Vector3(0f, 0f, -Width / 2f - Lift);
                side.Background = WorldUi.Add<Image>("Background", side.Front);
                WorldUi.Place(side.Background.rectTransform, Vector2.zero, SideSize);
                side.Logo = new LogoImage(side.Front, Vector2.one * (LogoSize * UnitsPerWidth));
                side.Name = WorldUi.Text("Name", side.Front, 125, TextAnchor.MiddleLeft);
                WorldUi.FitText(side.Name, 30, 125);
                side.Name.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                side.Logo.Refresh(Dark);
                Arrange(side);
            }
        }

        private void Arrange(Side side)
        {
            foreach (Image ring in side.Rings) Destroy(ring.gameObject);
            side.Rings.Clear();
            float bottom = -Height / 2f * Units, y = -bottom - Edge * UnitsPerWidth;
            side.Logo.Place(new Vector2(0f, y - side.Logo.Size.y / 2f));
            y -= side.Logo.Size.y + Space * UnitsPerWidth;
            float tall = Mathf.Min(RingHeight, AllRings / Mathf.Max(1, _colors.Count)) * UnitsPerWidth;
            for (int i = 0; i < _colors.Count; i++)
            {
                Image ring = WorldUi.Add<Image>("Ring", side.Front);
                WorldUi.Place(ring.rectTransform, new Vector2(0f, y - tall / 2f), new Vector2(SideSize.x, tall));
                side.Rings.Add(ring);
                y -= tall;
            }
            y -= Space * 1.5f * UnitsPerWidth;
            float length = y - bottom - Edge * 2f * UnitsPerWidth;
            WorldUi.Place(side.Name.rectTransform, new Vector2(0f, y - length / 2f), new Vector2(length, NameWidth * UnitsPerWidth));
        }

        protected override void Look()
        {
            List<Color> colors = StationColors();
            bool changed = !colors.SequenceEqual(_colors);
            _colors = colors;
            string station = Ghost ? WorldUi.SampleName : Station != null ? Station.GetText() : "";
            foreach (Side side in _sides)
            {
                if (changed) Arrange(side);
                if (side.Name.text != station) side.Name.text = station;
            }
        }

        protected override void Draw(Transform eye, float light)
        {
            bool dark = Dark;
            if (_darkSlab != null && _darkSlab.gameObject.activeSelf != dark) _darkSlab.gameObject.SetActive(dark);
            if (_lightSlab != null && _lightSlab.gameObject.activeSelf == dark) _lightSlab.gameObject.SetActive(!dark);
            Color paper = WorldUi.Tint(dark ? new Color(0.04f, 0.04f, 0.04f) : Color.white, light), ink = WorldUi.Tint(dark ? Color.white : Color.black, light);
            foreach (Side side in _sides)
            {
                bool seen = side.Front.InverseTransformPoint(eye.position).z < 0f;
                if (side.Front.gameObject.activeSelf != seen) side.Front.gameObject.SetActive(seen);
                if (!seen) continue;
                if (side.Logo.Refresh(dark)) Arrange(side);
                side.Logo.Draw(light);
                side.Background.color = paper;
                side.Name.color = ink;
                for (int i = 0; i < side.Rings.Count; i++) side.Rings[i].color = WorldUi.Tint(_colors[i], light);
            }
        }

        public override string GetHoverName() => "$rrmm_piece_pillar";

        public override string GetHoverText()
        {
            if (View == null || !View.IsValid()) return "";
            return Localization.instance.Localize("$rrmm_piece_pillar" + (Station == null ? "\n$rrmm_plaque_empty" : "") +
                                                  "\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_plaque_colors");
        }

        public override bool Interact(Humanoid user, bool hold, bool alt) => !hold && View.IsValid() && Toggle(LightKey);
    }
}
