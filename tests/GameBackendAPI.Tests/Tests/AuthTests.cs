using GameBackendAPI.DTOs.Authentication;
using GameBackendAPI.DTOs.Profile;
using GameBackendAPI.DTOs.Registration;
using GameBackendAPI.Tests.Core;
using GameBackendAPI.Tests.Helpers;
using System.Net;
using System.Net.Http.Json;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class AuthTests(ApiFactory factory)
    {
        [Fact]
        public async Task Register_ValidRequest_Returns201()
        {
            var client = factory.CreateClient();

            RegistrationRequestDTO registrationRequestDTO = AuthHelper.GetRegistrationRequestDTO();

            var response = await client.PostAsJsonAsync("/players", registrationRequestDTO);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            RegistrationResponseDTO? responseDTO = await response.Content.ReadFromJsonAsync<RegistrationResponseDTO>();

            Assert.NotNull(responseDTO);

            Assert.Equal(registrationRequestDTO.Username, responseDTO.Username);

            Assert.NotNull(response.Headers.Location);

            Assert.Equal($"/players/{responseDTO.Id}", response.Headers.Location.ToString());
        }

        [Fact]
        public async Task Login_ValidCredentials_ReturnsToken()
        {
            var client = factory.CreateClient();

            RegistrationRequestDTO registrationRequestDTO = AuthHelper.GetRegistrationRequestDTO();

            var response = await client.PostAsJsonAsync("/players", registrationRequestDTO);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            LoginRequestDTO loginRequestDTO = new() { Email = registrationRequestDTO.Email, Password = registrationRequestDTO.Password };

            var loginResponse = await client.PostAsJsonAsync("/auth/login", loginRequestDTO);

            Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

            LoginResponseDTO? loginResponseDTO = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDTO>();

            Assert.NotNull(loginResponseDTO);

            Assert.NotEmpty(loginResponseDTO.Token);

            Assert.Equal("Bearer", loginResponseDTO.TokenType);
        }

        [Fact]
        public async Task GetMe_WithToken_ReturnsOwnProfile()
        {
            (var client, var request) = await AuthHelper.GetAuthenticatedClient(factory);

            var response = await client.GetAsync("/players/me");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var responseDto = await response.Content.ReadFromJsonAsync<OwnerProfileDTO>();

            Assert.NotNull(responseDto);
            Assert.Equal(request.Email, responseDto.Email);
            Assert.Equal(request.Username, responseDto.Username);
        }

        [Fact]
        public async Task Register_DuplicateEmailDifferentCase_Returns409()
        {
            (var client, RegistrationRequestDTO Request) = await AuthHelper.RegisterAndLogin(factory);

            var requestCopy = Request with { Email = Request.Email.ToUpperInvariant(), Username = Guid.NewGuid().ToString("N") };

            var response = await client.PostAsJsonAsync("/players", requestCopy);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        [Fact]
        public async Task Login_WrongPassword_Returns401()
        {
            var client = factory.CreateClient();

            var registrationRequestDto = AuthHelper.GetRegistrationRequestDTO();

            var registrationResponse = await client.PostAsJsonAsync("/players", registrationRequestDto);

            Assert.Equal(HttpStatusCode.Created, registrationResponse.StatusCode);

            var loginRequestDto = new LoginRequestDTO()
            {
                Email = registrationRequestDto.Email,
                Password = "TestWrong@1234"
            };

            var loginResponse = await client.PostAsJsonAsync("/auth/login", loginRequestDto);

            Assert.Equal(HttpStatusCode.Unauthorized, loginResponse.StatusCode);
        }

        [Fact]
        public async Task Login_UnknownEmail_Returns401()
        {
            var client = factory.CreateClient();

            var loginRequestDto = new LoginRequestDTO()
            {
                Email = $"{Guid.NewGuid():N}@test.com",
                Password = "Test@1234"
            };

            var loginResponse = await client.PostAsJsonAsync("/auth/login", loginRequestDto);

            Assert.Equal(HttpStatusCode.Unauthorized, loginResponse.StatusCode);
        }

        [Fact]
        public async Task GetMe_WithoutToken_Returns401()
        {
            var client = factory.CreateClient();

            var response = await client.GetAsync("/players/me");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
