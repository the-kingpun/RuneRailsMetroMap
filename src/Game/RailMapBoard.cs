using System;
using System.Collections.Generic;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>The Rail Map piece: a board that shows the whole network and rebuilds it on Use.</summary>
    public sealed class RailMapBoard : Board
    {
        private const float PointDistance = 15f;
        private const float HeaderHeight = 62f, HeaderGap = 14f;
        private const float HereWidth = 42f, HereHeight = 56f;
        /// <summary>Networks smaller than this many metres are not blown up to fill the board.</summary>
        private const float SmallestSpan = 60f;
        private static readonly int WorldKey = "rrmm_map_world".GetStableHashCode();

        private Image _background, _here;
        private TerrainLayer _terrain;
        private MapView _map;
        private Text _name, _time;
        private LogoImage _logo;
        private Projection _projection;
        private Rect _area;
        private int _fitted = -1;
        private bool _world;
        private MapStation _hovered;
        private float _chosen;

        /// <summary>Larger boards show more detail and also larger names.</summary>
        protected override float UnitsPerMetre => 1000f * Mathf.Pow(Width / 4f, 0.35f) / Width;

        protected override void Create()
        {
            _background = WorldUi.Add<Image>("Background", Canvas);
            WorldUi.Place(_background.rectTransform, Vector2.zero, Size);
            _terrain = new TerrainLayer(Canvas, Size);

            Vector2 safe = SafeSize;
            _name = OutlinedText("Station", TextAnchor.MiddleLeft, 50);
            _time = OutlinedText("Time", TextAnchor.MiddleRight, 40);
            _logo = HeaderLogo(HeaderHeight);
            float down = HeaderHeight + HeaderGap;
            _area = new Rect(-safe.x / 2f, -safe.y / 2f, safe.x, safe.y - down);

            _here = WorldUi.Add<Image>("Here", Canvas);
            _here.sprite = Icons.Here;
            _here.rectTransform.sizeDelta = new Vector2(HereWidth, HereHeight);
            // The tip points at the spot.
            _here.rectTransform.pivot = new Vector2(0.5f, 0f);
            SetWorld(Saved(WorldKey));
        }

        private Text OutlinedText(string name, TextAnchor align, int size)
        {
            Text text = HeaderText(name, align, size, HeaderHeight);
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        private void SetWorld(bool world)
        {
            _world = world;
            _map?.Dispose();
            _map = new MapView(Canvas, new MapStyle
            {
                LineWidth = 14f, LinePercent = Settings.BoardLineSize, Outline = world ? 2.5f : 0f, MinorSize = 32f, MajorSize = 46f, TrainSize = 50f,
                IconPercent = Settings.BoardIconSize, FontSize = 28, FontPercent = Settings.BoardNameSize, LabelArea = _area, MaxLabelWidth = _area.width * 0.5f, Labels = true,
                LabelColor = world ? Color.white : Color.black, LabelOutline = world ? Color.black : Color.white
            }, Ghost ? RailMap.Sample(WorldUi.SampleName) : null);
            _map.PlaceAfter(_terrain.Transform);
            foreach (Text text in new[] { _name, _time }) text.GetComponent<Outline>().enabled = world;
            _terrain.Show(world);
            _fitted = -1;
        }

        private void OnDestroy()
        {
            _map?.Dispose();
            _terrain?.Dispose();
        }

        protected override void Look()
        {
            string station = Ghost ? WorldUi.SampleName : Station != null ? Station.GetText() : "";
            if (_name.text != station) _name.text = station;
        }

        protected override void Draw(Transform eye, float light)
        {
            bool world = Saved(WorldKey);
            if (world != _world) SetWorld(world);

            _map.Prepare();
            if (_fitted != _map.Version)
            {
                _fitted = _map.Version;
                _projection = Fit();
            }
            if (_world) _terrain.Update(_projection, light);
            _background.color = new Color(light, light, light, 1f);
            _hovered = _map.Update(_projection, Pointer(eye), light);

            if (!Ghost && _hovered != null && ZInput.GetButtonDown("Attack") && Player.m_localPlayer != null && Player.m_localPlayer.TakeInput() && PointedAt() == this)
                Choose();

            Color ink = _world ? WorldUi.Tint(Color.white, light) : Color.black;
            _name.color = _time.color = ink;
            if (_logo.Refresh(_world)) PlaceHeader(_logo, _name, HeaderHeight);
            _logo.Draw(light);
            ShowTime(_time);
            DrawHere(light);
        }

        private void DrawHere(float light)
        {
            Player player = Player.m_localPlayer;
            bool show = player != null && Settings.Enabled.Value && !Ghost;
            if (_here.gameObject.activeSelf != show) _here.gameObject.SetActive(show);
            if (!show) return;
            Vector3 world = player.transform.position;
            Vector2 p = _projection.Apply(world.x, world.z);
            // The fit has room for someone at the board. Further away, stop at the edge.
            p.x = Mathf.Clamp(p.x, _area.xMin + HereWidth / 2f, _area.xMax - HereWidth / 2f);
            p.y = Mathf.Clamp(p.y, _area.yMin, _area.yMax - HereHeight);
            _here.rectTransform.localPosition = p;
            _here.color = new Color(light, light, light, 1f);
        }

        /// <summary>Where the crosshair meets the board, in canvas units.</summary>
        private Vector2? Pointer(Transform eye)
        {
            Vector3 origin = Canvas.InverseTransformPoint(eye.position);
            Vector3 direction = Canvas.InverseTransformVector(eye.forward);
            if (origin.z >= 0f || direction.z <= 0f) return null;
            float metres = -origin.z / direction.z;
            if (metres > PointDistance) return null;
            Vector2 hit = origin + direction * metres;
            return Mathf.Abs(hit.x) <= Size.x / 2f && Mathf.Abs(hit.y) <= Size.y / 2f ? hit : (Vector2?)null;
        }

        /// <summary>The largest scale at which lines, icons, names and the player's pin are all inside the safe area.</summary>
        private Projection Fit()
        {
            var others = new List<FitItem>();
            float half = _map.TrainSize / 2f;
            foreach (MapLine line in _map.Map.Lines)
            foreach (P3 p in line.Points) others.Add(new FitItem(new P2(p.X, p.Z), half, half, half, half));
            Vector3 here = Ghost ? Vector3.zero : transform.position;
            others.Add(new FitItem(new P2(here.x, here.z), HereWidth / 2f, HereWidth / 2f, 0f, HereHeight));
            MapFit.Arrange(_map.StationItems(false), _map.StationItems(true), others, _area.width, _area.height,
                Mathf.Min(_area.width, _area.height) / SmallestSpan, out float scale, out float x, out float y);
            return new Projection { ScaleX = scale, ScaleY = scale, OffsetX = _area.center.x + x, OffsetY = _area.center.y + y };
        }

        /// <summary>The upper part of a large map is out of arm's reach.</summary>
        public override float GetHoverOffset() => Height;

        /// <summary>The map that the player's crosshair is on, when it is on one of its stations.</summary>
        public static RailMapBoard PointedAt()
        {
            GameObject hover = Trips.Available && Player.m_localPlayer != null ? Player.m_localPlayer.GetHoverObject() : null;
            var board = hover != null ? hover.GetComponentInParent<RailMapBoard>() : null;
            return board != null && board._hovered != null && !board.Ghost ? board : null;
        }

        private static bool IsControl => ZInput.GetKey(KeyCode.LeftControl) || ZInput.GetKey(KeyCode.RightControl);

        /// <summary>Ctrl also makes the player crouch, but not while it is meant for a Rail Map.</summary>
        public static bool TakesControl()
        {
            GameObject hover = IsControl && Player.m_localPlayer != null ? Player.m_localPlayer.GetHoverObject() : null;
            return hover != null && hover.GetComponentInParent<RailMapBoard>() != null;
        }

        private void Choose()
        {
            if (Time.time - _chosen < 0.5f) return;
            _chosen = Time.time;
            Trips.Choose(transform.position, _hovered);
        }

        public override string GetHoverName() => "$rrmm_map";

        public override string GetHoverText()
        {
            if (View == null || !View.IsValid()) return "";
            string station = _hovered != null && _hovered.Name.Length > 0
                ? "<noparse>" + _hovered.Name.Replace("<", "\u2039") + "</noparse>\n" : "";
            string use = _hovered == null || !Trips.Available ? "$rrmm_map_update"
                : Trips.IsDestination(transform.position, _hovered) ? "$rrmm_trip_cancel" : "$rrmm_trip_go";
            bool update = _hovered == null || !Trips.Available;
            string summon = Trips.Available && StationMarker.IsNear(Middle) ? Rules.Help(Right.SummonTrains, "Ctrl + $KEY_Use", "$rrmm_summon") : "";
            return station + Localization.instance.Localize("$rrmm_map" +
                Rules.Help(update ? Right.UpdateMap : Right.Destination, "$KEY_Use", use) + summon +
                Rules.Help(Right.Signs, "Alt + $KEY_Use", "$rrmm_map_background"));
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid()) return false;
            if (IsControl)
            {
                if (Trips.Available) Summons.Request(Middle);
                return Trips.Available;
            }
            if (TrackMarker.IsAlt(alt)) return Toggle(WorldKey);
            if (_hovered != null && Trips.Available) Choose();
            else MapNetwork.RequestRebuild();
            return true;
        }
    }
}
