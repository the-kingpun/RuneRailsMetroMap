using System;

namespace RuneRailsMetroMap.Core
{
    /// <summary>
    /// How a train slows down to a stop and gets going again. The speed follows the distance, not the time, so the train
    /// always stands exactly where it should, however long the way is.
    /// </summary>
    public static class BrakeCurve
    {
        /// <summary>0.5 is even braking. A little more lets the train roll out gently.</summary>
        private const double Shape = 0.6;
        /// <summary>In metres per second. Without it a train would never get away, nor arrive.</summary>
        public const float Slowest = 0.25f;

        /// <summary>The speed at a distance from the standstill, on a way that has full speed at its other end.</summary>
        public static float Speed(float full, float distance, float way)
        {
            if (distance >= way) return full;
            float speed = full * (float)Math.Pow(Math.Max(0f, distance) / way, Shape);
            return Math.Min(full, Math.Max(Slowest, speed));
        }
    }
}
