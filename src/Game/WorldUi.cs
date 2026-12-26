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
            canvas.gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = FarView.Sharpest;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localScale = Vector3.one / unitsPerMetre;
            canvas.gameObject.AddComponent<FarView>().UnitsPerMetre = unitsPerMetre;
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

        /// <summary>
        /// The width of a text on one line, in canvas units. It is the same from every distance, while the preferred width
        /// of the text changes a little with the size of the letters in <see cref="FarView"/>.
        /// </summary>
        public static float Width(Text text)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(Vector2.zero);
            settings.scaleFactor = Mathf.Max(FarView.Sharpest, text.pixelsPerUnit);
            return text.cachedTextGeneratorForLayout.GetPreferredWidth(text.text, settings) / settings.scaleFactor;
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

    /// <summary>
    /// Keeps a canvas in the world from flickering when it is seen from far away or from the side. Letters have no smaller
    /// versions like other textures do, so they sparkle where they cover only a few pixels. This draws them at about the
    /// size they have on screen, and lines with edges that are about a pixel soft. It also moves the canvas a little away
    /// from the model behind it.
    /// </summary>
    internal sealed class FarView : MonoBehaviour
    {
        /// <summary>Font pixels per canvas unit. The most is twice what is needed, so letters stay sharp close up.</summary>
        public const float Sharpest = 2f;
        private const float Coarsest = 0.25f, Step = 1.4142135f, Slack = 1.1f;
        /// <summary>Font pixels that may fall on one screen pixel before letters begin to sparkle.</summary>
        private const float Finest = 2f;
        /// <summary>Seen from the side, letters are only narrower, not lower. They do not get coarser than this.</summary>
        private const float LeastSqueeze = 0.25f;
        private const float LookInterval = 0.2f;
        /// <summary>Extra gap in metres for every metre of distance beyond the first few.</summary>
        private const float GapPerMetre = 0.001f, GapFrom = 10f, LargestGap = 0.05f;

        public float UnitsPerMetre;

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private Vector3 _place;
        private float _next;

        private void Start()
        {
            _canvas = GetComponent<Canvas>();
            _scaler = GetComponent<CanvasScaler>();
            _place = transform.localPosition;
            Soften(_scaler.dynamicPixelsPerUnit);
        }

        private void LateUpdate()
        {
            if (Time.time < _next) return;
            Camera camera = Utils.GetMainCamera();
            if (camera == null) return;
            _next = Time.time + LookInterval;
            Vector3 way = transform.position - camera.transform.position;
            float distance = Mathf.Max(0.1f, way.magnitude);

            // The front of a canvas is its -Z side.
            float gap = Mathf.Clamp((distance - GapFrom) * GapPerMetre, 0f, LargestGap);
            transform.localPosition = _place + transform.localRotation * Vector3.back * gap;

            float pixelsPerMetre = camera.pixelHeight / (2f * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f));
            float squeeze = Mathf.Max(LeastSqueeze, Mathf.Abs(Vector3.Dot(way / distance, transform.forward)));
            float now = _scaler.dynamicPixelsPerUnit, then = Sharpness(now, pixelsPerMetre / UnitsPerMetre * squeeze * Finest);
            if (then == now) return;
            _scaler.dynamicPixelsPerUnit = then;
            _canvas.scaleFactor = then;
            foreach (Text text in GetComponentsInChildren<Text>()) text.SetAllDirty();
            Soften(then);
        }

        private void Soften(float sharpness)
        {
            foreach (RailGraphic lines in GetComponentsInChildren<RailGraphic>(true)) lines.Soften(Finest / sharpness);
        }

        /// <summary>Goes in steps, and back at another point than forth, so that it does not switch all the time.</summary>
        private static float Sharpness(float now, float most)
        {
            while (now < Sharpest * 0.99f && now * Step * Slack <= most) now *= Step;
            while (now > Coarsest * 1.01f && now > most * Slack) now /= Step;
            return now;
        }
    }
}
