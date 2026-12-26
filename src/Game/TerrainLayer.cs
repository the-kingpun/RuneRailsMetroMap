using System;
using System.Collections;
using System.Threading.Tasks;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RuneRailsMetroMap
{
    /// <summary>The discovered part of the world map, as the background of a Rail Map.</summary>
    internal sealed class TerrainLayer
    {
        private const int Pixels = 1024;
        private const float CheckInterval = 20f;

        private readonly RawImage _image;
        private readonly Vector2 _size;
        private Texture2D _texture;
        private Task<byte[]> _work;
        private Projection _painted;
        private int _explored = -1;
        private float _checked = float.MinValue;

        public TerrainLayer(Transform parent, Vector2 size)
        {
            _size = size;
            _image = WorldUi.Add<RawImage>("World", parent);
            WorldUi.Place(_image.rectTransform, Vector2.zero, size);
            _image.enabled = false;
        }

        public Transform Transform => _image.transform;

        public void Show(bool show) => _image.gameObject.SetActive(show);

        public void Dispose()
        {
            if (_texture != null) Object.Destroy(_texture);
        }

        public void Update(Projection projection, float light)
        {
            _image.color = new Color(light, light, light, 1f);
            if (_work != null)
            {
                if (!_work.IsCompleted) return;
                if (_work.Status == TaskStatus.RanToCompletion) Apply(_work.Result);
                else Plugin.Log.LogError("Could not draw the map background: " + _work.Exception);
                _work = null;
            }
            bool moved = !projection.Same(_painted);
            if (!moved && Time.time - _checked < CheckInterval) return;
            Minimap minimap = Minimap.instance;
            if (minimap == null || !minimap.m_hasGenerated || projection.ScaleX <= 0f) return;
            _checked = Time.time;
            Start(minimap, projection, moved);
        }

        private void Start(Minimap minimap, Projection projection, bool moved)
        {
            int cells = minimap.m_textureSize;
            // The world position of the lower left corner, in map cells.
            float x0 = (-_size.x / 2f - projection.OffsetX) / projection.ScaleX / minimap.m_pixelSize + cells / 2f;
            float y0 = (-_size.y / 2f - projection.OffsetY) / projection.ScaleY / minimap.m_pixelSize + cells / 2f;
            float across = _size.x / projection.ScaleX / minimap.m_pixelSize;
            int left = Mathf.Clamp(Mathf.FloorToInt(x0) - 2, 0, cells - 1), bottom = Mathf.Clamp(Mathf.FloorToInt(y0) - 2, 0, cells - 1);
            int width = Mathf.Clamp(Mathf.CeilToInt(x0 + across) + 2, left + 1, cells) - left;
            int height = Mathf.Clamp(Mathf.CeilToInt(y0 + across) + 2, bottom + 1, cells) - bottom;

            var data = new TerrainData { Width = width, Height = height, Explored = new bool[width * height] };
            BitArray own = minimap.m_explored, others = minimap.m_exploredOthers;
            int explored = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int cell = (bottom + y) * cells + left + x;
                if (!own[cell] && !others[cell]) continue;
                data.Explored[y * width + x] = true;
                explored++;
            }
            if (!moved && explored == _explored) return;
            _explored = explored;
            _painted = projection;

            // Textures can only be read on the main thread. The painting itself is the slow part.
            Color[] biome = minimap.m_mapTexture.GetPixels(left, bottom, width, height);
            Color[] ground = minimap.m_heightTexture.GetPixels(left, bottom, width, height);
            Color[] forest = minimap.m_forestMaskTexture.GetPixels(left, bottom, width, height);
            _work = Task.Run(() =>
            {
                data.Biome = new byte[biome.Length * 3];
                data.Ground = new float[biome.Length];
                data.Forest = new byte[biome.Length];
                for (int i = 0; i < biome.Length; i++)
                {
                    data.Biome[i * 3] = (byte)(biome[i].r * 255f);
                    data.Biome[i * 3 + 1] = (byte)(biome[i].g * 255f);
                    data.Biome[i * 3 + 2] = (byte)(biome[i].b * 255f);
                    data.Ground[i] = ground[i].r;
                    data.Forest[i] = (byte)(Math.Min(1f, forest[i].r) * 255f);
                }
                return TerrainImage.Paint(data, x0 - left, y0 - bottom, across / Pixels, Pixels, Pixels);
            });
        }

        private void Apply(byte[] image)
        {
            if (_texture == null)
            {
                _texture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                _image.texture = _texture;
            }
            _texture.SetPixels32(ToColors(image));
            _texture.Apply();
            _image.enabled = true;
        }

        private static Color32[] ToColors(byte[] image)
        {
            var colors = new Color32[image.Length / 4];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = new Color32(image[i * 4], image[i * 4 + 1], image[i * 4 + 2], image[i * 4 + 3]);
            return colors;
        }
    }
}
