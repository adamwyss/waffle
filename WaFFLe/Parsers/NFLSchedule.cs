using System;

namespace WaFFL.Evaluation.Parsers
{
    public class NflSchedule
    {
        private static readonly DateTime SeasonStartBaseline = new DateTime(2026, 9, 8);
        private const int TotalRegularSeasonWeeks = 18;

        public int GetCurrentNflWeek()
        {
            return GetNflWeekForDate(DateTime.Now);
        }

        public int GetNflWeekForDate(DateTime targetDate)
        {
            if (targetDate.Date < SeasonStartBaseline)
            {
                return 0; // Preseason / Offseason
            }

            TimeSpan timePassed = targetDate.Date - SeasonStartBaseline;

            int currentWeek = (timePassed.Days / 7) + 1;

            if (currentWeek > TotalRegularSeasonWeeks)
            {
                return 19;
            }

            return currentWeek;
        }
    }

}
