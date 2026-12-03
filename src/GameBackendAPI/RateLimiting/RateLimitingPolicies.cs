namespace GameBackendAPI.RateLimiting
{
    public static class RateLimitingPolicies
    {
        public static readonly FixedWindowPolicy LoginPolicy = new("Login", 60, 10);
        public static readonly FixedWindowPolicy RegisterPolicy = new("Register", 3600, 5);
        public static readonly FixedWindowPolicy AdminPolicy = new("Admin", 60, 3);
        public static readonly TokenBucketPolicy ScorePolicy = new("Score", 10, 1, 2);
    }

    public record FixedWindowPolicy(string Name, int WindowSizeInSeconds, int LimitPerWindow);

    public record TokenBucketPolicy(string Name, int BucketSize, int TokensPerRefill, int TokenRefillPeriodInSeconds);
}
