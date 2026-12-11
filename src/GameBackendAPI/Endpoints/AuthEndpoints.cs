using GameBackendAPI.Data;
using GameBackendAPI.DTOs.Authentication;
using GameBackendAPI.RateLimiting;
using GameBackendAPI.Security.Authentication;
using GameBackendAPI.Security.Hashing;
using GameBackendAPI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameBackendAPI.Endpoints
{
    public static class AuthEndpoints
    {
        public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
        {
            var mapGroup = app.MapGroup("/auth");

            mapGroup.MapPost("/login", Login)
                .RequireRateLimiting(RateLimitingPolicies.LoginPolicy.Name)
                .Produces<LoginResponseDTO>()
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status429TooManyRequests)
                .ProducesValidationProblem()
                .WithSummary("Login users");
        }

        private static async Task<IResult> Login(LoginRequestDTO loginRequestDTO, DatabaseContext db, ICustomPasswordHasher passwordHasher, IAuthTokenService authTokenService, IOptions<AuthSettings> authSettings, ILoggerFactory loggerFactory)
        {
            var logger = loggerFactory.CreateLogger(typeof(AuthEndpoints));

            var player = await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Email == loginRequestDTO.Email);

            bool isValid = passwordHasher.Verify(loginRequestDTO.Password, player?.HashedPassword);

            if (!isValid || player == null)
            {
                logger.LogWarning("Login failed with ID {PlayerId}!", player?.Id);

                return Results.Problem(statusCode: 401, title: "Login Failed", detail: "Invalid email or password");
            }

            string token = authTokenService.CreateToken(player);

            LoginResponseDTO loginResponseDTO = new()
            {
                Token = token,
                TokenType = "Bearer",
                ExpiryInSeconds = authSettings.Value.LifeTimeInSeconds
            };

            return Results.Ok(loginResponseDTO);
        }
    }
}
