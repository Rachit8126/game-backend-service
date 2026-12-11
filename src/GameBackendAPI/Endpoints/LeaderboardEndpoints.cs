using GameBackendAPI.Data;
using GameBackendAPI.DTOs.Leaderboard;
using GameBackendAPI.Extensions;
using GameBackendAPI.Helper;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace GameBackendAPI.Endpoints
{
    public static class LeaderboardEndpoints
    {
        public static void MapLeaderboardEndpoints(this IEndpointRouteBuilder app)
        {
            var mapGroup = app.MapGroup("/leaderboards").RequireAuthorization();

            mapGroup.MapGet("/global", GetGlobalLeaderboard)
                .Produces<LeaderboardPageDTO>()
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .ProducesValidationProblem()
                .WithSummary("Get the global leaderboard with desired page and size");

            mapGroup.MapGet("/weekly", GetWeeklyLeaderboard)
                .Produces<LeaderboardPageDTO>()
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .ProducesValidationProblem()
                .WithSummary("Get the current weekly leaderboard with desired page and size");

            mapGroup.MapGet("/global/me", GetGlobalRank)
                .Produces<LeaderboardSelfRankDTO>()
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .WithSummary("Get the current global leaderboard rank");

            mapGroup.MapGet("/weekly/me", GetWeeklyRank)
                .Produces<LeaderboardSelfRankDTO>()
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
                .WithSummary("Get the current weekly leaderboard rank");
        }

        private static async Task<IResult> GetWeeklyRank(IConnectionMultiplexer connectionMultiplexer, ClaimsPrincipal user, ILoggerFactory loggerFactory)
        {
            var logger = loggerFactory.CreateLogger(typeof(LeaderboardEndpoints));

            int? playerId = user.GetIntId();

            if (playerId == null)
            {
                return Results.Unauthorized();
            }

            var rankDTO = await GetLeaderboardRank(Leaderboard.GetWeeklyKey(DateTimeOffset.UtcNow), playerId.Value, connectionMultiplexer, logger);

            if (rankDTO == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(rankDTO);
        }

        private static async Task<IResult> GetGlobalRank(IConnectionMultiplexer connectionMultiplexer, ClaimsPrincipal user, ILoggerFactory loggerFactory)
        {
            var logger = loggerFactory.CreateLogger(typeof(LeaderboardEndpoints));

            int? playerId = user.GetIntId();

            if (playerId == null)
            {
                return Results.Unauthorized();
            }

            var rankDTO = await GetLeaderboardRank(Leaderboard.GLOBAL_KEY, playerId.Value, connectionMultiplexer, logger);

            if (rankDTO == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(rankDTO);
        }

        private static async Task<IResult> GetWeeklyLeaderboard(IConnectionMultiplexer connectionMultiplexer, DatabaseContext databaseContext, ILoggerFactory loggerFactory, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20)
        {
            var logger = loggerFactory.CreateLogger(typeof(LeaderboardEndpoints));

            var leaderboardPageDTO = await GetLeaderboardPage(Leaderboard.GetWeeklyKey(DateTimeOffset.UtcNow), connectionMultiplexer, databaseContext, logger, page, pageSize);

            if (leaderboardPageDTO == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(leaderboardPageDTO);
        }

        private static async Task<IResult> GetGlobalLeaderboard(IConnectionMultiplexer connectionMultiplexer, DatabaseContext databaseContext, ILoggerFactory loggerFactory, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20)
        {
            var logger = loggerFactory.CreateLogger(typeof(LeaderboardEndpoints));

            var leaderboardPageDTO = await GetLeaderboardPage(Leaderboard.GLOBAL_KEY, connectionMultiplexer, databaseContext, logger, page, pageSize);

            if (leaderboardPageDTO == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(leaderboardPageDTO);
        }

        private static async Task<LeaderboardPageDTO?> GetLeaderboardPage(string key, IConnectionMultiplexer connectionMultiplexer, DatabaseContext databaseContext, ILogger logger, int page, int pageSize)
        {
            long startPosition = (long)(page - 1) * pageSize;
            long endPosition = startPosition + pageSize - 1;

            try
            {
                var result = await connectionMultiplexer.GetDatabase().SortedSetRangeByRankWithScoresAsync(key, startPosition, endPosition, Order.Descending);
                var total = await connectionMultiplexer.GetDatabase().SortedSetLengthAsync(key);

                LeaderboardPageDTO leaderboardPageDTO = new()
                {
                    Page = page,
                    PageSize = pageSize,
                    Total = total,
                    Entries = []
                };

                if (result.Length == 0)
                {
                    return leaderboardPageDTO;
                }

                List<int> ids = [.. result.Select(p => (int)p.Element)];

                Dictionary<int, string> usernameByIdDict = await databaseContext.Players.AsNoTracking()
                    .Where(p => ids.Contains(p.Id))
                    .Select(p => new { p.Id, p.Username })
                    .ToDictionaryAsync(p => p.Id, p => p.Username);

                for (int i = 0; i < result.Length; i++)
                {
                    long rank = startPosition + i + 1;
                    int id = (int)result[i].Element;
                    int score = (int)result[i].Score;

                    if (!usernameByIdDict.TryGetValue(id, out string? username))
                    {
                        logger.LogWarning("Failed to find player in database with id {PlayerId} in leaderboard with key {Key}", id, key);
                        continue;
                    }

                    LeaderboardEntryDTO entry = new()
                    {
                        PlayerId = id,
                        Rank = rank,
                        Score = score,
                        Username = username
                    };

                    leaderboardPageDTO.Entries.Add(entry);
                }

                return leaderboardPageDTO;
            }
            catch (RedisException ex)
            {
                logger.LogError(ex, "Getting leaderboard failed with values key: {Key}, page:{Page} and page size:{PageSize}", key, page, pageSize);
                return null;
            }
            catch (RedisTimeoutException ex)
            {
                logger.LogError(ex, "Connection to redis timed out with values key: {Key}, page:{Page} and page size:{PageSize}", key, page, pageSize);
                return null;
            }
        }

        private static async Task<LeaderboardSelfRankDTO?> GetLeaderboardRank(string key, int playerId, IConnectionMultiplexer connectionMultiplexer, ILogger logger)
        {
            try
            {
                var rank = await connectionMultiplexer.GetDatabase().SortedSetRankAsync(key, playerId, Order.Descending);
                var score = await connectionMultiplexer.GetDatabase().SortedSetScoreAsync(key, playerId);

                LeaderboardSelfRankDTO leaderboardSelfRankDTO = new()
                {
                    Rank = rank + 1,
                    Score = (int?)score
                };

                return leaderboardSelfRankDTO;
            }
            catch (RedisException ex)
            {
                logger.LogError(ex, "Getting rank failed with values playerId:{PlayerId} and key:{Key}", playerId, key);
                return null;
            }
            catch (RedisTimeoutException ex)
            {
                logger.LogError(ex, "Connection to redis timed out with values playerId:{PlayerId} and key:{Key}", playerId, key);
                return null;
            }
        }
    }
}
