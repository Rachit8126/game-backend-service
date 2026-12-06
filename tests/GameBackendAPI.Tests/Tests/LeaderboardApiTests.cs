using GameBackendAPI.DTOs.Leaderboard;
using GameBackendAPI.DTOs.Scores;
using GameBackendAPI.Helper;
using GameBackendAPI.Tests.Core;
using GameBackendAPI.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using System.Net;
using System.Net.Http.Json;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class LeaderboardApiTests(ApiFactory factory) : IAsyncLifetime
    {
        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }

        public async Task InitializeAsync()
        {
            var connectionMultiplexer = factory.Services.GetRequiredService<IConnectionMultiplexer>();
            var database = connectionMultiplexer.GetDatabase();

            await database.KeyDeleteAsync(Leaderboard.GLOBAL_KEY);
            await database.KeyDeleteAsync(Leaderboard.GetWeeklyKey(DateTime.UtcNow));
        }

        [Fact]
        public async Task Valid_Score_Submit_Returns201()
        {
            (var client, var _) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 500
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);
            var scoreResponseDto = await response.Content.ReadFromJsonAsync<ScoreResponseDTO>();

            Assert.NotNull(scoreResponseDto);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal(scoreRequestDTO.Score, scoreResponseDto.Score);
        }

        [Fact]
        public async Task Lower_Score_Does_Not_Replace_Higher()
        {
            (var client, var _) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 500
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            ScoreRequestDTO lowerScoreRequestDto = scoreRequestDTO with { Score = 100 };
            var lowerScoreResponse = await client.PostAsJsonAsync("/scores", lowerScoreRequestDto);
            Assert.Equal(HttpStatusCode.Created, lowerScoreResponse.StatusCode);

            var leaderboardResponse = await client.GetAsync("/leaderboards/global/me");
            var leaderBoardResponseDto = await leaderboardResponse.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(leaderBoardResponseDto);

            Assert.Equal(scoreRequestDTO.Score, leaderBoardResponseDto.Score);
        }

        [Fact]
        public async Task Higher_Score_Replace_Lower()
        {
            (var client, var _) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 100
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            ScoreRequestDTO higherScoreRequestDto = scoreRequestDTO with { Score = 500 };
            var higherScoreResponse = await client.PostAsJsonAsync("/scores", higherScoreRequestDto);
            Assert.Equal(HttpStatusCode.Created, higherScoreResponse.StatusCode);

            var leaderboardResponse = await client.GetAsync("/leaderboards/global/me");
            var leaderBoardResponseDto = await leaderboardResponse.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(leaderBoardResponseDto);

            Assert.Equal(higherScoreRequestDto.Score, leaderBoardResponseDto.Score);
        }

        [Fact]
        public async Task Ranks_Are_Ordered()
        {
            (var client_1, var registrationRequestDTO_1) = await AuthHelper.GetAuthenticatedClient(factory);
            ScoreRequestDTO playerScoreRequestDTO_1 = new()
            {
                Score = 100
            };
            var scoreSubmit_1 = await client_1.PostAsJsonAsync("/scores", playerScoreRequestDTO_1);

            Assert.Equal(HttpStatusCode.Created, scoreSubmit_1.StatusCode);

            (var client_2, var registrationRequestDTO_2) = await AuthHelper.GetAuthenticatedClient(factory);
            ScoreRequestDTO playerScoreRequestDTO_2 = new()
            {
                Score = 500
            };
            var scoreSubmit_2 = await client_2.PostAsJsonAsync("/scores", playerScoreRequestDTO_2);

            Assert.Equal(HttpStatusCode.Created, scoreSubmit_2.StatusCode);

            (var client_3, var registrationRequestDTO_3) = await AuthHelper.GetAuthenticatedClient(factory);
            ScoreRequestDTO playerScoreRequestDTO_3 = new()
            {
                Score = 250
            };
            var scoreSubmit_3 = await client_3.PostAsJsonAsync("/scores", playerScoreRequestDTO_3);

            Assert.Equal(HttpStatusCode.Created, scoreSubmit_3.StatusCode);

            var leaderboardResponse = await client_3.GetAsync("/leaderboards/global");

            Assert.Equal(HttpStatusCode.OK, leaderboardResponse.StatusCode);

            var leaderboardPageDto = await leaderboardResponse.Content.ReadFromJsonAsync<LeaderboardPageDTO>();

            Assert.NotNull(leaderboardPageDto);

            Assert.Equal(3, leaderboardPageDto.Total);
            Assert.Equal(3, leaderboardPageDto.Entries.Count);

            Assert.Equal(1, leaderboardPageDto.Entries[0].Rank);
            Assert.Equal(registrationRequestDTO_2.Username, leaderboardPageDto.Entries[0].Username);
            Assert.Equal(playerScoreRequestDTO_2.Score, leaderboardPageDto.Entries[0].Score);

            Assert.Equal(2, leaderboardPageDto.Entries[1].Rank);
            Assert.Equal(registrationRequestDTO_3.Username, leaderboardPageDto.Entries[1].Username);
            Assert.Equal(playerScoreRequestDTO_3.Score, leaderboardPageDto.Entries[1].Score);

            Assert.Equal(3, leaderboardPageDto.Entries[2].Rank);
            Assert.Equal(registrationRequestDTO_1.Username, leaderboardPageDto.Entries[2].Username);
            Assert.Equal(playerScoreRequestDTO_1.Score, leaderboardPageDto.Entries[2].Score);
        }

        [Fact]
        public async Task Weekly_Leaderboard_Updates()
        {
            (var client, var registrationRequestDTO) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 500
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            var weeklyLeaderboardResponse = await client.GetAsync("/leaderboards/weekly");

            Assert.Equal(HttpStatusCode.OK, weeklyLeaderboardResponse.StatusCode);

            var leaderboardPageDto = await weeklyLeaderboardResponse.Content.ReadFromJsonAsync<LeaderboardPageDTO>();

            Assert.NotNull(leaderboardPageDto);

            Assert.Equal(1, leaderboardPageDto.Total);
            Assert.Single(leaderboardPageDto.Entries);
            Assert.Equal(registrationRequestDTO.Username, leaderboardPageDto.Entries[0].Username);
        }

        [Fact]
        public async Task Unranked_Player_Rank_And_Score_Is_Null()
        {
            (var client, var registrationRequestDTO) = await AuthHelper.GetAuthenticatedClient(factory);

            var response = await client.GetAsync("/leaderboards/global/me");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var selfRankDto = await response.Content.ReadFromJsonAsync<LeaderboardSelfRankDTO>();

            Assert.NotNull(selfRankDto);

            Assert.Null(selfRankDto.Rank);
            Assert.Null(selfRankDto.Score);
        }

        [Fact]
        public async Task Out_Of_Range_Score_Submit_Returns400()
        {
            (var client, var _) = await AuthHelper.GetAuthenticatedClient(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 10001
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task UnAuthorized_Score_Submit_Returns401()
        {
            (var client, var _) = await AuthHelper.RegisterAndLogin(factory);

            ScoreRequestDTO scoreRequestDTO = new()
            {
                Score = 500
            };

            var response = await client.PostAsJsonAsync("/scores", scoreRequestDTO);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
