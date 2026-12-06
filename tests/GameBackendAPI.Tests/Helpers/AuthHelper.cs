using GameBackendAPI.DTOs.Authentication;
using GameBackendAPI.DTOs.Registration;
using GameBackendAPI.Tests.Core;
using System.Net;
using System.Net.Http.Json;

namespace GameBackendAPI.Tests.Helpers
{
    internal static class AuthHelper
    {
        public static RegistrationRequestDTO GetRegistrationRequestDTO()
        {
            string username = Guid.NewGuid().ToString("N");
            string email = $"{username}@test.com";
            string password = "Test@1234";

            RegistrationRequestDTO registrationRequestDTO = new()
            {
                Email = email,
                Password = password,
                Username = username
            };

            return registrationRequestDTO;
        }

        public static async Task<(HttpClient client, RegistrationRequestDTO request)> RegisterAndLogin(ApiFactory factory)
        {
            var client = factory.CreateClient();

            RegistrationRequestDTO registrationRequestDTO = GetRegistrationRequestDTO();
            LoginRequestDTO loginRequestDTO = new()
            {
                Email = registrationRequestDTO.Email,
                Password = registrationRequestDTO.Password
            };

            var registerResponse = await client.PostAsJsonAsync("/players", registrationRequestDTO);

            Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

            var loginResponse = await client.PostAsJsonAsync("/auth/login", loginRequestDTO);

            Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

            LoginResponseDTO? loginResponseDTO = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDTO>();

            Assert.NotNull(loginResponseDTO);

            return (client, registrationRequestDTO);
        }

        public static async Task<(HttpClient client, RegistrationRequestDTO request)> GetAuthenticatedClient(ApiFactory factory)
        {
            var client = factory.CreateClient();

            RegistrationRequestDTO registrationRequestDTO = GetRegistrationRequestDTO();
            LoginRequestDTO loginRequestDTO = new()
            {
                Email = registrationRequestDTO.Email,
                Password = registrationRequestDTO.Password
            };

            var registerResponse = await client.PostAsJsonAsync("/players", registrationRequestDTO);

            Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

            var loginResponse = await client.PostAsJsonAsync("/auth/login", loginRequestDTO);

            Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

            LoginResponseDTO? loginResponseDTO = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDTO>();

            Assert.NotNull(loginResponseDTO);

            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginResponseDTO.Token);

            return (client, registrationRequestDTO);
        }
    }
}
