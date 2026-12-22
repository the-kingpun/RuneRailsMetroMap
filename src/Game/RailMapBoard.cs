using System;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>The Rail Map piece: a board that shows the whole network and rebuilds it on Use.</summary>
    public sealed class RailMapBoard : MonoBehaviour, Hoverable, Interactable
    {
        public const float BaseSize = 4f;
        private const float Face = 3.7f;
        private const float Pixels = 1000f;
        private const float ViewDistance = 60f;
        private const float PointDistance = 15f;
        private static readonly float[] Sizes = { 2f, 4f, 6f, 8f };
        private static readonly int SizeKey = "rrmm_map_size".GetStableHashCode();

        private ZNetView _view;
        private MapView _map;
        private RectTransform _canvas;
        private Image _background;
        private Projection _projection;
        private int _fitted = -1;
        private MapStation _hovered;
        private float _shownSize = BaseSize;

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            if (_view == null || _view.GetZDO() == null) return;
            ApplySize();
            if (GUIManager.IsHeadless()) return;

            var canvas = new GameObject("Map", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            _canvas = (RectTransform)canvas.transform;
            _canvas.SetParent(transform, false);
            _canvas.sizeDelta = new Vector2(Pixels, Pixels);
            _canvas.localScale = Vector3.one * (Face / Pixels);
            _canvas.localPosition = new Vector3(0f, BaseSize / 2f, -0.08f);
            _background = new GameObject("Background", typeof(RectTransform)).AddComponent<Image>();
            _background.rectTransform.SetParent(_canvas, false);
            _background.rectTransform.sizeDelta = _canvas.sizeDelta;
            _background.raycastTarget = false;
            _map = new MapView(_canvas, new MapStyle
            {
                LineWidth = 12f, Outline = 0f, MinorSize = 32f, MajorSize = 46f, TrainSize = 50f,
                FontSize = 26, LabelColor = Color.black, Labels = true
            });
        }

        private void OnDestroy() => _map?.Dispose();

        private float Size
        {
            get
            {
                float size = _view.GetZDO().GetFloat(SizeKey, BaseSize);
                return Mathf.Clamp(size, Sizes[0], Sizes[Sizes.Length - 1]);
            }
        }

        private void ApplySize()
        {
            _shownSize = Size;
            float scale = _shownSize / BaseSize;
            transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void LateUpdate()
        {
            if (_view == null || !_view.IsValid()) return;
            if (Size != _shownSize) ApplySize();
            Camera camera = Utils.GetMainCamera();
            if (_map == null || camera == null) return;

            Transform eye = camera.transform;
            bool near = Vector3.Distance(eye.position, transform.position) < ViewDistance;
            if (_canvas.gameObject.activeSelf != near) _canvas.gameObject.SetActive(near);
            if (!near) return;

            if (_fitted != MapNetwork.Revision)
            {
                _fitted = MapNetwork.Revision;
                _projection = Fit(MapNetwork.Map);
            }
            float light = Light();
            _background.color = new Color(light, light, light, 1f);
            _hovered = _map.Update(_projection, Pointer(eye), light);
        }

        /// <summary>UI is not lit by the world, so dim it at night by hand.</summary>
        private static float Light()
        {
            Color c = RenderSettings.ambientLight;
            return Mathf.Clamp(Mathf.Max(c.r, c.g, c.b) * 1.6f, 0.35f, 1f);
        }

        /// <summary>Where the crosshair meets the board, in canvas units.</summary>
        private Vector2? Pointer(Transform eye)
        {
            Vector3 origin = _canvas.InverseTransformPoint(eye.position);
            Vector3 direction = _canvas.InverseTransformDirection(eye.forward);
            direction = Vector3.Scale(direction, new Vector3(1f / _canvas.lossyScale.x, 1f / _canvas.lossyScale.y, 1f / _canvas.lossyScale.z));
            // The board is read from its -Z side.
            if (origin.z >= 0f || direction.z <= 0f) return null;
            float t = -origin.z / direction.z;
            if (t > PointDistance) return null;
            Vector2 hit = origin + direction * t;
            return Mathf.Abs(hit.x) <= Pixels / 2f && Mathf.Abs(hit.y) <= Pixels / 2f ? hit : (Vector2?)null;
        }

        private static Projection Fit(RailMap map)
        {
            float xMin = float.MaxValue, zMin = float.MaxValue, xMax = float.MinValue, zMax = float.MinValue;
            void Include(P2 p)
            {
                xMin = Math.Min(xMin, p.X); xMax = Math.Max(xMax, p.X);
                zMin = Math.Min(zMin, p.Z); zMax = Math.Max(zMax, p.Z);
            }
            foreach (MapLine line in map.Lines) foreach (P2 p in line.Points) Include(p);
            foreach (MapStation s in map.Stations) Include(s.Position);
            if (xMin > xMax) return default;
            // A tenth free on every side leaves room for names. Tiny networks are not blown up.
            float scale = Pixels * 0.8f / Mathf.Max(xMax - xMin, zMax - zMin, 60f);
            return new Projection
            {
                ScaleX = scale, ScaleY = scale,
                OffsetX = -(xMin + xMax) / 2f * scale, OffsetY = -(zMin + zMax) / 2f * scale
            };
        }

        public string GetHoverName() => "$rrmm_piece_map";

        public string GetHoverText()
        {
            if (_view == null || !_view.IsValid()) return "";
            string station = _hovered != null && _hovered.Name.Length > 0
                ? "<noparse>" + _hovered.Name.Replace("<", "\u2039") + "</noparse>\n" : "";
            return station + Localization.instance.Localize("$rrmm_piece_map" +
                "\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_map_update" +
                "\n[<color=yellow><b>Alt + $KEY_Use</b></color>] $rrmm_map_size (" + Size + " m)");
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !_view.IsValid()) return false;
            if (alt || ZInput.GetKey(KeyCode.LeftAlt) || ZInput.GetKey(KeyCode.RightAlt))
            {
                if (!PrivateArea.CheckAccess(transform.position, 0f, true, false)) return false;
                int next = (Array.FindIndex(Sizes, s => Mathf.Approximately(s, Size)) + 1) % Sizes.Length;
                _view.ClaimOwnership();
                _view.GetZDO().Set(SizeKey, Sizes[next]);
                ApplySize();
            }
            else
            {
                MapNetwork.RequestRebuild();
            }
            return true;
        }

        public float GetHoverOffset() => 0f;

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
