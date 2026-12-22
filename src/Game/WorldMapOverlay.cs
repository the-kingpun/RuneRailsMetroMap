using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Draws the rail map over the game's own map, on the big map and in the corner map.</summary>
    internal sealed class WorldMapOverlay : MonoBehaviour
    {
        private Minimap _minimap;
        private MapView _large, _small;

        public static void Attach(Minimap minimap)
        {
            if (Jotunn.Managers.GUIManager.IsHeadless()) return;
            var overlay = minimap.gameObject.AddComponent<WorldMapOverlay>();
            overlay._minimap = minimap;
            overlay._large = new MapView(minimap.m_mapImageLarge.transform, new MapStyle
            {
                LineWidth = 5f, Outline = 1.25f, MinorSize = 20f, MajorSize = 28f, TrainSize = 28f,
                FontSize = 16, LabelColor = Color.white, LabelOutline = true, Labels = true
            });
            overlay._small = new MapView(minimap.m_mapImageSmall.transform, new MapStyle
            {
                LineWidth = 3f, Outline = 1f, MinorSize = 12f, MajorSize = 16f, TrainSize = 18f
            });
        }

        // After Minimap.Update has moved the map.
        private void LateUpdate()
        {
            if (_large == null) return;
            if (_minimap.m_mapImageLarge.isActiveAndEnabled)
            {
                Vector2? pointer = null;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _minimap.m_mapImageLarge.rectTransform, ZInput.pointerPosition, null, out Vector2 local))
                    pointer = local;
                _large.Update(ProjectionOf(_minimap.m_mapImageLarge), pointer);
            }
            if (_minimap.m_mapImageSmall.isActiveAndEnabled) _small.Update(ProjectionOf(_minimap.m_mapImageSmall), null);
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
