using System.Globalization;

namespace GameBackendAPI.Helper
{
    public static class Leaderboard
    {
        public const string GLOBAL_KEY = "leaderboard:global";

        public static string GetWeeklyKey(DateTimeOffset dateTimeOffset)
        {
            DateTime dateTime = dateTimeOffset.UtcDateTime;

            int week = ISOWeek.GetWeekOfYear(dateTime);
            int year = ISOWeek.GetYear(dateTime);

            return $"leaderboard:weekly:{year}-W{week:D2}";
        }

        public static DateTime GetExpiry(DateTimeOffset dateTimeOffset)
        {
            DateTime dateTime = dateTimeOffset.UtcDateTime;

            int week = ISOWeek.GetWeekOfYear(dateTime);
            int year = ISOWeek.GetYear(dateTime);

            DateTime expiryDateTime = ISOWeek.ToDateTime(year, week, DayOfWeek.Monday);

            return DateTime.SpecifyKind(expiryDateTime.AddDays(14), DateTimeKind.Utc);
        }
    }
}
