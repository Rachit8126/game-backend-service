using GameBackendAPI.Data;
using GameBackendAPI.Tests.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameBackendAPI.Tests.Helpers
{
    internal class DatabaseHelper
    {
        internal static async Task ClearDatabase(ApiFactory factory)
        {
            await using var scope = factory.Services.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<DatabaseContext>().Scores.ExecuteDeleteAsync();
            await scope.ServiceProvider.GetRequiredService<DatabaseContext>().Players.ExecuteDeleteAsync();
        }
    }
}
