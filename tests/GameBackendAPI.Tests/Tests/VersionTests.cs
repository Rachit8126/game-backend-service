using GameBackendAPI.Tests.Core;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class VersionTests(ApiFactory factory)
    {
        [Fact]
        public async Task VersionTest()
        {
            var client = factory.CreateClient();

            var response = await client.GetAsync("/version");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var responseJson = await response.Content.ReadFromJsonAsync<JsonElement>();
            var version = responseJson.GetProperty("commit").ToString();

            Assert.NotNull(version);
            Assert.Equal("unknown", version);
        }

        [Fact]
        public async Task OpenAPICheck()
        {
            var client = factory.CreateClient();

            var response = await client.GetAsync("/openapi/v1.json");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
