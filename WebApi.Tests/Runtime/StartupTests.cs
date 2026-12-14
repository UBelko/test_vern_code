using DataAccessLayer;
using DataAccessLayer.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace WebApi.Tests.Runtime;

[TestClass, TestCategory("Integration"), TestCategory("Startup"), TestCategory("Concurrency")]
public sealed class StartupTests : ClubScenario
{
    private sealed class StopAfterUsers : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data, int result,
            CancellationToken cancellationToken = default) => throw new IOException("Startup interrupted");
    }

    [TestMethod]
    public async Task InterruptedSeedRollsBackAndTwoRetriesProduceOneDataset()
    {
        var connection = new NpgsqlConnectionStringBuilder(TestDatabase.PostgresConnectionString)
        {
            SearchPath = $"startup_{Guid.NewGuid():N}"
        };
        await using var sql = new NpgsqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA {connection.SearchPath}", sql);
        await create.ExecuteNonQueryAsync();

        var options = new DbContextOptionsBuilder<ClubDbContext>().UseNpgsql(connection.ConnectionString);
        var brokenOptions = new DbContextOptionsBuilder<ClubDbContext>(options.Options)
            .AddInterceptors(new StopAfterUsers());
        await using (var broken = new ClubDbContext(brokenOptions.Options))
        {
            await broken.Database.MigrateAsync();
            await Assert.ThrowsExactlyAsync<IOException>(() => DatabaseSeeder.SeedAsync(broken));
        }

        await using var a = new ClubDbContext(options.Options);
        await using var b = new ClubDbContext(options.Options);
        Assert.AreEqual(0, await a.Users.CountAsync());
        await Task.WhenAll(DatabaseSeeder.SeedAsync(a), DatabaseSeeder.SeedAsync(b));
        await using var verify = new ClubDbContext(options.Options);
        Assert.AreEqual(205, await verify.Users.CountAsync());
        Assert.AreEqual(205, await verify.Passes.CountAsync());
        Assert.AreEqual(10, await verify.Rooms.CountAsync());
        Assert.AreEqual(200, await verify.Classes.IgnoreQueryFilters().CountAsync());
        Assert.IsFalse(await verify.Enrollments.AnyAsync(x => x.Status == "cancelled" && x.RefundedVisits == null));
    }
}
