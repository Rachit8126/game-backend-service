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

        private static async Task<IResult> SubmitScore(ScoreRequestDTO scoreRequestDTO, DatabaseContext db, ClaimsPrincipal user, IConnectionMultiplexer connectionMultiplexer, ILoggerFactory loggerFactory)
        {
            var logger = loggerFactory.CreateLogger(typeof(ScoreEndpoints));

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

                logger.LogInformation("Score submitted for Player {PlayerId}, with score = {Score} and ID = {ScoreId}", playerId.Value, scoreEntity.Score, scoreEntity.Id);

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
                logger.LogWarning(e, "Connection to Redis Failed! with player ID {PlayerId} score ID {ScoreId} and score {Score}", scoreEntity.PlayerId, scoreEntity.Id, scoreEntity.Score);
            }
            catch (RedisTimeoutException e)
            {
                logger.LogWarning(e, "Redis update failed due to timeout! with player ID {PlayerId} score ID {ScoreId} and score {Score}", scoreEntity.PlayerId, scoreEntity.Id, scoreEntity.Score);
            }
        }
    }
}
