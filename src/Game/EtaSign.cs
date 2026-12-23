using System.Collections.Generic;
using System.Linq;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// The Rail ETA Sign: every station on the line of the nearest station marker, by direction, with the travel time.
    /// The times come with the map, so they are as old as the last use of a Rail Map.
    /// </summary>
    public sealed class EtaSign : Board
    {
        private const float HeaderHeight = 62f, BarHeight = 8f, Gap = 10f, LogoGap = 8f, ColumnGap = 36f;
        private const float ArrowSize = 58f, RowHeight = 33f, PageHeight = 24f;
        private const int NameSize = 27, SmallestName = 16;
        private const float SecondsPerPage = 6f;
        private static readonly int DarkKey = "rrmm_eta_dark".GetStableHashCode();
        /// <summary>Name of the chosen line. Empty for the line of the closest track.</summary>
        private static readonly int LineKey = "rrmm_eta_line".GetStableHashCode();

        private sealed class Row { public Text Name, Dots, Time; }

        private sealed class Column
        {
            public Image Disc, Arrow;
            public Row[] Rows;
        }

        private struct Entry { public string Name, Time; }

        /// <summary>One direction. The angle is that of the arrow, 0 for right and 90 for ahead.</summary>
        private sealed class Way
        {
            public float Angle;
            public List<Entry> Entries;
        }

        private Image _background, _bar;
        private Text _name, _time, _message, _page;
        private LogoImage _logo;
        private readonly Column[] _columns = new Column[2];
        private float _dotWidth;
        private int _rows;
        private Color _color = Color.gray;
        private List<int> _lines = new List<int>();
        private int _line = -1;
        private string _shown;

        /// <summary>
        /// Larger signs have larger letters and also more rows. The smallest one needs small letters, or the header
        /// would fill it.
        /// </summary>
        protected override float UnitsPerMetre => Width < 3f ? 560f : 1000f * Mathf.Pow(Width / 4f, 0.35f) / Width;

        private bool Dark => Saved(DarkKey);

        protected override void Create()
        {
            _background = WorldUi.Add<Image>("Background", Canvas);
            WorldUi.Place(_background.rectTransform, Vector2.zero, Size);
            Vector2 safe = SafeSize;
            _name = HeaderText("Station", TextAnchor.MiddleLeft, 50, HeaderHeight);
            _time = HeaderText("Time", TextAnchor.MiddleRight, 40, HeaderHeight);
            _logo = HeaderLogo(HeaderHeight - LogoGap);
            _bar = WorldUi.Add<Image>("Line", Canvas);
            WorldUi.Place(_bar.rectTransform, new Vector2(0f, safe.y / 2f - HeaderHeight - BarHeight / 2f), new Vector2(safe.x, BarHeight));

            _message = WorldUi.Text("Message", Canvas, 28, TextAnchor.MiddleCenter);
            WorldUi.Place(_message.rectTransform, new Vector2(0f, -(HeaderHeight + BarHeight) / 2f), new Vector2(safe.x, safe.y - HeaderHeight - BarHeight));
            _page = WorldUi.Text("Page", Canvas, 18, TextAnchor.MiddleRight);
            WorldUi.Place(_page.rectTransform, new Vector2(0f, -safe.y / 2f + PageHeight / 2f), new Vector2(safe.x, PageHeight));

            _rows = Mathf.Max(1, Mathf.FloorToInt((safe.y - HeaderHeight - BarHeight - Gap - PageHeight) / RowHeight));
            for (int c = 0; c < _columns.Length; c++)
            {
                var column = _columns[c] = new Column { Rows = new Row[_rows], Disc = Symbol("Disc", Icons.Dot, ArrowSize), Arrow = Symbol("Arrow", Icons.Arrow, ArrowSize * 0.66f) };
                for (int r = 0; r < _rows; r++)
                    column.Rows[r] = new Row
                    {
                        Name = RowText("Name", TextAnchor.MiddleLeft), Dots = RowText("Dots", TextAnchor.MiddleRight),
                        Time = RowText("Time", TextAnchor.MiddleRight)
                    };
            }
            Text dots = _columns[0].Rows[0].Dots;
            dots.text = new string('.', 20);
            _dotWidth = Mathf.Max(1f, dots.preferredWidth / 20f);
        }

        private Image Symbol(string name, Sprite sprite, float size)
        {
            Image image = WorldUi.Add<Image>(name, Canvas);
            image.sprite = sprite;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            return image;
        }

        private Text RowText(string name, TextAnchor align)
        {
            Text text = WorldUi.Text(name, Canvas, NameSize, align);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        protected override void Look()
        {
            string station = Ghost ? WorldUi.SampleName : Station != null ? Station.GetText() : "";
            if (_name.text != station) _name.text = station;

            string message = "";
            var ways = new List<Way>();
            if (Ghost)
            {
                _color = Settings.ToColor(MapNetwork.Presets[0].Color);
                ways.Add(SampleWay(180f, 45f, 130f, 210f));
                ways.Add(SampleWay(0f, 70f, 160f));
            }
            else if (Station == null)
            {
                message = "$rrmm_plaque_empty";
                _lines.Clear();
                _color = Settings.DefaultColor;
            }
            else
            {
                RailMap map = MapNetwork.Map;
                MapStation here = StationOnMap();
                _lines = here != null ? here.Lines.Union(here.Departures.Select(d => d.Preset)).ToList() : new List<int>();
                _line = ChooseLine(map);
                _color = _lines.Count == 0 ? LineColor() : _line < 0 ? Settings.DefaultColor : Settings.ToColor(map.Presets[_line].Color);
                if (_lines.Count > 0) ways = Ways(map, here.Departures.FindAll(d => d.Preset == _line));
                if (ways.Count == 0) message = here == null ? "$rrmm_eta_unknown" : "$rrmm_eta_none";
            }
            Fill(ways, message);
        }

        private Way SampleWay(float angle, params float[] seconds) => new Way
        {
            Angle = angle,
            Entries = seconds.Select((s, i) => new Entry
            {
                Name = Localization.instance.Localize("$rrmm_sample_stop") + " " + (angle > 90f ? i + 1 : i + 4), Time = TravelTime.Format(s)
            }).ToList()
        };

        private int ChooseLine(RailMap map)
        {
            if (_lines.Count == 0) return -1;
            string wanted = View.GetZDO().GetString(LineKey);
            int line = wanted.Length > 0 ? map.Presets.FindIndex(p => p.Name == wanted) : -1;
            if (!_lines.Contains(line)) line = LineOfTrack(_lines);
            return _lines.Contains(line) ? line : _lines[0];
        }

        private List<Way> Ways(RailMap map, List<Departure> departures)
        {
            string unnamed = Localization.instance.Localize("$rrmm_station_unnamed");
            var ways = new List<Way>();
            foreach (Departure d in departures)
            {
                Vector3 local = transform.InverseTransformDirection(new Vector3(d.Heading.X, 0f, d.Heading.Z));
                ways.Add(new Way
                {
                    // To the reader, further away is up. Steps of 45 degrees look tidier than the exact angle.
                    Angle = Mathf.Repeat(Mathf.Round(Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg / 45f) * 45f, 360f),
                    Entries = d.Stops.ConvertAll(s => new Entry
                    {
                        Name = map.Stations[s.Station].Name.Length > 0 ? map.Stations[s.Station].Name : unnamed,
                        Time = TravelTime.Format(s.Seconds)
                    })
                });
            }
            // The arrow that points left goes on the left. Ahead goes before back.
            return ways.OrderBy(w => Mathf.Round(Mathf.Cos(w.Angle * Mathf.Deg2Rad) * 10f)).ThenBy(w => w.Angle).ToList();
        }

        private void Fill(List<Way> ways, string message)
        {
            int pages = Mathf.Max(1, ways.Count == 0 ? 1 : ways.Max(w => (w.Entries.Count + _rows - 1) / _rows));
            int page = (int)(Time.time / SecondsPerPage) % pages;
            // Only touch the texts when something is different: laying them out is slow.
            string state = message + "|" + page + "/" + pages + string.Concat(ways.Select(w =>
                "|" + w.Angle + string.Concat(w.Entries.Select(e => "\n" + e.Name + "\t" + e.Time))));
            if (state == _shown) return;
            _shown = state;

            _message.text = Localization.instance.Localize(message);
            _page.text = pages > 1 ? page + 1 + " / " + pages : "";
            Vector2 safe = SafeSize;
            float width = ways.Count > 1 ? (safe.x - ColumnGap) / 2f : safe.x;
            float top = safe.y / 2f - HeaderHeight - BarHeight - Gap;
            for (int c = 0; c < _columns.Length; c++)
            {
                Column column = _columns[c];
                Way way = c < ways.Count ? ways[c] : null;
                column.Disc.gameObject.SetActive(way != null);
                column.Arrow.gameObject.SetActive(way != null);
                float left = -safe.x / 2f + c * (width + ColumnGap);
                if (way != null)
                {
                    column.Disc.rectTransform.anchoredPosition = column.Arrow.rectTransform.anchoredPosition =
                        new Vector2(left + ArrowSize / 2f, top - ArrowSize / 2f);
                    column.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, way.Angle);
                }
                // A column that is through starts over while the longer one turns its pages.
                int own = way == null ? 1 : Mathf.Max(1, (way.Entries.Count + _rows - 1) / _rows);
                for (int r = 0; r < _rows; r++)
                {
                    int index = page % own * _rows + r;
                    bool used = way != null && index < way.Entries.Count;
                    Set(column.Rows[r], used ? way.Entries[index] : default, used,
                        left + ArrowSize + 14f, width - ArrowSize - 14f, top - (r + 0.5f) * RowHeight);
                }
            }
        }

        private void Set(Row row, Entry entry, bool used, float left, float width, float y)
        {
            row.Name.gameObject.SetActive(used);
            row.Dots.gameObject.SetActive(used);
            row.Time.gameObject.SetActive(used);
            if (!used) return;
            row.Time.text = entry.Time;
            float time = row.Time.preferredWidth, room = width - time - _dotWidth * 5f;
            row.Name.fontSize = NameSize;
            row.Name.text = entry.Name;
            float name = row.Name.preferredWidth;
            if (name > room)
            {
                row.Name.fontSize = Mathf.Max(SmallestName, Mathf.FloorToInt(NameSize * room / name));
                name = row.Name.preferredWidth;
                // Still too long: cut it off.
                for (int length = entry.Name.Length - 1; name > room && length > 0; length--)
                {
                    row.Name.text = entry.Name.Substring(0, length).TrimEnd() + "\u2026";
                    name = row.Name.preferredWidth;
                }
            }
            float space = width - time - name - _dotWidth * 2f;
            row.Dots.text = new string('.', Mathf.Max(3, Mathf.FloorToInt(space / _dotWidth)));
            WorldUi.Place(row.Name.rectTransform, new Vector2(left + name / 2f, y), new Vector2(name + 1f, RowHeight));
            WorldUi.Place(row.Dots.rectTransform, new Vector2(left + width - time - _dotWidth - space / 2f, y), new Vector2(space, RowHeight));
            WorldUi.Place(row.Time.rectTransform, new Vector2(left + width - time / 2f, y), new Vector2(time + 1f, RowHeight));
        }

        protected override void Draw(Transform eye, float light)
        {
            Color ink = WorldUi.Tint(Dark ? Color.white : Color.black, light);
            _background.color = WorldUi.Tint(Dark ? new Color(0.04f, 0.04f, 0.04f) : Color.white, light);
            if (_logo.Refresh(Dark)) PlaceHeader(_logo, _name, HeaderHeight);
            _logo.Draw(light);
            _name.color = _time.color = _message.color = _page.color = ink;
            _bar.color = WorldUi.Tint(_color, light);
            // Black on light lines such as yellow.
            Color arrow = _color.grayscale > 0.6f ? Color.black : Color.white;
            foreach (Column column in _columns)
            {
                column.Disc.color = _bar.color;
                column.Arrow.color = WorldUi.Tint(arrow, light);
                foreach (Row row in column.Rows) row.Name.color = row.Dots.color = row.Time.color = ink;
            }
            ShowTime(_time);
        }

        public override string GetHoverName() => "$rrmm_piece_eta";

        public override string GetHoverText()
        {
            if (Ghost || !View.IsValid()) return "";
            string line = "";
            if (_lines.Count > 1 && _line >= 0 && _line < MapNetwork.Map.Presets.Count)
            {
                LinePreset preset = MapNetwork.Map.Presets[_line];
                line = ": <color=#" + preset.Color.ToString("X6") + ">" + preset.Name + "</color>\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_line_next";
            }
            return Localization.instance.Localize("$rrmm_piece_eta" + line +
                                                  "\n[<color=yellow><b>Alt + $KEY_Use</b></color>] $rrmm_plaque_colors");
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid()) return false;
            if (TrackMarker.IsAlt(alt)) return Toggle(DarkKey);
            List<LinePreset> presets = MapNetwork.Map.Presets;
            List<int> named = _lines.FindAll(l => l >= 0 && l < presets.Count);
            if (named.Count < 2 || !PrivateArea.CheckAccess(transform.position, 0f, true, false)) return false;
            View.ClaimOwnership();
            View.GetZDO().Set(LineKey, presets[named[(named.IndexOf(_line) + 1) % named.Count]].Name);
            Look();
            return true;
        }
    }
}
