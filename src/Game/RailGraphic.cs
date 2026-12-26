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

        /// <summary>
        /// Width of the edge along which a line fades out. The game does not smooth the edges of shapes in the world, so
        /// hard ones flicker. 0 for hard edges.
        /// </summary>
        private float _soft;

        public void Soften(float width)
        {
            if (_soft == width) return;
            _soft = width;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (Map == null)
            {
                vh.Clear();
                return;
            }
            Draw(vh, _soft);
            // Soft edges need twice as many points. On a very large map, complete lines matter more.
            if (_soft > 0f && vh.currentVertCount > MaxVertices) Draw(vh, 0f);
        }

        private float _fade;

        private void Draw(VertexHelper vh, float fade)
        {
            vh.Clear();
            _fade = fade;
            Rect rect = rectTransform.rect;
            foreach (MapLine line in Map.Lines)
            {
                Path(line);
                if (Outline > 0f) Draw(vh, rect, Width + Outline * 2f, 0f, OutlineColor);
            }
            // Tracks without a line go first, so named lines stay on top.
            foreach (MapLine line in Map.Lines)
            {
                if (line.Presets.Length > 0) continue;
                Path(line);
                Draw(vh, rect, Width, 0f, DefaultColor);
            }
            foreach (MapLine line in Map.Lines)
            {
                int count = line.Presets.Length;
                if (count == 0) continue;
                Path(line);
                float stripe = Width / count;
                for (int i = 0; i < count; i++)
                    Draw(vh, rect, stripe, (count - 1) * stripe / 2f - i * stripe, Colors[line.Presets[i]]);
            }
        }

        private readonly List<Vector2> _path = new List<Vector2>(), _sides = new List<Vector2>();

        /// <summary>Prepares a line: its points on screen, and at each point the way to its left-hand side.</summary>
        private void Path(MapLine line)
        {
            _path.Clear();
            _sides.Clear();
            for (int i = 0; i < line.Points.Count; i++)
            {
                Vector2 p = Projection.Apply(line.Points[i].X, line.Points[i].Z);
                // Skip detail that is smaller than a pixel when zoomed out.
                if (_path.Count > 0 && (p - _path[_path.Count - 1]).sqrMagnitude < 1f)
                {
                    if (i < line.Points.Count - 1 || _path.Count == 1) continue;
                    _path.RemoveAt(_path.Count - 1);
                }
                _path.Add(p);
            }
            for (int i = 0; i < _path.Count; i++)
            {
                Vector2 before = i > 0 ? (_path[i] - _path[i - 1]).normalized : Vector2.zero;
                Vector2 after = i + 1 < _path.Count ? (_path[i + 1] - _path[i]).normalized : Vector2.zero;
                Vector2 along = (before + after).normalized;
                var side = new Vector2(-along.y, along.x);
                // In a corner the side line is further away. Limited, or sharp corners would grow spikes.
                Vector2 single = i > 0 ? before : after;
                float shrink = Mathf.Abs(Vector2.Dot(side, new Vector2(-single.y, single.x)));
                _sides.Add(side / Mathf.Max(shrink, 0.5f));
            }
        }

        private void Draw(VertexHelper vh, Rect rect, float width, float offset, Color tint)
        {
            Color32 c = tint * color;
            float half = width / 2f;
            Vector2 last = Vector2.zero;
            for (int i = 0; i < _path.Count; i++)
            {
                Vector2 p = _path[i] + _sides[i] * offset;
                if (i > 0)
                {
                    if (vh.currentVertCount > MaxVertices) return;
                    float x0 = last.x, y0 = last.y, x1 = p.x, y1 = p.y;
                    if (Geometry.Clip(ref x0, ref y0, ref x1, ref y1, rect.xMin, rect.yMin, rect.xMax, rect.yMax))
                        Segment(vh, new Vector2(x0, y0), new Vector2(x1, y1), half, c);
                }
                if (rect.Contains(p)) Cap(vh, p, half, c);
                last = p;
            }
        }

        private void Segment(VertexHelper vh, Vector2 a, Vector2 b, float half, Color32 c)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 side = new Vector2(-d.y, d.x).normalized;
            float fade = Fade(half);
            Vector2 n = side * (half - fade), rim = side * (half + fade);
            int i = vh.currentVertCount;
            Vertex(vh, a - n, c);
            Vertex(vh, a + n, c);
            Vertex(vh, b + n, c);
            Vertex(vh, b - n, c);
            Quad(vh, i, i + 1, i + 2, i + 3);
            if (fade <= 0f) return;
            Color32 clear = Clear(c);
            Vertex(vh, a - rim, clear);
            Vertex(vh, a + rim, clear);
            Vertex(vh, b + rim, clear);
            Vertex(vh, b - rim, clear);
            Quad(vh, i + 1, i + 5, i + 6, i + 2);
            Quad(vh, i + 4, i, i + 3, i + 7);
        }

        /// <summary>Half the width of the soft edge. A thin line gets a narrower one.</summary>
        private float Fade(float half) => Mathf.Min(_fade / 2f, half);

        private static Color32 Clear(Color32 c) => new Color32(c.r, c.g, c.b, 0);

        private static void Quad(VertexHelper vh, int a, int b, int c, int d)
        {
            vh.AddTriangle(a, b, c);
            vh.AddTriangle(a, c, d);
        }

        private static void Vertex(VertexHelper vh, Vector2 position, Color32 c)
        {
            UIVertex v = UIVertex.simpleVert;
            v.position = position;
            v.color = c;
            vh.AddVert(v);
        }

        /// <summary>Round joint that hides the notch between two segments.</summary>
        private void Cap(VertexHelper vh, Vector2 p, float radius, Color32 c)
        {
            if (vh.currentVertCount > MaxVertices) return;
            float fade = Fade(radius);
            int i = vh.currentVertCount;
            Vertex(vh, p, c);
            Ring(vh, p, radius - fade, c);
            for (int k = 0; k < CapSteps; k++) vh.AddTriangle(i, i + 1 + (k + 1) % CapSteps, i + 1 + k);
            if (fade <= 0f) return;
            Ring(vh, p, radius + fade, Clear(c));
            for (int k = 0; k < CapSteps; k++)
            {
                int next = (k + 1) % CapSteps;
                Quad(vh, i + 1 + k, i + 1 + next, i + 1 + CapSteps + next, i + 1 + CapSteps + k);
            }
        }

        private static void Ring(VertexHelper vh, Vector2 p, float radius, Color32 c)
        {
            for (int k = 0; k < CapSteps; k++)
            {
                float a = k * Mathf.PI * 2f / CapSteps;
                Vertex(vh, p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c);
            }
        }
    }
}
