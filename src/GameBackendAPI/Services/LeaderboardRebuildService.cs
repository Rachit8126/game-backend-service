using GameBackendAPI.Data;
using GameBackendAPI.Entities;
using GameBackendAPI.Helper;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.Globalization;

namespace GameBackendAPI.Services
{
    public class LeaderboardRebuildService(IConnectionMultiplexer connectionMultiplexer, DatabaseContext databaseContext, ILogger<LeaderboardRebuildService> logger)
    {
        private async Task<long> RebuildAsync(string key, IQueryable<ScoreEntity> scoreEntities, DateTime? expiryTime)
        {
            string tempKey = key + ":rebuild:" + Guid.NewGuid();

            var redisDatabase = connectionMultiplexer.GetDatabase();

            List<SortedSetEntry> sortedSetEntries = [];
            long counter = 0;
            const long ChunkSize = 1000;

            var query = scoreEntities.AsNoTracking()
                .GroupBy(p => p.PlayerId)
                .Select(p => new { id = p.Key, score = p.Max(o => o.Score) })
                .AsAsyncEnumerable();

            try
            {
                await foreach (var row in query)
                {
                    sortedSetEntries.Add(new(row.id, row.score));

                    if (sortedSetEntries.Count == ChunkSize)
                    {
                        counter += sortedSetEntries.Count;
                        await FlushAsync(sortedSetEntries, tempKey, redisDatabase);
                    }
                }

                if (sortedSetEntries.Count > 0)
                {
                    counter += sortedSetEntries.Count;
                    await FlushAsync(sortedSetEntries, tempKey, redisDatabase);
                }

                if (counter == 0)
                {
                    await redisDatabase.KeyDeleteAsync(key);
                    return 0;
                }

                if (expiryTime != null)
                {
                    await redisDatabase.KeyExpireAsync(tempKey, expiryTime);
                }

                await redisDatabase.KeyRenameAsync(tempKey, key);

                logger.LogInformation("Leaderboard rebuilt with key {Key}", key);

                return counter;
            }
            finally
            {
                await redisDatabase.KeyDeleteAsync(tempKey);
            }
        }

        private static async Task FlushAsync(List<SortedSetEntry> sortedSetEntries, string key, IDatabase redisDatabase)
        {
            await redisDatabase.SortedSetAddAsync(key, [.. sortedSetEntries]);

            sortedSetEntries.Clear();
        }

        public async Task<(long GlobalCount, long WeeklyCount)> RebuildLeaderboardAsync()
        {
            long globalCount = await RebuildAsync(Leaderboard.GLOBAL_KEY, databaseContext.Scores, null);

            DateTime now = DateTime.UtcNow;

            DateTime start = ISOWeek.ToDateTime(ISOWeek.GetYear(now), ISOWeek.GetWeekOfYear(now), DayOfWeek.Monday);
            DateTime end = start.AddDays(7);

            start = DateTime.SpecifyKind(start, DateTimeKind.Utc);
            end = DateTime.SpecifyKind(end, DateTimeKind.Utc);

            IQueryable<ScoreEntity> scoreEntries = databaseContext.Scores.Where(p => p.SubmissionTime >= start && p.SubmissionTime < end);

            long weeklyCount = await RebuildAsync(Leaderboard.GetWeeklyKey(now), scoreEntries, Leaderboard.GetExpiry(now));

            return (GlobalCount: globalCount, WeeklyCount: weeklyCount);
        }
    }
}
