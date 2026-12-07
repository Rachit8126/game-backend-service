using GameBackendAPI.DTOs.Leaderboard;
using GameBackendAPI.DTOs.Scores;
using GameBackendAPI.Tests.Core;
using GameBackendAPI.Tests.Helpers;
using System.Net;
using System.Net.Http.Json;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class AdminRebuildTests(ApiFactory factory) : IAsyncLifetime
    {
        private static async Task<RebuiltResponseDTO> RebuildLeaderboard(HttpClient client)
        {
            HttpRequestMessage rebuildRequest = new(HttpMethod.Post, "/admin/leaderboards/rebuild");

            rebuildRequest.Headers.Add("X-Admin-Key", ApiFactory.ApiKey);

            var rebuildResponse = await client.SendAsync(rebuildRequest);

            Assert.Equal(HttpStatusCode.OK, rebuildResponse.StatusCode);

            var rebuildResponseDto = await rebuildResponse.Content.ReadFromJsonAsync<RebuiltResponseDTO>();

            Assert.NotNull(rebuildResponseDto);

            return rebuildResponseDto;
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }

        public async Task InitializeAsync()
        {
            await DatabaseHelper.ClearDatabase(factory);
            await RedisHelper.ClearRedis(factory);
        }

        [Fact]
        public async Task Leaderboard_Restores_After_Wipe()
        {
            (var client_1, var registrationRequest_1) = await AuthHelper.GetAuthenticatedClient(factory);
            (var client_2, var registrationRequest_2) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreLower = new() { Score = 200 };
            ScoreRequestDTO scoreHigher = new() { Score = 400 };

            var response_1 = await client_1.PostAsJsonAsync("/scores", scoreLower);

            Assert.Equal(HttpStatusCode.Created, response_1.StatusCode);

            var response_2 = await client_2.PostAsJsonAsync("/scores", scoreHigher);

            Assert.Equal(HttpStatusCode.Created, response_2.StatusCode);

            await RedisHelper.ClearRedis(factory);

            var clientRankResponse_1 = await client_1.GetAsync("/leaderboards/global/me");
            var clientRank_1 = await clientRankResponse_1.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(clientRank_1);
            Assert.Null(clientRank_1.Rank);
            Assert.Null(clientRank_1.Score);

            var globalLeaderboardResponse = await client_1.GetAsync("/leaderboards/global");
            var globalLeaderboard = await globalLeaderboardResponse.Content.ReadFromJsonAsync<LeaderboardPageDTO>();

            Assert.NotNull(globalLeaderboard);
            Assert.Empty(globalLeaderboard.Entries);
            Assert.Equal(0, globalLeaderboard.Total);

            var rebuiltReponse = await RebuildLeaderboard(client_1);

            Assert.Equal(2, rebuiltReponse.GlobalChangeCount);

            var globalLeaderboardResponseRebuilt = await client_1.GetAsync("/leaderboards/global");
            var globalLeaderboardRebuilt = await globalLeaderboardResponseRebuilt.Content.ReadFromJsonAsync<LeaderboardPageDTO>();

            Assert.NotNull(globalLeaderboardRebuilt);
            Assert.Equal(2, globalLeaderboardRebuilt.Entries.Count);
            Assert.Equal(2, globalLeaderboardRebuilt.Total);

            Assert.Equal(scoreLower.Score, globalLeaderboardRebuilt.Entries[1].Score);
            Assert.Equal(registrationRequest_1.Username, globalLeaderboardRebuilt.Entries[1].Username);
            Assert.Equal(2, globalLeaderboardRebuilt.Entries[1].Rank);

            Assert.Equal(scoreHigher.Score, globalLeaderboardRebuilt.Entries[0].Score);
            Assert.Equal(registrationRequest_2.Username, globalLeaderboardRebuilt.Entries[0].Username);
            Assert.Equal(1, globalLeaderboardRebuilt.Entries[0].Rank);
        }

        [Fact]
        public async Task Leaderboard_Keeps_Best()
        {
            (var client, var _) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO score_1 = new() { Score = 400 };
            ScoreRequestDTO score_2 = new() { Score = 200 };

            var response_1 = await client.PostAsJsonAsync("/scores", score_1);
            Assert.Equal(HttpStatusCode.Created, response_1.StatusCode);

            var response_2 = await client.PostAsJsonAsync("/scores", score_2);
            Assert.Equal(HttpStatusCode.Created, response_2.StatusCode);

            var clientRankResponse_1 = await client.GetAsync("/leaderboards/global/me");
            var clientRank_1 = await clientRankResponse_1.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(clientRank_1);
            Assert.Equal(score_1.Score, clientRank_1.Score);

            await RedisHelper.ClearRedis(factory);

            var clientRankResponseAfterClear = await client.GetAsync("/leaderboards/global/me");
            var clientRankAfterClear = await clientRankResponseAfterClear.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(clientRankAfterClear);
            Assert.Null(clientRankAfterClear.Rank);
            Assert.Null(clientRankAfterClear.Score);

            await RebuildLeaderboard(client);

            var clientRankResponse_2 = await client.GetAsync("/leaderboards/global/me");
            var clientRank_2 = await clientRankResponse_2.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(clientRank_2);
            Assert.Equal(score_1.Score, clientRank_2.Score);
        }

        [Fact]
        public async Task No_Key_Returns401()
        {
            var client = factory.CreateClient();

            HttpRequestMessage rebuildRequest = new(HttpMethod.Post, "/admin/leaderboards/rebuild");

            var rebuildResponse = await client.SendAsync(rebuildRequest);

            Assert.Equal(HttpStatusCode.Unauthorized, rebuildResponse.StatusCode);
        }

        [Fact]
        public async Task Wrong_Key_Returns401()
        {
            var client = factory.CreateClient();

            HttpRequestMessage rebuildRequest = new(HttpMethod.Post, "/admin/leaderboards/rebuild");

            rebuildRequest.Headers.Add("X-Admin-Key", "wrong-admin-key1");

            var rebuildResponse = await client.SendAsync(rebuildRequest);

            Assert.Equal(HttpStatusCode.Unauthorized, rebuildResponse.StatusCode);
        }
    }
}
