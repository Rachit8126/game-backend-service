using GameBackendAPI.Helper;
using GameBackendAPI.Tests.Core;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace GameBackendAPI.Tests.Helpers
{
    internal class RedisHelper
    {
        internal static async Task ClearRedis(ApiFactory factory)
        {
            var connectionMultiplexer = factory.Services.GetRequiredService<IConnectionMultiplexer>();
            var redisDatabase = connectionMultiplexer.GetDatabase();

            await redisDatabase.KeyDeleteAsync(Leaderboard.GLOBAL_KEY);
            await redisDatabase.KeyDeleteAsync(Leaderboard.GetWeeklyKey(DateTime.UtcNow));
        }
    }
}
