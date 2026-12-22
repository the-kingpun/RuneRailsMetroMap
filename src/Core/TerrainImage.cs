using System;

namespace RuneRailsMetroMap.Core
{
    /// <summary>A cut-out of the game's map data, row by row from the south-west corner.</summary>
    public sealed class TerrainData
    {
        public int Width, Height;
        /// <summary>Biome colors, three bytes per cell.</summary>
        public byte[] Biome;
        /// <summary>Ground height in metres. The sea is at 30.</summary>
        public float[] Ground;
        /// <summary>0 for open land, 255 for forest.</summary>
        public byte[] Forest;
        public bool[] Explored;
    }

    /// <summary>
    /// Paints the world map for the Rail Map board. The game's own map shader only works in the game's map window, so
    /// this draws the same information in a similar, slightly paler style. Has no game types, so it can run on a
    /// worker thread and in the tests.
    /// </summary>
    public static class TerrainImage
    {
        private const float SeaLevel = 30f;
        private const float DeepSea = 25f;
        private static readonly float[] Shallow = { 116f, 158f, 172f }, Deep = { 62f, 98f, 122f }, Unknown = { 196f, 184f, 160f };

        /// <param name="x0">Left edge of the picture in cells of the data. May lie outside the data.</param>
        /// <param name="step">Cells per pixel.</param>
        /// <returns>RGBA, row by row from the bottom.</returns>
        public static byte[] Paint(TerrainData data, float x0, float y0, float step, int width, int height)
        {
            var image = new byte[width * height * 4];
            var c = new float[3];
            for (int py = 0; py < height; py++)
            for (int px = 0; px < width; px++)
            {
                // Cell values sit in the middle of the cell.
                float x = x0 + (px + 0.5f) * step - 0.5f, y = y0 + (py + 0.5f) * step - 0.5f;
                Cell(data, x, y, c, out float seen);
                float paper = 0.97f + 0.03f * Noise(px / 3, py / 3);
                int at = (py * width + px) * 4;
                for (int k = 0; k < 3; k++)
                {
                    float v = (Unknown[k] + (c[k] - Unknown[k]) * seen) * paper;
                    image[at + k] = (byte)Math.Max(0f, Math.Min(255f, v));
                }
                image[at + 3] = 255;
            }
            return image;
        }

        private static void Cell(TerrainData d, float x, float y, float[] c, out float seen)
        {
            c[0] = c[1] = c[2] = seen = 0f;
            int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
            if (cx < -1 || cy < -1 || cx >= d.Width || cy >= d.Height) return;
            float fx = x - cx, fy = y - cy, ground = 0f, forest = 0f;
            for (int k = 0; k < 4; k++)
            {
                int ix = cx + (k & 1), iy = cy + (k >> 1);
                float w = ((k & 1) == 0 ? 1f - fx : fx) * ((k >> 1) == 0 ? 1f - fy : fy);
                if (ix < 0 || iy < 0 || ix >= d.Width || iy >= d.Height) continue;
                int i = iy * d.Width + ix;
                if (d.Explored[i]) seen += w;
                ground += d.Ground[i] * w;
                forest += d.Forest[i] / 255f * w;
                for (int b = 0; b < 3; b++) c[b] += d.Biome[i * 3 + b] * w;
            }
            // A crisp edge half way between seen and unseen cells.
            seen = Math.Max(0f, Math.Min(1f, (seen - 0.5f) * 4f + 0.5f));
            if (seen <= 0f) return;

            if (ground < SeaLevel)
            {
                float depth = Math.Min(1f, (SeaLevel - ground) / DeepSea);
                for (int b = 0; b < 3; b++) c[b] = Shallow[b] + (Deep[b] - Shallow[b]) * depth;
                return;
            }
            // Light from the north-west.
            float slope = At(d, cx + 1, cy) - At(d, cx - 1, cy) - At(d, cx, cy + 1) + At(d, cx, cy - 1);
            float light = 1f + Math.Max(-0.3f, Math.Min(0.3f, slope * 0.008f));
            float trees = forest * (Noise(cx * 2 + (fx > 0.5f ? 1 : 0), cy * 2 + (fy > 0.5f ? 1 : 0)) > 0.1f ? 0.8f : 1f);
            if (trees > 0f) light *= 1f - 0.14f * trees;
            float shore = ground < SeaLevel + 1.5f ? 0.72f : 1f;
            for (int b = 0; b < 3; b++) c[b] = (c[b] * 0.8f + 235f * 0.2f) * light * shore;
        }

        private static float At(TerrainData d, int x, int y)
        {
            x = Math.Max(0, Math.Min(d.Width - 1, x));
            y = Math.Max(0, Math.Min(d.Height - 1, y));
            return Math.Max(SeaLevel, d.Ground[y * d.Width + x]);
        }

        /// <summary>Fixed noise from -1 to 1.</summary>
        private static float Noise(int x, int y)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0xffff) / 32767.5f - 1f;
            }
        }
    }
}
