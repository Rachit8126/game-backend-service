using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using System.Net;

namespace GameBackendAPI.Tests.Core
{
    internal class TestClientIpFilter : IStartupFilter
    {
        private int _counter = 0;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (ctx, nextMiddleware) =>
                {
                    ctx.Request.Headers.TryGetValue("X-Test-Client-IP", out var value);
                    _ = IPAddress.TryParse(value.ToString(), out IPAddress? ip);

                    if (ip == null)
                    {
                        var result = Interlocked.Increment(ref _counter);
                        ip = new(BitConverter.GetBytes(result));
                    }

                    ctx.Connection.RemoteIpAddress = ip;

                    await nextMiddleware(ctx);
                });

                next(app);
            };
        }
    }
}
