using GameBackendAPI.Data;
using GameBackendAPI.Endpoints;
using GameBackendAPI.HealthChecks;
using GameBackendAPI.OpenAPI;
using GameBackendAPI.RateLimiting;
using GameBackendAPI.Security.Admin;
using GameBackendAPI.Security.Authentication;
using GameBackendAPI.Security.Hashing;
using GameBackendAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Scalar.AspNetCore;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "O";
    });
}

var psqlUsername = GetConfigurationKey("POSTGRES:USERNAME", builder);
var psqlPassword = GetConfigurationKey("POSTGRES:PASSWORD", builder);
var psqlDatabase = GetConfigurationKey("POSTGRES:DATABASE", builder);

var psqlHost = GetConfigurationKey("POSTGRES:HOST", builder);
var psqlPort = GetConfigurationKey("POSTGRES:PORT", builder);
var psqlSslMode = builder.Configuration["POSTGRES:SSLMODE"];

var redisHost = GetConfigurationKey("REDIS:HOST", builder);
var redisPort = GetConfigurationKey("REDIS:PORT", builder);
var redisPassword = builder.Configuration["REDIS:PASSWORD"];
var redisSsl = builder.Configuration["REDIS:SSL"];

var forwardedHeaders = builder.Configuration["FORWARDEDHEADERS:ENABLED"];

if (!int.TryParse(psqlPort, out int parsedPsqlPort))
{
    throw new InvalidOperationException("POSTGRES:PORT must be a number");
}

if (!int.TryParse(redisPort, out int parsedRedisPort))
{
    throw new InvalidOperationException("REDIS:PORT must be a number");
}

var connectionStringBuilder = new NpgsqlConnectionStringBuilder
{
    Host = psqlHost,
    Port = parsedPsqlPort,
    Username = psqlUsername,
    Password = psqlPassword,
    Database = psqlDatabase
};

if (!String.IsNullOrWhiteSpace(psqlSslMode))
{
    if (Enum.TryParse<SslMode>(psqlSslMode, true, out SslMode parsedPsqlMode) && Enum.IsDefined(parsedPsqlMode))
    {
        connectionStringBuilder.SslMode = parsedPsqlMode;
    }
    else
    {
        throw new InvalidOperationException("POSTGRES:SSLMODE must be a valid. Allowed values: Disable, Allow, Prefer, Require, VerifyCA, VerifyFull");
    }
}

var configurationOptions = new ConfigurationOptions();

if (!String.IsNullOrWhiteSpace(redisPassword))
{
    configurationOptions.Password = redisPassword;
}

if (!String.IsNullOrWhiteSpace(redisSsl))
{
    if (bool.TryParse(redisSsl, out bool parsedRedisSsl))
    {
        configurationOptions.Ssl = parsedRedisSsl;
    }
    else
    {
        throw new InvalidOperationException("REDIS:SSL must be a valid. Value must be true or false");
    }
}

bool parsedforwardedHeaders = false;

if (!String.IsNullOrWhiteSpace(forwardedHeaders))
{
    if (!bool.TryParse(forwardedHeaders, out parsedforwardedHeaders))
    {
        throw new InvalidOperationException("FORWARDEDHEADERS:ENABLED must be a valid. Value must be true or false");
    }
}

if (parsedforwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(option =>
    {
        option.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        option.KnownProxies.Clear();
        option.KnownIPNetworks.Clear();
    });
}

configurationOptions.EndPoints.Add($"{redisHost}:{redisPort}");
configurationOptions.AbortOnConnectFail = false;

builder.Services.AddSingleton<IConnectionMultiplexer>(p => ConnectionMultiplexer.Connect(configurationOptions));
builder.Services.AddSingleton<ICustomPasswordHasher, SodiumHasher>();
builder.Services.AddSingleton<IAuthTokenService, AuthTokenService>();

builder.Services.AddScoped<LeaderboardRebuildService>();

builder.Services.AddValidation();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddRateLimiting(builder.Configuration);
builder.Services.AddAuthorization();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<DatabaseContext>(tags: ["readiness"]).AddCheck("self", () => HealthCheckResult.Healthy(), ["liveness"])
    .AddCheck<RedisHealthCheck>("redisCheck", tags: ["readiness"]);

builder.Services.AddNpgsql<DatabaseContext>(connectionStringBuilder.ConnectionString);
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IOptions<AuthSettings>>((jwt, auth) =>
{
    jwt.MapInboundClaims = false;
    jwt.TokenValidationParameters = new()
    {
        ValidateIssuer = true,
        ValidIssuer = auth.Value.Issuer,
        ValidateAudience = true,
        ValidAudience = auth.Value.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = auth.Value.GetSymmetricSecurityKey(),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(10),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
    };
});
builder.Services.AddOptions<AuthSettings>().Bind(builder.Configuration.GetSection("Auth")).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<AdminSettings>().Bind(builder.Configuration.GetSection("Admin")).ValidateDataAnnotations().ValidateOnStart();

builder.Services.AddProblemDetails();
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath | HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration;
    options.CombineLogs = true;
});

builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer<OpenApiDocumentTransformer>();
    o.AddOperationTransformer<OpenApiOperationTransformer>();
});

var app = builder.Build();

// Local one-command setup only: compose sets DATABASE__MIGRATEONSTARTUP=true so a fresh
// database gets its tables. Production leaves it off and applies migrations in CI (EF bundle).
if (app.Configuration.GetValue<bool>("DATABASE:MIGRATEONSTARTUP"))
{
    await using var migrationScope = app.Services.CreateAsyncScope();
    await migrationScope.ServiceProvider.GetRequiredService<DatabaseContext>().Database.MigrateAsync();
}

if (parsedforwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseHttpLogging();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
}

app.UseStatusCodePages();

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapHealthChecks("/health-readiness", new()
{
    Predicate = c => c.Tags.Contains("readiness")
}).WithHttpLogging(HttpLoggingFields.None);

app.MapHealthChecks("/health-liveness", new()
{
    Predicate = c => c.Tags.Contains("liveness")
}).WithHttpLogging(HttpLoggingFields.None);

app.MapGet("/version", () => new { commit = app.Configuration["GIT_SHA"] ?? "unknown" });

app.MapOpenApi();
app.MapScalarApiReference();

app.MapPlayerEndpoints();
app.MapAuthEndpoints();
app.MapScoreEndpoints();
app.MapLeaderboardEndpoints();
app.MapAdminEndpoints();

app.Run();

static string GetConfigurationKey(string key, WebApplicationBuilder builder)
{
    var value = builder.Configuration[key] ?? throw new InvalidOperationException($"{key} key is missing");

    return value;
}
