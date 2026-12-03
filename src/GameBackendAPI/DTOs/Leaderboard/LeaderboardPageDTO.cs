namespace GameBackendAPI.DTOs.Leaderboard
{
    public record LeaderboardPageDTO
    {
        public required int Page { get; init; }
        public required int PageSize { get; init; }
        public required long Total { get; init; }
        public required List<LeaderboardEntryDTO> Entries { get; init; }
    }
}
