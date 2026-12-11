using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Applystart.Web.Tests.Import;

/// Creates a throwaway database on the dev Postgres (docker compose up -d db), migrates it, drops it afterwards.
/// Override with TEST_PG_ADMIN, e.g. "Host=localhost;Port=5433;Username=applystart;Password=applystart_dev;Database=postgres".
public sealed class PostgresFixture : IAsyncLifetime
{
    private static readonly string Admin = Environment.GetEnvironmentVariable("TEST_PG_ADMIN")
        ?? "Host=localhost;Port=5433;Username=applystart;Password=applystart_dev;Database=postgres;Timeout=3";

    public static bool Available { get; } = Probe();
    public string DbName { get; } = $"applystart_test_{Guid.NewGuid():N}";
    public string ConnectionString => new NpgsqlConnectionStringBuilder(Admin) { Database = DbName }.ToString();

    private static bool Probe()
    {
        try { using var c = new NpgsqlConnection(Admin); c.Open(); return true; } catch { return false; }
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).UseSnakeCaseNamingConvention().Options);

    public async Task InitializeAsync()
    {
        if (!Available) return;
        await Exec($"CREATE DATABASE \"{DbName}\"");
        await using var db = NewContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (!Available) return;
        NpgsqlConnection.ClearAllPools();
        await Exec($"DROP DATABASE IF EXISTS \"{DbName}\" WITH (FORCE)");
    }

    private static async Task Exec(string sql)
    {
        await using var c = new NpgsqlConnection(Admin);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// Skips (visibly) instead of failing when no Postgres is reachable.
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!PostgresFixture.Available) Skip = "Postgres not reachable. Run `docker compose up -d db` or set TEST_PG_ADMIN.";
    }
}
