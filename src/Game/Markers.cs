using System.Collections.Generic;
using Jotunn.Managers;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Shared behaviour of the two pieces that attach to a track.</summary>
    public abstract class TrackMarker : MonoBehaviour, Hoverable, Interactable
    {
        protected ZNetView View;
        private float _attachedChecked = -10f;
        private bool _attached;

        protected virtual void Awake()
        {
            View = GetComponent<ZNetView>();
            // The placement ghost has no saved object behind it.
            if (View == null || View.GetZDO() == null) return;
            InvokeRepeating(nameof(Refresh), 0f, 1f);
        }

        protected abstract void Refresh();

        protected bool HasAccess(bool flash) => PrivateArea.CheckAccess(transform.position, 0f, flash, false);

        protected static bool IsAlt(bool alt) =>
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
        public const string DiscName = "Disc";
        public static readonly int LineKey = "rrmm_line".GetStableHashCode();

        private Material _disc;
        private string _shown;

        protected override void Awake()
        {
            base.Awake();
            _disc = transform.Find("New/" + DiscName).GetComponent<MeshRenderer>().material;
        }

        private string Line
        {
            get
            {
                string line = View.GetZDO().GetString(LineKey);
                return line.Length > 0 || MapNetwork.Presets.Count == 0 ? line : MapNetwork.Presets[0].Name;
            }
        }

        protected override void Refresh()
        {
            if (!View.IsValid()) return;
            // Store the starting line, so it survives a later reorder of the list.
            if (View.IsOwner() && View.GetZDO().GetString(LineKey).Length == 0) View.GetZDO().Set(LineKey, Line);
            string line = Line;
            LinePreset preset = MapNetwork.Presets.Find(p => p.Name == line);
            string key = line + (preset?.Color ?? -1);
            if (key == _shown) return;
            _shown = key;
            _disc.color = preset != null ? Settings.ToColor(preset.Color) : Settings.DefaultColor;
        }

        public override string GetHoverName() => "$rrmm_piece_line";

        public override string GetHoverText()
        {
            if (!View.IsValid()) return "";
            string line = Line;
            int index = MapNetwork.Presets.FindIndex(p => p.Name == line);
            string color = index < 0 ? "white" : "#" + MapNetwork.Presets[index].Color.ToString("X6");
            return Localization.instance.Localize("$rrmm_piece_line: <color=" + color + ">" + line + "</color>" +
                "\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_line_next" + AttachWarning());
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid() || !HasAccess(true)) return false;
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
        public const string MajorName = "Major";
        public static readonly int NameKey = "rrmm_station_name".GetStableHashCode();
        public static readonly int MajorKey = "rrmm_station_major".GetStableHashCode();
        private const int MaxNameLength = 40;

        private readonly List<Text> _plates = new List<Text>();
        private GameObject _major, _majorCenter;

        protected override void Awake()
        {
            _major = transform.Find("New/" + MajorName).gameObject;
            _majorCenter = transform.Find("New/" + MajorName + "Center").gameObject;
            if (!GUIManager.IsHeadless())
            {
                Transform plate = transform.Find("New/NamePlate");
                _plates.Add(Plate(plate, 0f));
                _plates.Add(Plate(plate, 180f));
            }
            base.Awake();
        }

        private Text Plate(Transform plate, float angle)
        {
            var canvas = new GameObject("Name", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            Transform t = canvas.transform;
            t.SetParent(plate.parent, false);
            Quaternion turn = Quaternion.Euler(0f, angle, 0f);
            t.localRotation = turn;
            t.localPosition = plate.localPosition + turn * new Vector3(0f, 0f, -0.09f);
            t.localScale = Vector3.one * 0.004f;
            ((RectTransform)t).sizeDelta = new Vector2(310f, 66f);
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.rectTransform.SetParent(t, false);
            text.rectTransform.sizeDelta = ((RectTransform)t).sizeDelta;
            text.font = GUIManager.Instance.AveriaSerifBold;
            text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = 44;
            text.supportRichText = false;
            return text;
        }

        private bool IsMajor => View.GetZDO().GetBool(MajorKey);

        protected override void Refresh()
        {
            if (!View.IsValid()) return;
            string station = GetText();
            foreach (Text plate in _plates) if (plate.text != station) plate.text = station;
            _major.SetActive(IsMajor);
            _majorCenter.SetActive(IsMajor);
        }

        public override string GetHoverName() => "$rrmm_piece_station";

        public override string GetHoverText()
        {
            if (!View.IsValid()) return "";
            string station = GetText();
            string help = Localization.instance.Localize(
                "\n" + (IsMajor ? "$rrmm_station_major" : "$rrmm_station_minor") +
                "\n[<color=yellow><b>$KEY_Use</b></color>] $rrmm_station_rename" +
                "\n[<color=yellow><b>Alt + $KEY_Use</b></color>] $rrmm_station_type" + AttachWarning());
            // The name is player text: no markup and no translation tokens.
            return (station.Length > 0
                ? "<noparse>" + station.Replace("<", "\u2039") + "</noparse>"
                : Localization.instance.Localize("$rrmm_station_unnamed")) + help;
        }

        public override bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !View.IsValid() || !HasAccess(true)) return false;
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
            if (!View.IsValid() || !HasAccess(true)) return;
            text = text.Trim();
            if (text.Length > MaxNameLength) text = text.Substring(0, MaxNameLength);
            View.ClaimOwnership();
            View.GetZDO().Set(NameKey, text);
            Refresh();
        }
    }
}
