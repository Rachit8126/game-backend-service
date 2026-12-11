using GameBackendAPI.DTOs.Leaderboard;
using GameBackendAPI.RateLimiting;
using GameBackendAPI.Security.Admin;
using GameBackendAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System.Security.Cryptography;
using System.Text;

namespace GameBackendAPI.Endpoints
{
    public static class AdminEndpoints
    {
        public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/admin/leaderboards");

            group.MapPost("/rebuild", RebuildLeaderboard)
                .RequireRateLimiting(RateLimitingPolicies.AdminPolicy.Name)
                .ExcludeFromDescription();
        }

        private static async Task<IResult> RebuildLeaderboard([FromHeader(Name = "X-Admin-Key")] string? adminKey, IOptions<AdminSettings> adminOptions, LeaderboardRebuildService leaderboardRebuildService, ILoggerFactory loggerFactory)
        {
            var logger = loggerFactory.CreateLogger(typeof(AdminEndpoints));

            if (String.IsNullOrEmpty(adminKey))
            {
                logger.LogWarning("Admin Key missing!");
                return Results.Unauthorized();
            }

            var adminKeyBytes = Encoding.UTF8.GetBytes(adminKey);
            var actualAdminKeyBytes = Encoding.UTF8.GetBytes(adminOptions.Value.ApiKey);

            bool isValidAuth = CryptographicOperations.FixedTimeEquals(adminKeyBytes, actualAdminKeyBytes);

            if (!isValidAuth)
            {
                logger.LogWarning("Admin Key invalid!");
                return Results.Unauthorized();
            }

            try
            {
                (long globalCount, long weeklyCount) = await leaderboardRebuildService.RebuildLeaderboardAsync();

                RebuiltResponseDTO rebuiltResponseDTO = new()
                {
                    GlobalChangeCount = globalCount,
                    WeeklyChangeCount = weeklyCount
                };

                return Results.Ok(rebuiltResponseDTO);
            }
            catch (RedisException ex)
            {
                logger.LogError(ex, "Unable to rebuild");
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (RedisTimeoutException ex)
            {
                logger.LogError(ex, "Connection to redis timed out!");
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
