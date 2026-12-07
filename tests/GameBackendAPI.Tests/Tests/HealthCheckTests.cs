using GameBackendAPI.Tests.Core;
using System.Net;

namespace GameBackendAPI.Tests.Tests
{
    [Collection(ApiCollection.CollectionName)]
    public class HealthCheckTests(ApiFactory factory)
    {
        [Fact]
        public async Task TestHealth()
        {
            var client = factory.CreateClient();

            var result = await client.GetAsync("/health-readiness");

            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        }
    }
}
