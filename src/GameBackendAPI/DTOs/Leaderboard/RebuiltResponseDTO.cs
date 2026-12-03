namespace GameBackendAPI.DTOs.Leaderboard
{
    public record RebuiltResponseDTO()
    {
        public long GlobalChangeCount { get; init; }
        public long WeeklyChangeCount { get; init; }
    }
}
