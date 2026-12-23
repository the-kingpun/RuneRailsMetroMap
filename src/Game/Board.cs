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
        private const float ViewDistance = 60f;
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
        protected Vector2 Size => new Vector2(Width, Height) * Units;
        /// <summary>The part that a frame does not cover.</summary>
        protected Vector2 SafeSize => Size - Vector2.one * (MapPieces.FrameMargin * 2f * Units);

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
            Canvas = WorldUi.Canvas("Front", transform, Size, Units);
            Canvas.localPosition = new Vector3(0f, Height / 2f, -MapPieces.BoardDepth / 2f - 0.01f);
            Create();
        }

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
                           transform.InverseTransformPoint(eye.position).z < 0f;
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

        private Vector3 Middle => transform.position + transform.up * (Height / 2f);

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

        protected LineMarker NearestLineMarker()
        {
            LineMarker nearest = null;
            float best = Settings.StationRadius.Value;
            foreach (LineMarker marker in LineMarker.All)
            {
                float d = Vector3.Distance(marker.transform.position, Middle);
                if (d > best) continue;
                best = d;
                nearest = marker;
            }
            return nearest;
        }

        /// <summary>
        /// Color of the nearest line marker. Without one in range, the color that the map shows at the station.
        /// </summary>
        protected Color LineColor()
        {
            LineMarker nearest = NearestLineMarker();
            if (nearest != null) return nearest.Color;
            if (Station != null)
            {
                Vector3 p = Station.transform.position;
                RailMap map = MapNetwork.Map;
                MapLine line = null;
                float distance = RailMapBuilder.AttachDistance;
                foreach (MapLine l in map.Lines)
                {
                    if (l.Presets.Length == 0) continue;
                    for (int i = 0; i + 1 < l.Points.Count; i++)
                    {
                        float d = Geometry.DistanceToSegment(new P2(p.x, p.z), l.Points[i], l.Points[i + 1]);
                        if (d >= distance) continue;
                        distance = d;
                        line = l;
                    }
                }
                if (line != null) return Settings.ToColor(map.Presets[line.Presets[0]].Color);
            }
            return Settings.DefaultColor;
        }

        /// <summary>A line at the top: the name of the station on the left, or the time of day on the right.</summary>
        protected Text HeaderText(string name, TextAnchor align, int size, float height)
        {
            Text text = WorldUi.Text(name, Canvas, size, align);
            WorldUi.FitText(text, 16, size);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            Vector2 safe = SafeSize;
            bool left = align == TextAnchor.MiddleLeft;
            float width = safe.x * (left ? 0.66f : 0.32f), x = (safe.x - width) / 2f;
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
            if (!PrivateArea.CheckAccess(transform.position, 0f, true, false)) return false;
            View.ClaimOwnership();
            View.GetZDO().Set(key, !View.GetZDO().GetBool(key));
            return true;
        }

        public abstract string GetHoverName();
        public abstract string GetHoverText();
        public abstract bool Interact(Humanoid user, bool hold, bool alt);
        public float GetHoverOffset() => 0f;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
