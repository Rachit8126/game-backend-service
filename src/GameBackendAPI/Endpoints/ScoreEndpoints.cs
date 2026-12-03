using GameBackendAPI.Data;
using GameBackendAPI.DTOs.Scores;
using GameBackendAPI.Entities;
using GameBackendAPI.Extensions;
using GameBackendAPI.Helper;
using GameBackendAPI.Mappings;
using GameBackendAPI.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.Security.Claims;

namespace GameBackendAPI.Endpoints
{
    public static class ScoreEndpoints
    {
        public static void MapScoreEndpoints(this IEndpointRouteBuilder app)
        {
            var mapGroup = app.MapGroup("/scores")
                .RequireAuthorization();

            mapGroup.MapPost("/", SubmitScore)
                .RequireRateLimiting(RateLimitingPolicies.ScorePolicy.Name)
                .Produces<ScoreResponseDTO>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesValidationProblem()
                .WithSummary("Submit Score");
        }

        private static async Task<IResult> SubmitScore(ScoreRequestDTO scoreRequestDTO, DatabaseContext db, ClaimsPrincipal user, IConnectionMultiplexer connectionMultiplexer, ILogger<Program> logger)
        {
            int? playerId = user.GetIntId();

            if (playerId == null)
            {
                return Results.Unauthorized();
            }

            if (scoreRequestDTO.Score == null)
            {
                return Results.BadRequest();
            }

            ScoreEntity scoreEntity = new()
            {
                PlayerId = playerId.Value,
                Score = scoreRequestDTO.Score.Value,
            };

            db.Scores.Add(scoreEntity);

            try
            {
                await db.SaveChangesAsync();

                await AddToRedis(scoreEntity, connectionMultiplexer, logger);

                ScoreResponseDTO scoreResponseDTO = scoreEntity.ToResponseDTO();

                return Results.Created("", scoreResponseDTO);
            }
            catch (DbUpdateException ex) when (ex.IsForeignKeyViolationException())
            {
                return Results.NotFound();
            }
        }

        private static async Task AddToRedis(ScoreEntity scoreEntity, IConnectionMultiplexer connectionMultiplexer, ILogger logger)
        {
            try
            {
                var batch = connectionMultiplexer.GetDatabase().CreateBatch();

                string weeklyKey = Leaderboard.GetWeeklyKey(scoreEntity.SubmissionTime);

                var addGlobalTask = batch.SortedSetAddAsync(Leaderboard.GLOBAL_KEY, scoreEntity.PlayerId, scoreEntity.Score, SortedSetWhen.GreaterThan);
                var addWeeklyTask = batch.SortedSetAddAsync(weeklyKey, scoreEntity.PlayerId, scoreEntity.Score, SortedSetWhen.GreaterThan);
                var keyExpireTask = batch.KeyExpireAsync(weeklyKey, Leaderboard.GetExpiry(scoreEntity.SubmissionTime));

                batch.Execute();

                await Task.WhenAll(addGlobalTask, addWeeklyTask, keyExpireTask);
            }
            catch (RedisException e)
            {
                logger.LogError(e, "Connection to Redis Failed! {PlayerID} {ScoreID}", scoreEntity.PlayerId, scoreEntity.Id);
            }
            catch (RedisTimeoutException e)
            {
                logger.LogError(e, "Redis update failed due to timeout! {PlayerID} {ScoreID}", scoreEntity.PlayerId, scoreEntity.Id);
            }
        }
    }
}
