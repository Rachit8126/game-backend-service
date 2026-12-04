namespace GameBackendAPI.Tests
{

    [CollectionDefinition(CollectionName)]
    public class ApiCollection : ICollectionFixture<ApiFactory>
    {
        public const string CollectionName = "ApiCollection";
    }
}
