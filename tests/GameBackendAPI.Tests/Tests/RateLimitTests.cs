using GameBackendAPI.DTOs.Authentication;
using GameBackendAPI.Tests.Core;
using GameBackendAPI.Tests.Helpers;
using System.Net;
using System.Net.Http.Json;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class RateLimitTests(ApiFactory factory)
    {
        private static async Task ExhaustLoginLimit(HttpClient client, LoginRequestDTO loginRequestDTO)
        {
            for (int i = 0; i < 10; i++)
            {
                var response = await client.PostAsJsonAsync("auth/login", loginRequestDTO);

                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }

            var loginResponse = await client.PostAsJsonAsync("auth/login", loginRequestDTO);

            Assert.Equal(HttpStatusCode.TooManyRequests, loginResponse.StatusCode);
            Assert.NotNull(loginResponse.Headers.RetryAfter);
            Assert.Equal(TimeSpan.FromSeconds(60), loginResponse.Headers.RetryAfter.Delta);
        }

        [Fact]
        public async Task Login_Rate_Limit_Is_10()
        {
            var client = factory.CreateClient();

            var registrationRequestDto = AuthHelper.GetRegistrationRequestDTO();

            client.DefaultRequestHeaders.Add("X-Test-Client-IP", "203.0.113.11");

            LoginRequestDTO loginRequestDTO = new()
            {
                Email = registrationRequestDto.Email,
                Password = registrationRequestDto.Password
            };

            await ExhaustLoginLimit(client, loginRequestDTO);
        }

        [Fact]
        public async Task Login_Rate_Limit_Is_IP_Dependent()
        {
            var client = factory.CreateClient();

            var registrationRequestDto = AuthHelper.GetRegistrationRequestDTO();

            client.DefaultRequestHeaders.Add("X-Test-Client-IP", "203.0.113.21");

            LoginRequestDTO loginRequestDTO = new()
            {
                Email = registrationRequestDto.Email,
                Password = registrationRequestDto.Password
            };

            await ExhaustLoginLimit(client, loginRequestDTO);

            var newClient = factory.CreateClient();
            newClient.DefaultRequestHeaders.Add("X-Test-Client-IP", "203.0.113.22");

            var newResponse = await newClient.PostAsJsonAsync("auth/login", loginRequestDTO);

            Assert.Equal(HttpStatusCode.Unauthorized, newResponse.StatusCode);
        }
    }
}
