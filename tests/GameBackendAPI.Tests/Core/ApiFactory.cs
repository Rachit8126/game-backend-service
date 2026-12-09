using GameBackendAPI.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace GameBackendAPI.Tests.Core
{
    public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
    {
        public const string ApiKey = "1234567890123456";

        private const string PsqlDatabase = "test_database";
        private const string PsqlUsername = "test_user";
        private const string PsqlPassword = "test_password";

        private readonly PostgreSqlContainer _postgreSqlContainer = new PostgreSqlBuilder("postgres:19")
            .WithDatabase(PsqlDatabase)
            .WithUsername(PsqlUsername)
            .WithPassword(PsqlPassword)
            .Build();

        private readonly RedisContainer _redisContainer = new RedisBuilder("redis:8.8.4").Build();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.UseEnvironment("Test");

            builder.UseSetting("POSTGRES:HOST", _postgreSqlContainer.Hostname);
            builder.UseSetting("REDIS:HOST", _redisContainer.Hostname);
            builder.UseSetting("POSTGRES:PORT", _postgreSqlContainer.GetMappedPublicPort(5432).ToString());
            builder.UseSetting("REDIS:PORT", _redisContainer.GetMappedPublicPort(6379).ToString());

            builder.UseSetting("POSTGRES:USERNAME", PsqlUsername);
            builder.UseSetting("POSTGRES:PASSWORD", PsqlPassword);
            builder.UseSetting("POSTGRES:DATABASE", PsqlDatabase);

            builder.UseSetting("Auth:Key", "12345678901234567890123456789012");
            builder.UseSetting("Admin:ApiKey", ApiKey);

            builder.UseSetting("FORWARDEDHEADERS:ENABLED", "true");

            builder.ConfigureServices(p => p.AddSingleton<IStartupFilter, TestClientIpFilter>());
        }

        public async Task InitializeAsync()
        {
            await _postgreSqlContainer.StartAsync();
            await _redisContainer.StartAsync();

            await using var scope = Services.CreateAsyncScope();

            var databaseContext = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

            await databaseContext.Database.MigrateAsync();
        }

        async Task IAsyncLifetime.DisposeAsync()
        {
            await _redisContainer.DisposeAsync();
            await _postgreSqlContainer.DisposeAsync();

            await base.DisposeAsync();
        }
    }
}
