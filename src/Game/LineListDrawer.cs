using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using RuneRailsMetroMap.Core;
using UnityEngine;

namespace RuneRailsMetroMap
{
    /// <summary>
    /// The line list in the in-game settings window (Configuration Manager): a name and a hex color per line, with
    /// buttons to add, move and remove lines.
    /// </summary>
    internal sealed class LineListDrawer
    {
        private sealed class Row { public string Name, Color; }

        private readonly List<Row> _rows = new List<Row>();
        /// <summary>The setting that the rows were read from or written to. Half-typed colors live only in the rows.</summary>
        private string _shown;

        public void Draw(ConfigEntryBase entry)
        {
            var value = (string)entry.BoxedValue;
            if (value != _shown) Read(value);

            bool changed = GUI.changed;
            GUI.changed = false;
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Space(30f);
            GUILayout.Label("Name", GUILayout.Width(150f));
            GUILayout.Label("Hex color", GUILayout.Width(90f));
            GUILayout.EndHorizontal();

            int remove = -1, up = -1;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool valid = LinePresets.TryParseColor(row.Color, out int rgb);
                GUILayout.BeginHorizontal();
                Color before = GUI.color;
                GUI.color = valid ? Settings.ToColor(rgb) : Color.clear;
                GUILayout.Label(Texture2D.whiteTexture, GUILayout.Width(26f), GUILayout.Height(20f));
                Rect swatch = GUILayoutUtility.GetLastRect();
                GUI.DrawTexture(swatch, Texture2D.whiteTexture);
                GUI.color = before;
                row.Name = GUILayout.TextField(row.Name, 30, GUILayout.Width(150f));
                row.Color = GUILayout.TextField(row.Color, 7, GUILayout.Width(90f));
                if (GUILayout.Button("Up", GUILayout.Width(36f))) up = i;
                if (GUILayout.Button("Remove", GUILayout.Width(70f))) remove = i;
                // Always there: the number of controls must not change while a key press is handled.
                GUILayout.Label(!valid ? "Needs a color such as #DA291C" : row.Name.Trim().Length == 0 ? "Needs a name" : "");
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Add line", GUILayout.Width(100f))) _rows.Add(new Row { Name = NewName(), Color = "#FFFFFF" });
            if (GUILayout.Button("Reset lines", GUILayout.Width(100f))) Read(LinePresets.Default);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            if (remove >= 0) _rows.RemoveAt(remove);
            if (up > 0)
            {
                Row row = _rows[up];
                _rows.RemoveAt(up);
                _rows.Insert(up - 1, row);
            }
            if (GUI.changed)
            {
                // Unfinished rows are not saved, so they cannot break the list.
                string text = string.Join("; ", _rows
                    .Where(r => r.Name.Trim().Length > 0 && LinePresets.TryParseColor(r.Color, out _))
                    .Select(r => LinePresets.Row(r.Name, r.Color)));
                _shown = text;
                if (text != value) entry.BoxedValue = text;
            }
            GUI.changed |= changed;
        }

        private void Read(string value)
        {
            _shown = value;
            _rows.Clear();
            foreach (LinePreset p in LinePresets.Parse(value))
                _rows.Add(new Row { Name = p.Name, Color = "#" + p.Color.ToString("X6") });
        }

        private string NewName()
        {
            int number = 1;
            while (_rows.Any(r => r.Name.Trim() == "Line " + number)) number++;
            return "Line " + number;
        }
    }
}
