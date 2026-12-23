using System.Collections.Generic;
using System.Linq;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>A wide sign with the system logo, the colors of all lines of the nearest station, and its name.</summary>
    public sealed class NamePlaque : Board
    {
        private static readonly int DarkKey = "rrmm_plaque_dark".GetStableHashCode();

        private sealed class Dot
        {
            public Image Stroke, Fill;
            public Color Color;
        }

        private Image _background;
        private readonly List<Dot> _dots = new List<Dot>();
        private List<Color> _colors = new List<Color>();
        private Text _name;
        private LogoImage _logo;

        /// <summary>The writing area is equally tall in canvas units on every size, so the name grows with the plaque.</summary>
        protected override float UnitsPerMetre => 125f / (Height - Margin * 2f);

        /// <summary>Large plaques are there to be read from afar.</summary>
        protected override float ViewDistance => base.ViewDistance * Mathf.Max(1f, Height);

        private bool Dark => Saved(DarkKey);

        protected override void Create()
        {
            _background = WorldUi.Add<Image>("Background", Canvas);
            WorldUi.Place(_background.rectTransform, Vector2.zero, Size);
            _name = WorldUi.Text("Name", Canvas, 110, TextAnchor.MiddleLeft);
            WorldUi.FitText(_name, 20, 110);
            _logo = new LogoImage(Canvas, new Vector2(SafeSize.x * 0.35f, SafeSize.y));
            _logo.Refresh(Dark);
            Arrange();
        }

        /// <summary>
        /// Puts the logo and one dot for each line in front of the name. Several are stacked and together as tall
        /// as a single one, like the line colors beside a station on the map.
        /// </summary>
        private void Arrange()
        {
            foreach (Dot dot in _dots)
            {
                Destroy(dot.Stroke.gameObject);
                Destroy(dot.Fill.gameObject);
            }
            _dots.Clear();
            Vector2 safe = SafeSize;
            float tall = safe.y * 0.86f, size = tall / Mathf.Max(1, _colors.Count), left = -safe.x / 2f;
            _logo.Place(new Vector2(left + _logo.Size.x / 2f, 0f));
            left += _logo.Size.x + tall * 0.2f;
            for (int i = 0; i < _colors.Count; i++)
            {
                var center = new Vector2(left + size / 2f, tall / 2f - (i + 0.5f) * size);
                _dots.Add(new Dot { Color = _colors[i], Stroke = Circle("Stroke", center, size), Fill = Circle("Dot", center, size * 0.82f) });
            }
            float start = _colors.Count > 0 ? size + tall * (_colors.Count > 1 ? 0.2f : 0.3f) : 0f, width = safe.x / 2f - left - start;
            WorldUi.Place(_name.rectTransform, new Vector2(left + start + width / 2f, 0f), new Vector2(width, safe.y));
        }

        private Image Circle(string name, Vector2 center, float size)
        {
            Image image = WorldUi.Add<Image>(name, Canvas);
            image.sprite = Icons.Dot;
            WorldUi.Place(image.rectTransform, center, new Vector2(size, size));
            return image;
        }

        protected override void Look()
        {
            List<Color> colors = StationColors();
            if (!colors.SequenceEqual(_colors))
            {
                _colors = colors;
                Arrange();
            }
            string station = Ghost ? WorldUi.SampleName : Station != null ? Station.GetText() : "";
            if (_name.text != station) _name.text = station;
        }

        protected override void Draw(Transform eye, float light)
        {
            Color ink = Dark ? Color.white : Color.black, paper = Dark ? new Color(0.04f, 0.04f, 0.04f) : Color.white;
            _background.color = WorldUi.Tint(paper, light);
            if (_logo.Refresh(Dark)) Arrange();
            _logo.Draw(light);
            _name.color = WorldUi.Tint(ink, light);
            foreach (Dot dot in _dots)
            {
                dot.Stroke.color = _name.color;
                dot.Fill.color = WorldUi.Tint(dot.Color, light);
            }
        }

        public override string GetHoverName() => "$rrmm_piece_plaque";

        public override string GetHoverText()
        {
            if (View == null || !View.IsValid()) return "";
            return Localization.instance.Localize("$rrmm_piece_plaque" + (Station == null ? "\n$rrmm_plaque_empty" : "") +
                                                  "\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_plaque_colors");
        }

        public override bool Interact(Humanoid user, bool hold, bool alt) => !hold && View.IsValid() && Toggle(DarkKey);
    }
}
