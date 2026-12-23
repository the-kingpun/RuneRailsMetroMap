using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Flat UI on the surface of a model.</summary>
    internal static class WorldUi
    {
        public static RectTransform Canvas(string name, Transform parent, Vector2 size, float unitsPerMetre)
        {
            var canvas = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer }.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            // Draws letters at twice the size they need, so they stay sharp close up.
            canvas.gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localScale = Vector3.one / unitsPerMetre;
            return rect;
        }

        public static T Add<T>(string name, Transform parent) where T : Graphic
        {
            var graphic = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer }.AddComponent<T>();
            graphic.rectTransform.SetParent(parent, false);
            graphic.raycastTarget = false;
            return graphic;
        }

        public static Text Text(string name, Transform parent, int size, TextAnchor align)
        {
            Text text = Add<Text>(name, parent);
            text.font = GUIManager.Instance.AveriaSerifBold;
            text.fontSize = size;
            text.alignment = align;
            // Names come from players, so no markup.
            text.supportRichText = false;
            return text;
        }

        /// <summary>Shrinks the text until it fits its rectangle.</summary>
        public static void FitText(Text text, int smallest, int largest)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = smallest;
            text.resizeTextMaxSize = largest;
        }

        /// <summary>Position of the middle, measured from the middle of the parent.</summary>
        public static void Place(RectTransform rect, Vector2 center, Vector2 size)
        {
            rect.sizeDelta = size;
            rect.anchoredPosition = center;
        }

        /// <summary>Readable by day and by night, and too dark for the game to add a glow.</summary>
        private const float SteadyLight = 0.6f;

        /// <summary>
        /// Brightness for everything on signs and maps. UI is not lit by the world, so this follows the daylight by
        /// hand, as far as the self-illumination setting lets it.
        /// </summary>
        public static float Light()
        {
            Color c = RenderSettings.ambientLight;
            float world = Mathf.Clamp(Mathf.Max(c.r, c.g, c.b) * 1.6f, 0.35f, 1f);
            return Mathf.Lerp(world, SteadyLight, Settings.SelfIllumination.Value / 100f);
        }

        /// <summary>The name on signs and maps that are still being placed.</summary>
        public static string SampleName => Localization.instance.Localize("$rrmm_sample_station");

        public static Color Tint(Color color, float light) => new Color(color.r * light, color.g * light, color.b * light, color.a);
    }
}
