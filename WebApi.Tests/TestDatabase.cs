using Npgsql;
using Reqnroll;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace WebApi.Tests;

[Binding]
public static class TestDatabase
{
    private const string DefaultPostgres = "Host=localhost;Port=5433;Database=postgres;Username=club;Password=club";
    private const string DefaultRedis = "localhost:6380,defaultDatabase=1";

    private sealed record Connections(string Postgres, string Redis);

    // решение: создаём одну пару контейнеров при первом обращении, чтобы модульные тесты работали без Docker.
    private static readonly Lazy<Task<Connections>> Startup = new(StartAsync);
    private static PostgreSqlContainer? _postgres;
    private static RedisContainer? _redis;
    private static string? _externalServer;
    private static string? _createdDatabase;

    private static Connections Current => Startup.Value.GetAwaiter().GetResult();
    public static string PostgresConnectionString => Current.Postgres;
    public static string RedisConnectionString => Current.Redis;

    [BeforeScenario]
    public static Task EnsureStartedAsync() => Startup.Value;

    private static async Task<Connections> StartAsync()
    {
        var postgres = Environment.GetEnvironmentVariable("TEST_POSTGRES");
        var redis = Environment.GetEnvironmentVariable("TEST_REDIS");
        var name = $"club_tests_{Guid.NewGuid():N}";

        if (postgres == null && redis == null)
        {
            _postgres = new PostgreSqlBuilder("postgres:16-alpine").WithDatabase(name).Build();
            _redis = new RedisBuilder("redis:7-alpine").Build();
            await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync()).ConfigureAwait(false);
            return new Connections(_postgres.GetConnectionString(), _redis.GetConnectionString());
        }

        _externalServer = postgres ?? DefaultPostgres;
        await using var connection = new NpgsqlConnection(_externalServer);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        _createdDatabase = name;
        var database = new NpgsqlConnectionStringBuilder(_externalServer) { Database = name };
        return new Connections(database.ConnectionString, redis ?? DefaultRedis);
    }

    [AfterTestRun]
    public static async Task CleanupAsync()
    {
        if (!Startup.IsValueCreated)
            return;

        NpgsqlConnection.ClearAllPools();
        if (_createdDatabase != null)
        {
            await using var connection = new NpgsqlConnection(_externalServer);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_createdDatabase}\" WITH (FORCE)", connection);
            await command.ExecuteNonQueryAsync();
        }

        await Task.WhenAll(_postgres?.DisposeAsync().AsTask() ?? Task.CompletedTask,
            _redis?.DisposeAsync().AsTask() ?? Task.CompletedTask);
    }
}
