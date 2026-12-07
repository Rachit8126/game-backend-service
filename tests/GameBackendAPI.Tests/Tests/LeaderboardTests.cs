using GameBackendAPI.Helper;
using System.Globalization;

namespace GameBackendAPI.Tests.Tests
{
    public class LeaderboardTests
    {
        [Theory, InlineData("2026-11-29T23:59:59Z", "leaderboard:weekly:2026-W48", "2026-12-07T00:00:00Z")
               , InlineData("2026-11-30T00:00:00Z", "leaderboard:weekly:2026-W49", "2026-12-14T00:00:00Z")
               , InlineData("2027-01-01T12:00:00Z", "leaderboard:weekly:2026-W53", "2027-01-11T00:00:00Z")
               , InlineData("2027-01-04T00:00:00Z", "leaderboard:weekly:2027-W01", "2027-01-18T00:00:00Z")
               , InlineData("2026-11-30T02:00:00+05:30", "leaderboard:weekly:2026-W48", "2026-12-07T00:00:00Z")]
        public void TestWeeklyKey(string inputTime, string expectedKey, string expectedExpiry)
        {
            DateTimeOffset inputDate = DateTimeOffset.Parse(inputTime, CultureInfo.InvariantCulture);
            DateTime expectedExpiryDate = DateTimeOffset.Parse(expectedExpiry, CultureInfo.InvariantCulture).UtcDateTime;

            string weeklyKey = Leaderboard.GetWeeklyKey(inputDate);
            DateTime expiry = Leaderboard.GetExpiry(inputDate);

            Assert.Equal(expectedExpiryDate, expiry);
            Assert.Equal(expectedKey, weeklyKey);
            Assert.Equal(DateTimeKind.Utc, expiry.Kind);
        }
    }
}
