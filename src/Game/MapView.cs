using System.Collections.Generic;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    internal struct MapStyle
    {
        public float LineWidth, Outline, MinorSize, MajorSize, TrainSize;
        public int FontSize;
        public Color LabelColor;
        public bool LabelOutline;
        /// <summary>False on the small corner map, where names would cover everything.</summary>
        public bool Labels;
    }

    /// <summary>Lines, stations and trains inside one UI rectangle. Used by the world map and by the Rail Map piece.</summary>
    internal sealed class MapView
    {
        private sealed class StationView
        {
            public MapStation Station;
            public RectTransform Icon;
            public Image Image;
            public Text Label;
            public Vector2 Position;
        }

        private readonly RectTransform _root, _stationRoot, _trainRoot, _labelRoot;
        private readonly RailGraphic _lines;
        private readonly MapStyle _style;
        private readonly List<StationView> _stations = new List<StationView>();
        private readonly List<Image> _trains = new List<Image>();
        private Projection _projection;
        private Rect _rect;
        private int _revision = -1;
        private bool _dirty = true;
        private float _light = 1f;

        public MapView(Transform parent, MapStyle style)
        {
            _style = style;
            _root = Layer("RuneRailsMetroMap", parent);
            _lines = Layer("Lines", _root).gameObject.AddComponent<RailGraphic>();
            _lines.raycastTarget = false;
            _lines.Width = style.LineWidth;
            _lines.Outline = style.Outline;
            _stationRoot = Layer("Stations", _root);
            _trainRoot = Layer("Trains", _root);
            _labelRoot = Layer("Labels", _root);
            Settings.Changed += MarkDirty;
        }

        public void Dispose() => Settings.Changed -= MarkDirty;

        public Rect Rect => _root.rect;

        private void MarkDirty() => _dirty = true;

        private static RectTransform Layer(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            // Same pivot as the parent, so both measure positions from the same point.
            rect.pivot = ((RectTransform)parent).pivot;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        /// <summary>Redraws what has changed. Returns the station under the pointer, if any.</summary>
        public MapStation Update(Projection projection, Vector2? pointer, float light = 1f)
        {
            bool visible = Settings.Enabled.Value;
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
            if (!visible) return null;

            bool rebuilt = _dirty || _revision != MapNetwork.Revision;
            if (rebuilt)
            {
                _dirty = false;
                _revision = MapNetwork.Revision;
                RailMap map = MapNetwork.Map;
                _lines.Map = map;
                _lines.DefaultColor = Settings.DefaultColor;
                _lines.Colors = map.Presets.ConvertAll(p => Settings.ToColor(p.Color)).ToArray();
                CreateStations(map);
            }

            bool lightChanged = Mathf.Abs(light - _light) > 0.01f;
            if (lightChanged) _light = light;
            Color tint = new Color(_light, _light, _light, 1f);
            if (rebuilt || lightChanged)
            {
                _lines.color = tint;
                foreach (StationView s in _stations) s.Image.color = tint;
            }

            Rect rect = _root.rect;
            if (rebuilt || !projection.Same(_projection) || rect != _rect)
            {
                _projection = projection;
                _rect = rect;
                _lines.Projection = projection;
                _lines.SetVerticesDirty();
                foreach (StationView s in _stations) Place(s);
            }

            UpdateTrains(rect, tint);
            return UpdateLabels(pointer);
        }

        private void CreateStations(RailMap map)
        {
            foreach (StationView s in _stations)
            {
                Object.Destroy(s.Icon.gameObject);
                if (s.Label) Object.Destroy(s.Label.gameObject);
            }
            _stations.Clear();
            foreach (MapStation station in map.Stations)
            {
                var view = new StationView { Station = station };
                float size = station.Major ? _style.MajorSize : _style.MinorSize;
                view.Image = CreateIcon("Station", _stationRoot, station.Major ? Icons.Major : Icons.Minor, size);
                view.Icon = view.Image.rectTransform;
                if (_style.Labels && station.Name.Length > 0) view.Label = CreateLabel(station.Name, station.Major);
                _stations.Add(view);
            }
        }

        private static Image CreateIcon(string name, Transform parent, Sprite sprite, float size)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.gameObject.layer = parent.gameObject.layer;
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateLabel(string text, bool major)
        {
            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
            label.gameObject.layer = _labelRoot.gameObject.layer;
            label.rectTransform.SetParent(_labelRoot, false);
            label.rectTransform.pivot = new Vector2(0f, 0.5f);
            label.rectTransform.sizeDelta = new Vector2(400f, _style.FontSize * 2f);
            label.font = GUIManager.Instance.AveriaSerifBold;
            label.fontSize = major ? Mathf.RoundToInt(_style.FontSize * 1.2f) : _style.FontSize;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            // Names come from players, so no markup.
            label.supportRichText = false;
            label.raycastTarget = false;
            label.color = _style.LabelColor;
            label.text = text;
            if (_style.LabelOutline) label.gameObject.AddComponent<Outline>().effectColor = Color.black;
            return label;
        }

        private void Place(StationView s)
        {
            s.Position = _projection.Apply(s.Station.Position.X, s.Station.Position.Z);
            bool inside = _rect.Contains(s.Position);
            s.Icon.gameObject.SetActive(inside);
            s.Icon.localPosition = s.Position;
            if (s.Label) s.Label.rectTransform.localPosition = s.Position + new Vector2(s.Icon.sizeDelta.x * 0.6f, 0f);
        }

        private void UpdateTrains(Rect rect, Color tint)
        {
            List<TrainPosition> trains = MapNetwork.Trains;
            Sprite sprite = Icons.Train;
            while (_trains.Count < trains.Count) _trains.Add(CreateIcon("Train", _trainRoot, sprite, _style.TrainSize));
            for (int i = 0; i < _trains.Count; i++)
            {
                Vector2 p = i < trains.Count ? _projection.Apply(trains[i].Shown.x, trains[i].Shown.z) : Vector2.zero;
                bool show = i < trains.Count && rect.Contains(p);
                Image image = _trains[i];
                if (image.gameObject.activeSelf != show) image.gameObject.SetActive(show);
                if (!show) continue;
                image.sprite = sprite;
                image.color = tint;
                image.rectTransform.localPosition = p;
            }
        }

        private MapStation UpdateLabels(Vector2? pointer)
        {
            StationView hovered = null;
            if (pointer.HasValue)
            {
                float best = float.MaxValue;
                foreach (StationView s in _stations)
                {
                    if (!s.Icon.gameObject.activeSelf) continue;
                    float d = (s.Position - pointer.Value).magnitude;
                    if (d > s.Icon.sizeDelta.x * 0.75f || d >= best) continue;
                    best = d;
                    hovered = s;
                }
            }
            foreach (StationView s in _stations)
            {
                if (!s.Label) continue;
                bool show = s.Icon.gameObject.activeSelf && (Settings.AlwaysShowLabels.Value || s == hovered);
                if (s.Label.gameObject.activeSelf != show) s.Label.gameObject.SetActive(show);
            }
            return hovered?.Station;
        }
    }
}
