using GameBackendAPI.Extensions;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

namespace GameBackendAPI.RateLimiting
{
    public static class RateLimitingExtensions
    {
        public static void AddRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            // The multiplier is for load tests only and must stay 1 in production
            int multiplier = configuration.GetValue<int>("RateLimiting:Multiplier", 1);

            if (multiplier < 1)
            {
                throw new InvalidOperationException("RateLimiting:Multiplier must be at least 1");
            }

            services.AddRateLimiter(options => GetRateLimitingOptions(options, multiplier));
        }

        private static void GetRateLimitingOptions(RateLimiterOptions rateLimiterOptions, int multiplier)
        {
            rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            rateLimiterOptions.AddFixedWindowPolicy(RateLimitingPolicies.LoginPolicy, multiplier);
            rateLimiterOptions.AddFixedWindowPolicy(RateLimitingPolicies.AdminPolicy, multiplier);
            rateLimiterOptions.AddFixedWindowPolicy(RateLimitingPolicies.RegisterPolicy, multiplier);
            rateLimiterOptions.AddTokenBucketPolicy(RateLimitingPolicies.ScorePolicy, multiplier);

            rateLimiterOptions.OnRejected = OnRejected;
        }

        private static ValueTask OnRejected(OnRejectedContext context, CancellationToken token)
        {
            var loggerFactory = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger("GameBackendAPI.RateLimiting");

            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var metaData))
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(metaData.TotalSeconds)).ToString();
            }

            logger.LogWarning("Rate limit reached for method {Method} and path {Path}", context.HttpContext.Request.Method, context.HttpContext.Request.Path);

            return ValueTask.CompletedTask;
        }

        private static void AddFixedWindowPolicy(this RateLimiterOptions rateLimiterOptions, FixedWindowPolicy fixedWindowPolicy, int multiplier)
        {
            rateLimiterOptions.AddPolicy(fixedWindowPolicy.Name,
                ctx => RateLimitPartition.GetFixedWindowLimiter(
                   GetIpKey(ctx),
                    _ => new() { PermitLimit = fixedWindowPolicy.LimitPerWindow * multiplier, Window = TimeSpan.FromSeconds(fixedWindowPolicy.WindowSizeInSeconds), QueueLimit = 0 }));

        }

        private static void AddTokenBucketPolicy(this RateLimiterOptions rateLimiterOptions, TokenBucketPolicy tokenBucketPolicy, int multiplier)
        {
            rateLimiterOptions.AddPolicy(tokenBucketPolicy.Name,
                ctx => RateLimitPartition.GetTokenBucketLimiter(
                    GetUserKey(ctx),
                    _ => new() { TokensPerPeriod = tokenBucketPolicy.TokensPerRefill * multiplier, ReplenishmentPeriod = TimeSpan.FromSeconds(tokenBucketPolicy.TokenRefillPeriodInSeconds), TokenLimit = tokenBucketPolicy.BucketSize * multiplier, QueueLimit = 0 }
                    ));
        }

        private static string GetIpKey(HttpContext ctx)
        {
            var ip = ctx.Connection.RemoteIpAddress;

            if (ip != null)
            {
                return "ip:" + ip.ToString();
            }

            return "ip:unknown";
        }

        private static string GetUserKey(HttpContext ctx)
        {
            var id = ctx.User.GetIntId().ToString();

            if (String.IsNullOrEmpty(id))
            {
                return GetIpKey(ctx);
            }

            return "user:" + id;
        }
    }
}
