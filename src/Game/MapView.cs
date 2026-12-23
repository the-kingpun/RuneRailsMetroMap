using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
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
        /// <summary>The setting that makes names larger or smaller, in percent.</summary>
        public ConfigEntry<int> FontPercent;
        /// <summary>Names stay inside this part. Null for no limit.</summary>
        public Rect? LabelArea;
        public Color LabelColor;
        /// <summary>The setting that makes lines thicker or thinner, in percent.</summary>
        public ConfigEntry<int> LinePercent;
        /// <summary>The setting that makes station icons larger or smaller, in percent.</summary>
        public ConfigEntry<int> IconPercent;
        /// <summary>Drawn around the letters, so names can be read on top of lines and terrain.</summary>
        public Color LabelOutline;
        /// <summary>False on the small corner map, where names would cover everything.</summary>
        public bool Labels;
        /// <summary>Longer names get smaller letters. 0 for no limit.</summary>
        public float MaxLabelWidth;
    }

    /// <summary>Lines, stations and trains inside one UI rectangle. Used by the world map and by the Rail Map piece.</summary>
    internal sealed class MapView
    {
        private sealed class LeaderView
        {
            public StationView Station;
            public Image Line;
            public Vector2 From, To;
        }

        private sealed class StationView
        {
            public MapStation Station;
            public RectTransform Icon;
            public Image Image;
            public Text Label;
            /// <summary>One dot for each line, at a station with several, and their width together with the gap.</summary>
            public readonly List<KeyValuePair<Image, Color>> Dots = new List<KeyValuePair<Image, Color>>();
            public float DotSpace;
            public Vector2 Position;
            /// <summary>Null when there is no room for the name among the others.</summary>
            public Vector2? LabelOffset;
        }

        private readonly RectTransform _root, _leaderRoot, _stationRoot, _trainRoot, _labelRoot;
        private readonly RailGraphic _lines;
        private readonly MapStyle _style;
        private readonly List<StationView> _stations = new List<StationView>();
        private readonly List<Image> _trains = new List<Image>();
        private readonly List<LeaderView> _leaders = new List<LeaderView>();
        private readonly RailMap _sample;
        private Vector2 _arrangedScale;
        private StationView _pointed;
        private Projection _projection;
        private Rect _rect;
        private int _revision = -1;
        private bool _dirty = true, _placed;
        private float _light = 1f;

        /// <param name="sample">Shows this map instead of the real one.</param>
        public MapView(Transform parent, MapStyle style, RailMap sample = null)
        {
            _sample = sample;
            _style = style;
            _root = Layer("RuneRailsMetroMap", parent);
            _lines = Layer("Lines", _root).gameObject.AddComponent<RailGraphic>();
            _lines.raycastTarget = false;
            _lines.Outline = style.Outline;
            _leaderRoot = Layer("NameLines", _root);
            _stationRoot = Layer("Stations", _root);
            _trainRoot = Layer("Trains", _root);
            _labelRoot = Layer("Labels", _root);
            Settings.Changed += MarkDirty;
        }

        public void Dispose()
        {
            Settings.Changed -= MarkDirty;
            if (_root) Object.Destroy(_root.gameObject);
        }

        /// <summary>Goes up when stations or names were made anew, so their sizes may have changed.</summary>
        public int Version { get; private set; }

        public float TrainSize => _style.TrainSize;

        public RailMap Map => _sample ?? MapNetwork.Map;

        /// <summary>Draws this directly above another layer.</summary>
        public void PlaceAfter(Transform other) => _root.SetSiblingIndex(other.GetSiblingIndex() + 1);

        /// <summary>
        /// Keeps the player's arrow above everything drawn here. It is part of the game's own map, and may lie in a
        /// group with other markers.
        /// </summary>
        public void StayBelow(RectTransform marker)
        {
            if (marker == null) return;
            if (marker.GetSiblingIndex() != marker.parent.childCount - 1 && marker.parent != _root.parent) marker.SetAsLastSibling();
            Transform group = marker;
            while (group != null && group.parent != _root.parent) group = group.parent;
            // Not on the same map image. Then the game draws it later anyway.
            if (group == null) return;
            if (group == marker)
            {
                if (group.GetSiblingIndex() < _root.GetSiblingIndex()) group.SetAsLastSibling();
            }
            else if (_root.GetSiblingIndex() > group.GetSiblingIndex()) _root.SetSiblingIndex(group.GetSiblingIndex());
        }

        /// <summary>The space each station needs, with its name beside it or below it.</summary>
        public List<FitItem> StationItems(bool below)
        {
            var items = new List<FitItem>();
            foreach (StationView s in _stations)
            {
                float half = s.Icon.sizeDelta.x / 2f, left = half, right = half + s.DotSpace, down = half, up = half;
                if (s.Label)
                {
                    float width = LabelWidth(s), line = LabelHeight(s);
                    if (below)
                    {
                        left = Mathf.Max(half, width / 2f);
                        right = Mathf.Max(right, width / 2f + s.DotSpace / 2f);
                        down = half * 1.2f + line;
                    }
                    else
                    {
                        right += half * 0.2f + width;
                        down = up = Mathf.Max(half, line / 2f);
                    }
                }
                items.Add(new FitItem(s.Station.Position, left, right, down, up));
            }
            return items;
        }

        // A little more than the letters, for the outline and rounding.
        private static float LabelWidth(StationView s) => s.Label.preferredWidth + s.Label.fontSize * 0.4f;
        private static float LabelHeight(StationView s) => s.Label.fontSize * 1.3f;

        private Box? Area => _style.LabelArea is Rect r ? new Box(r.xMin, r.yMin, r.xMax, r.yMax) : (Box?)null;

        private static LabelItem Item(StationView s) => new LabelItem
        {
            X = s.Position.x, Y = s.Position.y, Icon = s.Icon.sizeDelta.x / 2f, Extra = s.DotSpace, Major = s.Station.Major,
            Width = s.Label ? LabelWidth(s) : 0f, Height = s.Label ? LabelHeight(s) : 0f
        };

        /// <summary>From the station to the middle of the left end of its name.</summary>
        private static Vector2 OffsetOf(LabelItem i) => new Vector2(i.Label.X0 - i.X, i.Label.CenterY - i.Y);

        /// <summary>Finds a place for every name at the current scale.</summary>
        private void ArrangeLabels()
        {
            foreach (LeaderView l in _leaders) Object.Destroy(l.Line.gameObject);
            _leaders.Clear();
            if (!_style.Labels) return;
            foreach (StationView s in _stations) s.Position = _projection.Apply(s.Station.Position.X, s.Station.Position.Z);
            LabelItem[] items = _stations.Select(Item).ToArray();
            List<LabelLeader> leaders = LabelLayout.Arrange(items, Area);
            for (int i = 0; i < items.Length; i++)
                _stations[i].LabelOffset = items[i].Shown ? OffsetOf(items[i]) : (Vector2?)null;
            foreach (LabelLeader leader in leaders)
            {
                var line = WorldUi.Add<Image>("NameLine", _leaderRoot);
                line.color = _style.LabelColor * new Color(_light, _light, _light, 0.7f);
                StationView station = _stations[System.Array.IndexOf(items, leader.Item)];
                _leaders.Add(new LeaderView
                {
                    Station = station, Line = line,
                    From = new Vector2(leader.FromX, leader.FromY) - station.Position,
                    To = new Vector2(leader.ToX, leader.ToY) - station.Position
                });
            }
        }

        private void Place(LeaderView l)
        {
            Vector2 way = l.To - l.From;
            RectTransform rect = l.Line.rectTransform;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(way.magnitude, _style.LineWidth * 0.3f);
            rect.localPosition = l.Station.Position + l.From;
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
        }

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

            Prepare();
            bool rebuilt = !_placed;
            _placed = true;

            bool lightChanged = Mathf.Abs(light - _light) > 0.01f;
            if (lightChanged) _light = light;
            Color tint = new Color(_light, _light, _light, 1f);
            if (rebuilt || lightChanged)
            {
                _lines.color = tint;
                foreach (LeaderView l in _leaders) l.Line.color = _style.LabelColor * new Color(_light, _light, _light, 0.7f);
                foreach (StationView s in _stations)
                {
                    s.Image.color = tint;
                    foreach (var dot in s.Dots) dot.Key.color = dot.Value * tint;
                    if (!s.Label) continue;
                    s.Label.color = _style.LabelColor * tint;
                    s.Label.GetComponent<Outline>().effectColor = _style.LabelOutline * tint;
                }
            }

            Rect rect = _root.rect;
            if (rebuilt || !projection.Same(_projection) || rect != _rect)
            {
                _projection = projection;
                _rect = rect;
                _lines.Projection = projection;
                _lines.SetVerticesDirty();
                // Names keep their places while the map only moves.
                var scale = new Vector2(projection.ScaleX, projection.ScaleY);
                if (rebuilt || (scale - _arrangedScale).magnitude > _arrangedScale.magnitude * 1e-4f)
                {
                    _arrangedScale = scale;
                    ArrangeLabels();
                }
                foreach (StationView s in _stations) Place(s);
                foreach (LeaderView l in _leaders) Place(l);
            }

            UpdateTrains(rect, tint);
            return UpdateLabels(pointer);
        }

        /// <summary>Takes over a changed map. Called by <see cref="Update"/> too.</summary>
        public void Prepare()
        {
            if (!_dirty && _revision == MapNetwork.Revision) return;
            _dirty = _placed = false;
            _revision = MapNetwork.Revision;
            Version++;
            RailMap map = Map;
            _lines.Map = map;
            _lines.Width = _style.LineWidth * _style.LinePercent.Value / 100f;
            _lines.DefaultColor = Settings.DefaultColor;
            _lines.Colors = map.Presets.ConvertAll(p => Settings.ToColor(p.Color)).ToArray();
            CreateStations(map);
        }

        private void CreateStations(RailMap map)
        {
            foreach (StationView s in _stations)
            {
                Object.Destroy(s.Icon.gameObject);
                if (s.Label) Object.Destroy(s.Label.gameObject);
            }
            _stations.Clear();
            _pointed = null;
            foreach (MapStation station in map.Stations)
            {
                var view = new StationView { Station = station };
                float size = (station.Major ? _style.MajorSize : _style.MinorSize) * _style.IconPercent.Value / 100f;
                view.Image = CreateIcon("Station", _stationRoot, station.Major ? Icons.Major : Icons.Minor, size);
                view.Icon = view.Image.rectTransform;
                if (station.Lines.Length > 1) AddDots(view, size, map.Presets);
                if (_style.Labels && station.Name.Length > 0) view.Label = CreateLabel(station.Name, station.Major);
                _stations.Add(view);
            }
        }

        /// <summary>
        /// The colors of the lines that meet at a station, stacked beside its icon and together as tall as the icon.
        /// </summary>
        private static void AddDots(StationView view, float size, List<LinePreset> presets)
        {
            int[] lines = view.Station.Lines;
            float dot = size / lines.Length, gap = size * 0.06f;
            view.DotSpace = gap + dot;
            for (int i = 0; i < lines.Length; i++)
            {
                var place = new Vector3(size / 2f + gap + dot / 2f, size / 2f - (i + 0.5f) * dot);
                // A dark rim, like that of the station icon, keeps the dot apart from the map and the rail lines.
                foreach (bool rim in new[] { true, false })
                {
                    Image image = CreateIcon("Line", view.Icon, Icons.Dot, rim ? dot : dot * 0.76f);
                    image.rectTransform.localPosition = place;
                    view.Dots.Add(new KeyValuePair<Image, Color>(image, rim ? new Color(0.08f, 0.08f, 0.08f) : Settings.ToColor(presets[lines[i]].Color)));
                }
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
            float font = _style.FontSize * _style.FontPercent.Value / 100f;
            int size = Mathf.RoundToInt(major ? font * 1.2f : font);
            Text label = WorldUi.Text("Label", _labelRoot, size, TextAnchor.MiddleLeft);
            label.rectTransform.pivot = new Vector2(0f, 0.5f);
            label.rectTransform.sizeDelta = new Vector2(400f, font * 2f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.color = _style.LabelColor;
            label.text = text;
            if (_style.MaxLabelWidth > 0f && label.preferredWidth > _style.MaxLabelWidth)
                label.fontSize = Mathf.Max(8, Mathf.FloorToInt(size * _style.MaxLabelWidth / label.preferredWidth));
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = _style.LabelOutline;
            outline.effectDistance = new Vector2(1f, -1f) * (font / 16f);
            return label;
        }

        private void Place(StationView s)
        {
            s.Position = _projection.Apply(s.Station.Position.X, s.Station.Position.Z);
            bool inside = _rect.Contains(s.Position);
            s.Icon.gameObject.SetActive(inside);
            s.Icon.localPosition = s.Position;
            if (s.Label) s.Label.rectTransform.localPosition = s.Position + (s.LabelOffset ?? Vector2.zero);
        }

        private void UpdateTrains(Rect rect, Color tint)
        {
            if (_sample != null) return;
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
            bool always = Settings.AlwaysShowLabels.Value;
            if (hovered != _pointed)
            {
                if (_pointed != null) Place(_pointed);
                _pointed = hovered;
            }
            // A name without a place of its own shows up over the others while its station is pointed at.
            if (hovered != null && hovered.Label && !(always && hovered.LabelOffset.HasValue))
            {
                LabelItem alone = Item(hovered);
                LabelLayout.Arrange(new[] { alone }, Area);
                hovered.Label.rectTransform.localPosition = hovered.Position +
                    (alone.Shown ? OffsetOf(alone) : new Vector2(alone.Icon * 1.2f + alone.Extra, 0f));
                hovered.Label.transform.SetAsLastSibling();
            }
            foreach (StationView s in _stations)
            {
                if (!s.Label) continue;
                bool show = s.Icon.gameObject.activeSelf && (always && s.LabelOffset.HasValue || s == hovered);
                if (s.Label.gameObject.activeSelf != show) s.Label.gameObject.SetActive(show);
            }
            foreach (LeaderView l in _leaders)
            {
                bool show = always && l.Station.Icon.gameObject.activeSelf;
                if (l.Line.gameObject.activeSelf != show) l.Line.gameObject.SetActive(show);
            }
            return hovered?.Station;
        }
    }
}
