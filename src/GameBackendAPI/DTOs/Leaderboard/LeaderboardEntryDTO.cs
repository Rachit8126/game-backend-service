namespace GameBackendAPI.DTOs.Leaderboard
{
    public record LeaderboardEntryDTO
    {
        public required int PlayerId { get; init; }
        public required int Score { get; init; }
        public required long Rank { get; init; }
        public required string Username { get; init; }
    }
}
