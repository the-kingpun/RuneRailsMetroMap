using System.Collections.Generic;
using RuneRailsMetroMap.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RuneRailsMetroMap
{
    /// <summary>Maps world X/Z to a position inside a UI rectangle.</summary>
    internal struct Projection
    {
        public float ScaleX, ScaleY, OffsetX, OffsetY;

        public Vector2 Apply(float x, float z) => new Vector2(x * ScaleX + OffsetX, z * ScaleY + OffsetY);

        public bool Same(Projection o) =>
            ScaleX == o.ScaleX && ScaleY == o.ScaleY && OffsetX == o.OffsetX && OffsetY == o.OffsetY;
    }

    /// <summary>Draws the lines as geometry, so they stay sharp at every zoom level.</summary>
    internal sealed class RailGraphic : MaskableGraphic
    {
        private const int MaxVertices = 64000;
        private const int CapSteps = 8;

        public Projection Projection;
        public float Width = 5f;
        public float Outline = 1.25f;
        public Color OutlineColor = new Color(0f, 0f, 0f, 0.75f);
        public RailMap Map;
        public Color[] Colors;
        public Color DefaultColor;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Map == null) return;
            Rect rect = rectTransform.rect;
            if (Outline > 0f)
                foreach (MapLine line in Map.Lines) Draw(vh, rect, line, Width + Outline * 2f, OutlineColor);
            // Tracks without a line go first, so named lines stay on top.
            foreach (MapLine line in Map.Lines) if (line.Preset < 0) Draw(vh, rect, line, Width, DefaultColor);
            foreach (MapLine line in Map.Lines) if (line.Preset >= 0) Draw(vh, rect, line, Width, Colors[line.Preset]);
        }

        private void Draw(VertexHelper vh, Rect rect, MapLine line, float width, Color tint)
        {
            Color32 c = tint * color;
            float half = width / 2f;
            Vector2 last = Vector2.zero;
            for (int i = 0; i < line.Points.Count; i++)
            {
                Vector2 p = Projection.Apply(line.Points[i].X, line.Points[i].Z);
                bool end = i == line.Points.Count - 1;
                if (i > 0)
                {
                    // Skip detail that is smaller than a pixel when zoomed out.
                    if (!end && (p - last).sqrMagnitude < 1f) continue;
                    if (vh.currentVertCount > MaxVertices) return;
                    float x0 = last.x, y0 = last.y, x1 = p.x, y1 = p.y;
                    if (Geometry.Clip(ref x0, ref y0, ref x1, ref y1, rect.xMin, rect.yMin, rect.xMax, rect.yMax))
                        Segment(vh, new Vector2(x0, y0), new Vector2(x1, y1), half, c);
                }
                if (rect.Contains(p)) Cap(vh, p, half, c);
                last = p;
            }
        }

        private static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float half, Color32 c)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * half;
            int i = vh.currentVertCount;
            Vertex(vh, a - n, c);
            Vertex(vh, a + n, c);
            Vertex(vh, b + n, c);
            Vertex(vh, b - n, c);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Vertex(VertexHelper vh, Vector2 position, Color32 c)
        {
            UIVertex v = UIVertex.simpleVert;
            v.position = position;
            v.color = c;
            vh.AddVert(v);
        }

        /// <summary>Round joint that hides the notch between two segments.</summary>
        private static void Cap(VertexHelper vh, Vector2 p, float radius, Color32 c)
        {
            if (vh.currentVertCount > MaxVertices) return;
            int i = vh.currentVertCount;
            Vertex(vh, p, c);
            for (int k = 0; k < CapSteps; k++)
            {
                float a = k * Mathf.PI * 2f / CapSteps;
                Vertex(vh, p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c);
            }
            for (int k = 0; k < CapSteps; k++) vh.AddTriangle(i, i + 1 + (k + 1) % CapSteps, i + 1 + k);
        }
    }
}
