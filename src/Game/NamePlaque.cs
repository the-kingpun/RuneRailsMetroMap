using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>A wide sign with the line color and the name of the nearest station.</summary>
    public sealed class NamePlaque : Board
    {
        private static readonly int DarkKey = "rrmm_plaque_dark".GetStableHashCode();

        private Image _background, _stroke, _dot;
        private Text _name;
        private Color _color = Color.gray;

        protected override float UnitsPerMetre => 250f;

        private bool Dark => Saved(DarkKey);

        protected override void Create()
        {
            _background = WorldUi.Add<Image>("Background", Canvas);
            WorldUi.Place(_background.rectTransform, Vector2.zero, Size);
            Vector2 safe = SafeSize;
            float dot = safe.y * 0.86f, gap = dot * 0.3f, left = -safe.x / 2f;
            var dotCenter = new Vector2(left + dot / 2f, 0f);
            _stroke = Circle("Stroke", dotCenter, dot);
            _dot = Circle("Dot", dotCenter, dot * 0.82f);
            _name = WorldUi.Text("Name", Canvas, 110, TextAnchor.MiddleLeft);
            WorldUi.FitText(_name, 20, 110);
            float width = safe.x - dot - gap;
            WorldUi.Place(_name.rectTransform, new Vector2(left + dot + gap + width / 2f, 0f), new Vector2(width, safe.y));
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
            bool shown = Station != null || Ghost;
            _color = Ghost ? Settings.ToColor(MapNetwork.Presets[0].Color) : LineColor();
            string station = Ghost ? WorldUi.SampleName : Station != null ? Station.GetText() : "";
            if (_name.text != station) _name.text = station;
            _dot.gameObject.SetActive(shown);
            _stroke.gameObject.SetActive(shown);
        }

        protected override void Draw(Transform eye, float light)
        {
            Color ink = Dark ? Color.white : Color.black, paper = Dark ? new Color(0.04f, 0.04f, 0.04f) : Color.white;
            _background.color = WorldUi.Tint(paper, light);
            _name.color = _stroke.color = WorldUi.Tint(ink, light);
            _dot.color = WorldUi.Tint(_color, light);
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
