using System.Collections.Generic;
using System.Linq;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// A flat piece with something drawn on its front, which is the -Z side. The slab behind it hides the drawing from
    /// the back.
    /// </summary>
    public abstract class Board : MonoBehaviour, Hoverable, Interactable
    {
        public const string SlabName = "Slab";
        private const float LookInterval = 1f;

        /// <summary>Size in metres. Set on the prefab.</summary>
        public float Width, Height;

        protected ZNetView View;
        protected RectTransform Canvas;
        /// <summary>Canvas units per metre.</summary>
        protected float Units;
        /// <summary>The nearest named station marker within the search radius.</summary>
        protected StationMarker Station;
        private float _looked = -LookInterval;

        protected abstract float UnitsPerMetre { get; }
        /// <summary>From farther away, in metres, the front is blank.</summary>
        protected virtual float ViewDistance => 60f;
        protected Vector2 Size => new Vector2(Width, Height) * Units;
        /// <summary>Empty edge in metres. Boards under a metre tall have no room for a frame.</summary>
        protected float Margin => Height < 1f ? 0.07f : MapPieces.FrameMargin;
        /// <summary>The part that a frame does not cover.</summary>
        protected Vector2 SafeSize => Size - Vector2.one * (Margin * 2f * Units);

        /// <summary>
        /// True while the piece is being placed: there is no saved object behind it. It then shows an example, so the
        /// front can be told from the back.
        /// </summary>
        protected bool Ghost { get; private set; }

        protected bool Saved(int key) => !Ghost && View.GetZDO().GetBool(key);

        protected virtual void Awake()
        {
            View = GetComponent<ZNetView>();
            Ghost = View == null || View.GetZDO() == null;
            if (Jotunn.Managers.GUIManager.IsHeadless()) return;
            Units = UnitsPerMetre;
            Canvas = CreateFront();
            Create();
        }

        protected virtual RectTransform CreateFront()
        {
            RectTransform front = WorldUi.Canvas("Front", transform, Size, Units);
            front.localPosition = new Vector3(0f, Height / 2f, -MapPieces.BoardDepth / 2f - 0.01f);
            return front;
        }

        /// <summary>Whether something can be seen from here, a place relative to the piece.</summary>
        protected virtual bool SeenFrom(Vector3 place) => place.z < 0f;

        protected abstract void Create();
        protected abstract void Draw(Transform eye, float light);
        /// <summary>Called about once a second.</summary>
        protected virtual void Look() { }

        private void LateUpdate()
        {
            if (Canvas == null || !Ghost && !View.IsValid()) return;
            Camera camera = Utils.GetMainCamera();
            if (camera == null) return;
            Transform eye = camera.transform;
            bool visible = Vector3.Distance(eye.position, transform.position) < ViewDistance &&
                           SeenFrom(transform.InverseTransformPoint(eye.position));
            if (Canvas.gameObject.activeSelf != visible) Canvas.gameObject.SetActive(visible);
            if (!visible) return;
            if (Time.time - _looked >= LookInterval)
            {
                _looked = Time.time;
                Station = Ghost ? null : NearestStation();
                Look();
            }
            Draw(eye, WorldUi.Light());
        }

        protected Vector3 Middle => transform.position + transform.up * (Height / 2f);

        private StationMarker NearestStation()
        {
            StationMarker nearest = null;
            float best = Settings.StationRadius.Value;
            foreach (StationMarker marker in StationMarker.All)
            {
                float d = Vector3.Distance(marker.transform.position, Middle);
                if (d > best || marker.GetText().Length == 0) continue;
                best = d;
                nearest = marker;
            }
            return nearest;
        }

        /// <summary>The lines of the line markers in reach, nearest first.</summary>
        private List<int> MarkerLines()
        {
            List<LinePreset> presets = MapNetwork.Presets;
            return LineMarker.All
                .Select(m => new { m.Line, Distance = Vector3.Distance(m.transform.position, Middle) })
                .Where(m => m.Distance <= Settings.StationRadius.Value).OrderBy(m => m.Distance)
                .Select(m => presets.FindIndex(p => p.Name == m.Line)).Where(i => i >= 0).Distinct().ToList();
        }

        /// <summary>
        /// The line this board belongs to, as an index into the map's lines, or -1. Where several lines meet, the closest
        /// track decides, so that signs at different platforms of one station show different lines.
        /// </summary>
        /// <param name="lines">The lines to choose from.</param>
        protected int LineOfTrack(ICollection<int> lines) =>
            MapNetwork.Map.NearestLine(RailGeometry.ToP3(Middle), Settings.StationRadius.Value, lines, MarkerLines());

        /// <summary>What the map knows about the station of this board, or null.</summary>
        protected MapStation StationOnMap()
        {
            if (Station == null) return null;
            Vector3 p = Station.transform.position;
            return MapNetwork.Map.FindStation(p.x, p.z, Station.GetText());
        }

        /// <summary>
        /// Color of the line marker in reach. With markers of several lines, or none, the color of the closest track.
        /// </summary>
        protected Color LineColor()
        {
            List<LinePreset> presets = MapNetwork.Presets;
            List<int> lines = MarkerLines();
            int line = lines.Count == 1 ? lines[0] : -1;
            if (line < 0)
            {
                if (lines.Count == 0) lines.AddRange(Enumerable.Range(0, presets.Count));
                line = LineOfTrack(lines);
                if (line < 0) line = lines.Count < presets.Count ? lines[0] : StationOnMap()?.Lines.DefaultIfEmpty(-1).First() ?? -1;
            }
            return line >= 0 && line < presets.Count ? Settings.ToColor(presets[line].Color) : Settings.DefaultColor;
        }

        /// <summary>The color of every line of the station, as beside its icon on the map.</summary>
        protected List<Color> StationColors()
        {
            if (Ghost) return new List<Color> { Settings.ToColor(MapNetwork.Presets[0].Color) };
            if (Station == null) return new List<Color>();
            MapStation here = StationOnMap();
            // Until a Rail Map has been used, go by the line marker.
            return here == null || here.Lines.Length == 0
                ? new List<Color> { LineColor() }
                : here.Lines.Select(l => Settings.ToColor(MapNetwork.Map.Presets[l].Color)).ToList();
        }

        /// <summary>Puts the logo in the upper left corner, and the name of the station in the room that is left beside it.</summary>
        private protected void PlaceHeader(LogoImage logo, Text name, float height)
        {
            Vector2 safe = SafeSize;
            float left = -safe.x / 2f, y = (safe.y - height) / 2f, start = logo.Size.x + height * 0.22f, width = safe.x * HeaderNamePart - start;
            logo.Place(new Vector2(left + logo.Size.x / 2f, y));
            WorldUi.Place(name.rectTransform, new Vector2(left + start + width / 2f, y), new Vector2(width, height));
        }

        private protected LogoImage HeaderLogo(float height) => new LogoImage(Canvas, new Vector2(height * 2.5f, height));

        /// <summary>The part of the top line that the logo and the station name may take. The time has the rest.</summary>
        private const float HeaderNamePart = 0.66f;

        /// <summary>A line at the top: the name of the station on the left, or the time of day on the right.</summary>
        protected Text HeaderText(string name, TextAnchor align, int size, float height)
        {
            Text text = WorldUi.Text(name, Canvas, size, align);
            WorldUi.FitText(text, 16, size);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            Vector2 safe = SafeSize;
            bool left = align == TextAnchor.MiddleLeft;
            float width = safe.x * (left ? HeaderNamePart : 0.32f), x = (safe.x - width) / 2f;
            WorldUi.Place(text.rectTransform, new Vector2(left ? -x : x, (safe.y - height) / 2f), new Vector2(width, height));
            return text;
        }

        protected static void ShowTime(Text text)
        {
            string time = EnvMan.instance != null ? GameClock.Format(EnvMan.instance.GetDayFraction()) : "";
            if (text.text != time) text.text = time;
        }

        protected bool Toggle(int key)
        {
            if (!Rules.Allows(Right.Signs) || !PrivateArea.CheckAccess(transform.position, 0f, true, false)) return false;
            View.ClaimOwnership();
            View.GetZDO().Set(key, !View.GetZDO().GetBool(key));
            return true;
        }

        public abstract string GetHoverName();
        public abstract string GetHoverText();
        public abstract bool Interact(Humanoid user, bool hold, bool alt);
        /// <summary>How much farther away than other things it can be used, in metres.</summary>
        public virtual float GetHoverOffset() => 0f;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
