using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Draws the rail map over the game's own map, on the big map and in the corner map.</summary>
    internal sealed class WorldMapOverlay : MonoBehaviour
    {
        private Minimap _minimap;
        private MapView _large, _small;
        private GameObject _button;
        private Text _buttonText;
        private Toggle _names;
        private CanvasGroup[] _markers;

        /// <summary>Whether the big map shows only rail lines, stations and trains. Not saved.</summary>
        public static bool RailOnly { get; private set; }

        public static void Attach(Minimap minimap)
        {
            if (GUIManager.IsHeadless()) return;
            var overlay = minimap.gameObject.AddComponent<WorldMapOverlay>();
            overlay._minimap = minimap;
            overlay._large = new MapView(minimap.m_mapImageLarge.transform, new MapStyle
            {
                LineWidth = 5f, LinePercent = Settings.MainMapLineSize, Outline = 1.25f, MinorSize = 20f, MajorSize = 28f, TrainSize = 28f, IconPercent = Settings.MainMapIconSize,
                FontSize = 16, FontPercent = Settings.MainMapNameSize, LabelColor = Color.white, LabelOutline = Color.black, Labels = true
            });
            overlay._small = new MapView(minimap.m_mapImageSmall.transform, new MapStyle
            {
                LineWidth = 3f, LinePercent = Settings.MainMapLineSize, Outline = 1f, MinorSize = 12f, MajorSize = 16f, TrainSize = 18f, IconPercent = Settings.MainMapIconSize
            });
            overlay.AddButton();
        }

        private void AddButton()
        {
            RailOnly = false;
            _button = GUIManager.Instance.CreateButton("", _minimap.m_largeRoot.transform, Vector2.zero, Vector2.zero,
                Vector2.zero, 200f, 44f);
            ((RectTransform)_button.transform).pivot = Vector2.zero;
            _button.name = "RuneRailsMetroMapButton";
            _buttonText = _button.GetComponentInChildren<Text>();
            var button = _button.GetComponent<Button>();
            // Otherwise the space bar would press it again.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                SetRailOnly(!RailOnly);
            });
            AddNamesToggle();
            _markers = System.Array.ConvertAll(new[] { _minimap.m_largeShipMarker },
                m => m.GetComponent<CanvasGroup>() ?? m.gameObject.AddComponent<CanvasGroup>());
            SetRailOnly(false);
        }

        /// <summary>The checkbox above the button. It is the same setting as in the settings file.</summary>
        private void AddNamesToggle()
        {
            const float size = 26f;
            _names = GUIManager.Instance.CreateToggle(_minimap.m_largeRoot.transform, size, size).GetComponent<Toggle>();
            _names.name = "RuneRailsMetroMapNames";
            _names.navigation = new Navigation { mode = Navigation.Mode.None };
            var rect = (RectTransform)_names.transform;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(size, size);
            var box = (RectTransform)rect.Find("Background");
            box.anchorMin = box.anchorMax = box.pivot = box.anchoredPosition = Vector2.zero;

            // Part of the checkbox, so a click on the words counts too.
            Transform old = rect.Find("Label");
            if (old != null) Destroy(old.gameObject);
            Text text = WorldUi.Text("Text", rect, 18, TextAnchor.MiddleLeft);
            text.raycastTarget = true;
            text.color = Color.white;
            text.text = Localization.instance.Localize("$rrmm_always_names");
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.gameObject.AddComponent<Outline>().effectColor = Color.black;
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = text.rectTransform.pivot = Vector2.zero;
            text.rectTransform.anchoredPosition = new Vector2(size + 8f, 0f);
            text.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(text.preferredWidth) + 4f, size);

            _names.SetIsOnWithoutNotify(Settings.AlwaysShowLabels.Value);
            _names.onValueChanged.AddListener(on =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                Settings.AlwaysShowLabels.Value = on;
            });
        }

        /// <summary>Keeps the button in the lower left corner of the map, also when that reaches off the screen.</summary>
        private void PlaceButton()
        {
            const float margin = 16f, buttonHeight = 44f, gap = 10f;
            var root = (RectTransform)_minimap.m_largeRoot.transform;
            _minimap.m_mapImageLarge.rectTransform.GetWorldCorners(_corners);
            Vector2 corner = Vector2.Max(root.InverseTransformPoint(_corners[0]), root.rect.min);
            _button.transform.localPosition = corner + Vector2.one * margin;
            _names.transform.localPosition = corner + new Vector2(margin, margin + buttonHeight + gap);
            if (_names.isOn != Settings.AlwaysShowLabels.Value) _names.SetIsOnWithoutNotify(Settings.AlwaysShowLabels.Value);
        }

        private readonly Vector3[] _corners = new Vector3[4];

        private void SetRailOnly(bool on)
        {
            RailOnly = on;
            _buttonText.text = Localization.instance.Localize(on ? "$rrmm_show_icons" : "$rrmm_hide_icons");
            foreach (CanvasGroup marker in _markers) marker.alpha = on ? 0f : 1f;
            _minimap.m_pinUpdateRequired = true;
        }

        // After Minimap.Update has moved the map.
        private void LateUpdate()
        {
            if (_large == null) return;
            bool enabled = Settings.Enabled.Value;
            if (_button.activeSelf != enabled)
            {
                _button.SetActive(enabled);
                _names.gameObject.SetActive(enabled);
            }
            if (!enabled && RailOnly) SetRailOnly(false);
            if (_minimap.m_mapImageLarge.isActiveAndEnabled)
            {
                _large.StayBelow(_minimap.m_largeMarker);
                PlaceButton();
                Vector2? pointer = null;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _minimap.m_mapImageLarge.rectTransform, ZInput.pointerPosition, null, out Vector2 local))
                    pointer = local;
                _large.Update(ProjectionOf(_minimap.m_mapImageLarge), pointer);
            }
            if (_minimap.m_mapImageSmall.isActiveAndEnabled)
            {
                _small.StayBelow(_minimap.m_smallMarker);
                _small.Update(ProjectionOf(_minimap.m_mapImageSmall), null);
            }
        }

        private Projection ProjectionOf(RawImage image)
        {
            Rect rect = image.rectTransform.rect, uv = image.uvRect;
            float world = _minimap.m_pixelSize * _minimap.m_textureSize;
            return new Projection
            {
                ScaleX = rect.width / (uv.width * world),
                ScaleY = rect.height / (uv.height * world),
                OffsetX = rect.xMin + (0.5f - uv.xMin) / uv.width * rect.width,
                OffsetY = rect.yMin + (0.5f - uv.yMin) / uv.height * rect.height
            };
        }

        private void OnDestroy()
        {
            _large?.Dispose();
            _small?.Dispose();
        }
    }
}
