namespace GameBackendAPI.DTOs.Leaderboard
{
    public record LeaderboardSelfRankDTO
    {
        public required long? Rank { get; init; }
        public required int? Score { get; init; }
    }
}
