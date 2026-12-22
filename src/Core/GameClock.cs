using System;

namespace RuneRailsMetroMap.Core
{
    public static class GameClock
    {
        /// <summary>Time of day as "2:05 PM". The day fraction is 0 at midnight and 0.5 at noon.</summary>
        public static string Format(float dayFraction)
        {
            int minutes = (int)Math.Floor((dayFraction - Math.Floor(dayFraction)) * 1440.0) % 1440;
            int hour = minutes / 60 % 12;
            return (hour == 0 ? 12 : hour) + ":" + (minutes % 60).ToString("00") + (minutes < 720 ? " AM" : " PM");
        }
    }
}
