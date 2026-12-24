using System.Collections.Generic;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Shared behaviour of the pieces that attach to a track.</summary>
    public abstract class TrackMarker : MonoBehaviour, Hoverable, Interactable
    {
        protected ZNetView View;
        private float _attachedChecked = -10f;
        private bool _attached;
        private float _light = -1f;

        /// <summary>The game shows a part with this name only while a piece is being placed.</summary>
        public const string GuideName = "_GhostOnly";

        protected virtual void Awake()
        {
            View = GetComponent<ZNetView>();
            if (Ghost)
            {
                // The game does this too, but other building mods make their own previews.
                Transform guide = transform.Find(GuideName);
                if (guide != null) guide.gameObject.SetActive(true);
                return;
            }
            InvokeRepeating(nameof(Refresh), 0f, 1f);
        }

        /// <summary>True while the piece is being placed: there is no saved object behind it.</summary>
        protected bool Ghost => View == null || View.GetZDO() == null;

        private void Update()
        {
            if (GUIManager.IsHeadless()) return;
            float light = WorldUi.Light();
            if (Mathf.Abs(light - _light) < 0.005f) return;
            _light = light;
            Paint(light);
        }

        /// <summary>Colors the parts that do not take their light from the world.</summary>
        protected virtual void Paint(float light) { }

        protected void PaintAgain() => _light = -1f;

        /// <summary>A flat drawing on one side of the sign, which is the way it faces.</summary>
        protected RectTransform Face(Vector3 side, float height, float depth, Vector2 size)
        {
            const float unitsPerMetre = 300f, inFront = 0.008f;
            RectTransform canvas = WorldUi.Canvas("Face", transform, size * unitsPerMetre, unitsPerMetre);
            canvas.localPosition = new Vector3(MapPieces.PostOffset, height, 0f) + side * (depth / 2f + inFront);
            // UI is read looking along its forward direction.
            canvas.localRotation = Quaternion.LookRotation(-side);
            return canvas;
        }

        protected abstract void Refresh();

        protected bool HasAccess(bool flash) => PrivateArea.CheckAccess(transform.position, 0f, flash, false);

        internal static bool IsAlt(bool alt) =>
            alt || ZInput.GetKey(KeyCode.LeftAlt) || ZInput.GetKey(KeyCode.RightAlt);

        protected string AttachWarning()
        {
            if (Time.time - _attachedChecked > 2f)
            {
                _attachedChecked = Time.time;
                _attached = RailGeometry.IsNearTrack(transform.position);
            }
            return _attached ? "" : "\n<color=orange>$rrmm_loose</color>";
        }

        public abstract string GetHoverText();
        public abstract string GetHoverName();
        public abstract bool Interact(Humanoid user, bool hold, bool alt);
        public float GetHoverOffset() => 0f;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    public sealed class LineMarker : TrackMarker
    {
        public const string DotName = "Dot", ForwardName = "ArrowForward", BackwardName = "ArrowBackward";
        /// <summary>The colored part of the sign, in metres.</summary>
        public const float DotRadius = 0.24f, DotDepth = 0.184f, DotCenter = 2f;
        public static readonly int LineKey = "rrmm_line".GetStableHashCode();
        private static readonly int DirectionKey = "rrmm_line_direction".GetStableHashCode();

        /// <summary>All line markers around the player.</summary>
        public static readonly List<LineMarker> All = new List<LineMarker>();

        private Material _dot;
        private GameObject _forward, _backward;
        private readonly List<Image> _faces = new List<Image>();
        private Color _color;

        protected override void Awake()
        {
            _dot = transform.Find("New/" + DotName).GetComponent<MeshRenderer>().material;
            _forward = transform.Find("New/" + ForwardName).gameObject;
            _backward = transform.Find("New/" + BackwardName).gameObject;
            if (!GUIManager.IsHeadless())
            {
                foreach (Vector3 side in new[] { Vector3.right, Vector3.left })
                {
                    RectTransform canvas = Face(side, DotCenter, DotDepth, Vector2.one * DotRadius * 2f);
                    Image face = WorldUi.Add<Image>("Dot", canvas);
                    face.sprite = Icons.Dot;
                    WorldUi.Place(face.rectTransform, Vector2.zero, canvas.sizeDelta);
                    _faces.Add(face);
                }
            }
            base.Awake();
            _color = Color;
            _dot.mainTexture = Icons.Solid(_color);
            if (!Ghost) All.Add(this);
        }

        protected override void Paint(float light)
        {
            foreach (Image face in _faces) face.color = WorldUi.Tint(_color, light);
        }

        private void OnDestroy()
        {
            All.Remove(this);
            Destroy(_dot);
        }

        /// <summary>Markers from before there were directions have none saved. They keep running both ways.</summary>
        public static LineDirection DirectionOf(ZDO zdo)
        {
            var direction = (LineDirection)zdo.GetInt(DirectionKey) & LineDirection.Both;
            return direction == 0 ? LineDirection.Both : direction;
        }

        /// <summary>The direction that is to the left for someone looking at the sign from where the player stands.</summary>
        private LineDirection Left()
        {
            Player player = Player.m_localPlayer;
            bool fromTrack = player == null || transform.InverseTransformPoint(player.transform.position).x < MapPieces.PostOffset;
            return fromTrack ? LineDirection.Forward : LineDirection.Backward;
        }

        public Color Color
        {
            get
            {
                if (Ghost) return Settings.ToColor(MapNetwork.Presets[0].Color);
                string line = View.IsValid() ? Line : "";
                LinePreset preset = MapNetwork.Presets.Find(p => p.Name == line);
                return preset != null ? Settings.ToColor(preset.Color) : Settings.DefaultColor;
            }
        }

        internal string Line
        {
            get
            {
                if (!View.IsValid()) return "";
                string line = View.GetZDO().GetString(LineKey);
                return line.Length > 0 || MapNetwork.Presets.Count == 0 ? line : MapNetwork.Presets[0].Name;
            }
        }

        protected override void Refresh()
        {
            if (!View.IsValid()) return;
            // Store the starting line, so it survives a later reorder of the list.
            if (View.IsOwner() && View.GetZDO().GetString(LineKey).Length == 0) View.GetZDO().Set(LineKey, Line);
            LineDirection direction = DirectionOf(View.GetZDO());
            _forward.SetActive((direction & LineDirection.Forward) != 0);
            _backward.SetActive((direction & LineDirection.Backward) != 0);
            Color color = Color;
            if (color == _color) return;
            _color = color;
            _dot.mainTexture = Icons.Solid(color);
            PaintAgain();
        }

        public override string GetHoverName() => "$rrmm_piece_line";

        public override string GetHoverText()
        {
            if (!View.IsValid()) return "";
            string line = Line;
            int index = MapNetwork.Presets.FindIndex(p => p.Name == line);
            string color = index < 0 ? "white" : "#" + MapNetwork.Presets[index].Color.ToString("X6");
            LineDirection direction = DirectionOf(View.GetZDO());
            string runs = direction == LineDirection.Both ? "$rrmm_line_both"
                : direction == Left() ? "$rrmm_line_left" : "$rrmm_line_right";
            return Localization.instance.Localize("$rrmm_piece_line: <color=" + color + ">" + line + "</color>\n" + runs +
                Rules.Help(Right.LineMarkers, "$KEY_Use", "$rrmm_line_next") +
                Rules.Help(Right.LineMarkers, "Alt + $KEY_Use", "$rrmm_line_direction") + AttachWarning());
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid() || !Rules.Allows(Right.LineMarkers) || !HasAccess(true)) return false;
            if (IsAlt(alt))
            {
                // Both, left, right, and both again.
                LineDirection now = DirectionOf(View.GetZDO()), left = Left();
                LineDirection then = now == LineDirection.Both ? left : now == left ? LineDirection.Both & ~left : LineDirection.Both;
                View.ClaimOwnership();
                View.GetZDO().Set(DirectionKey, (int)then);
                Refresh();
                return true;
            }
            List<LinePreset> presets = MapNetwork.Presets;
            if (presets.Count == 0) return false;
            string line = Line;
            int next = (presets.FindIndex(p => p.Name == line) + 1) % presets.Count;
            View.ClaimOwnership();
            View.GetZDO().Set(LineKey, presets[next].Name);
            Refresh();
            return true;
        }
    }

    public sealed class StationMarker : TrackMarker, TextReceiver
    {
        /// <summary>The white part of the sign, in metres.</summary>
        public const float PlateWidth = 1.5f, PlateHeight = 0.4f, PlateDepth = 0.17f, PlateCenter = 2f;
        public static readonly int NameKey = "rrmm_station_name".GetStableHashCode();
        public static readonly int MajorKey = "rrmm_station_major".GetStableHashCode();
        private const int MaxNameLength = 40;

        /// <summary>All station markers around the player.</summary>
        public static readonly List<StationMarker> All = new List<StationMarker>();

        private readonly List<Text> _plates = new List<Text>();
        private readonly List<Image> _papers = new List<Image>();

        protected override void Awake()
        {
            if (!GUIManager.IsHeadless())
            {
                _plates.Add(Plate(Vector3.right));
                _plates.Add(Plate(Vector3.left));
            }
            base.Awake();
            if (Ghost) foreach (Text plate in _plates) plate.text = WorldUi.SampleName;
            else All.Add(this);
        }

        protected override void Paint(float light)
        {
            foreach (Image paper in _papers) paper.color = WorldUi.Tint(Color.white, light);
        }

        private void OnDestroy() => All.Remove(this);

        /// <summary>Whether a place is inside a station, with or without a name.</summary>
        public static bool IsNear(Vector3 place) =>
            All.Exists(m => Vector3.Distance(m.transform.position, place) <= Settings.StationRadius.Value);

        /// <summary>The name on one side of the sign.</summary>
        private Text Plate(Vector3 side)
        {
            RectTransform canvas = Face(side, PlateCenter, PlateDepth, new Vector2(PlateWidth, PlateHeight));
            Image paper = WorldUi.Add<Image>("Paper", canvas);
            WorldUi.Place(paper.rectTransform, Vector2.zero, canvas.sizeDelta);
            _papers.Add(paper);
            Text text = WorldUi.Text("Text", canvas, 64, TextAnchor.MiddleCenter);
            WorldUi.Place(text.rectTransform, Vector2.zero, canvas.sizeDelta - new Vector2(24f, 12f));
            WorldUi.FitText(text, 18, 64);
            text.color = Color.black;
            return text;
        }

        private bool IsMajor => View.GetZDO().GetBool(MajorKey);

        protected override void Refresh()
        {
            if (!View.IsValid()) return;
            string station = GetText();
            foreach (Text plate in _plates) if (plate.text != station) plate.text = station;
        }

        public override string GetHoverName() => "$rrmm_piece_station";

        public override string GetHoverText()
        {
            if (!View.IsValid()) return "";
            string station = GetText();
            string help = Localization.instance.Localize(
                "\n" + (IsMajor ? "$rrmm_station_major" : "$rrmm_station_minor") +
                Rules.Help(Right.NameStations, "$KEY_Use", "$rrmm_station_rename") +
                Rules.Help(Right.NameStations, "Alt + $KEY_Use", "$rrmm_station_type"));
            // The name is player text: no markup and no translation tokens.
            return (station.Length > 0
                ? "<noparse>" + station.Replace("<", "\u2039") + "</noparse>"
                : Localization.instance.Localize("$rrmm_station_unnamed")) + help;
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid() || !Rules.Allows(Right.NameStations) || !HasAccess(true)) return false;
            if (IsAlt(alt))
            {
                View.ClaimOwnership();
                View.GetZDO().Set(MajorKey, !IsMajor);
                Refresh();
            }
            else
            {
                TextInput.instance.RequestText(this, "$rrmm_station_topic", MaxNameLength);
            }
            return true;
        }

        public string GetText() => View.IsValid() ? View.GetZDO().GetString(NameKey) : "";

        public void SetText(string text)
        {
            if (!View.IsValid() || !Rules.Allows(Right.NameStations) || !HasAccess(true)) return;
            text = text.Trim();
            if (text.Length > MaxNameLength) text = text.Substring(0, MaxNameLength);
            View.ClaimOwnership();
            View.GetZDO().Set(NameKey, text);
            Refresh();
        }
    }

    /// <summary>Its attached tracks are left off the map. The work is done in <see cref="WorldScan"/>.</summary>
    public sealed class IgnoreMarker : TrackMarker
    {
        protected override void Refresh() { }
        public override string GetHoverName() => "$rrmm_piece_ignore";
        public override string GetHoverText() =>
            View.IsValid() ? Localization.instance.Localize("$rrmm_piece_ignore\n$rrmm_ignore_help" + AttachWarning()) : "";
        public override bool Interact(Humanoid user, bool hold, bool alt) => false;
    }
}
