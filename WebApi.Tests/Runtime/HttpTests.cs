using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace WebApi.Tests.Runtime;

[TestClass, TestCategory("E2E"), TestCategory("Runtime")]
public sealed class HttpTests : ClubScenario
{
    [TestMethod, TestCategory("Waitlist")]
    public async Task RestartPreservesReceiptsAndQueuePromotionOnRealHttp()
    {
        JsonObject receipt = null!;
        JsonObject cancellation = null!;
        AuthenticationHeaderValue? ownerToken = null;
        AuthenticationHeaderValue? waiterToken = null;
        long lesson = 0;
        var start = DateTime.UtcNow.Date.AddDays(90);
        await WithServer(async client =>
        {
            lesson = await NewClass(2, start);
            await Login(client);
            ownerToken = client.DefaultRequestHeaders.Authorization;
            receipt = await Book(client, lesson, 2, "initial");
            await Login(client);
            waiterToken = client.DefaultRequestHeaders.Authorization;
            var input = new { classId = lesson, seats = 2 };
            await Send(client, "/enrollments/waitlist", 201, input, "waiting");
            client.DefaultRequestHeaders.Authorization = ownerToken;
            cancellation = await Send(client, $"/enrollments/{receipt["id"]}/cancel", post: true);
            Assert.AreEqual(2, cancellation["refundedVisits"]!.GetValue<int>());
        });

        await WithServer(async client =>
        {
            client.DefaultRequestHeaders.Authorization = ownerToken;
            var again = await Book(client, lesson, 2, "initial");
            Assert.IsTrue(JsonNode.DeepEquals(receipt, again));
            var path = $"/enrollments/{receipt["id"]}";
            Assert.IsTrue(JsonNode.DeepEquals(cancellation, await Send(client, path + "/cancel", post: true)));
            var card = await Send(client, path);
            Assert.AreEqual("cancelled", card["status"]!.ToString());
            Assert.AreEqual(5, card["pass"]!["remainingVisits"]!.GetValue<int>());
            client.DefaultRequestHeaders.Authorization = waiterToken;
            var schedule = await Send(client, $"/schedule?from={start:O}&to={start.AddHours(1):O}");
            var row = schedule["items"]!.AsArray().Single()!;
            Assert.AreEqual(2, row["mySeats"]!.GetValue<int>());
            Assert.AreEqual(0, row["freeSeats"]!.GetValue<int>());
        });

        await using var db = OpenDatabase();
        var promoted = await db.Enrollments.SingleAsync(x => x.ClassId == lesson && x.Status == "active");
        Assert.AreEqual(3, (await db.Passes.SingleAsync(x => x.UserId == promoted.UserId)).RemainingVisits);
    }

    [TestMethod, TestCategory("Concurrency"), TestCategory("Enrollments")]
    public async Task ParallelRequestsAcrossTwoProcessesShareOneReceiptAndOneDebit()
    {
        await WithServer(first => WithServer(async second =>
        {
            var owner = await Login(first, 1);
            second.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
            var lesson = await NewClass(1);
            var requests = Enumerable.Range(0, 12).Select(i => Book(i % 2 == 0 ? first : second, lesson, 1, "same"));
            var receipts = await Task.WhenAll(requests);
            Assert.IsTrue(receipts.All(x => JsonNode.DeepEquals(x, receipts[0])));
            await using var db = OpenDatabase();
            Assert.AreEqual(1, await db.Enrollments.CountAsync(x => x.ClassId == lesson));
            Assert.AreEqual(0, await db.Passes.Where(x => x.UserId == owner).Select(x => x.RemainingVisits).SingleAsync());
        }));
    }

    [TestMethod, TestCategory("Concurrency"), TestCategory("Shutdown")]
    public async Task SigtermDrainsAnInFlightBookingBeforeProcessExit()
    {
        if (OperatingSystem.IsWindows())
            Assert.Inconclusive("This test requires POSIX signals.");

        await WithServer(async (client, server, stopping) =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var ct = timeout.Token;
            var user = await Login(client, 1);
            var lesson = await NewClass(1);
            await using var sql = new NpgsqlConnection(TestDatabase.PostgresConnectionString);
            await sql.OpenAsync(ct);
            await using var transaction = await sql.BeginTransactionAsync(ct);
            await using var hold = new NpgsqlCommand("SELECT id FROM classes WHERE id = $1 FOR UPDATE", sql, transaction);
            hold.Parameters.AddWithValue(lesson);
            await hold.ExecuteScalarAsync(ct);

            var request = Book(client, lesson);
            await using var blocked = new NpgsqlCommand("""
                SELECT EXISTS (SELECT FROM pg_locks
                    WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))
                """, sql, transaction);
            while (!((bool)(await blocked.ExecuteScalarAsync(ct))!))
                await Task.Delay(20, ct);

            using var signal = Process.Start("kill", $"-TERM {server.Id}")!;
            await signal.WaitForExitAsync(ct);
            Assert.AreEqual(0, signal.ExitCode);
            await stopping.WaitAsync(ct);
            Assert.IsFalse(request.IsCompleted);
            await transaction.CommitAsync(ct);
            var result = await request.WaitAsync(ct);
            await server.WaitForExitAsync(ct);
            Assert.AreEqual(0, server.ExitCode);

            await using var db = OpenDatabase();
            var saved = await db.Enrollments.SingleAsync(x => x.ClassId == lesson, ct);
            Assert.AreEqual(result["id"]!.GetValue<long>(), saved.Id);
            Assert.AreEqual(0, (await db.Passes.SingleAsync(x => x.UserId == user, ct)).RemainingVisits);
        });
    }

    private static Task WithServer(Func<HttpClient, Task> scenario) =>
        WithServer((client, _, _) => scenario(client));

    private static async Task WithServer(Func<HttpClient, Process, Task, Task> scenario)
    {
        var info = new ProcessStartInfo("dotnet", "WebApi.dll --urls http://127.0.0.1:0")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        info.Environment["ConnectionStrings__Postgres"] = TestDatabase.PostgresConnectionString;
        info.Environment["ConnectionStrings__Redis"] = TestDatabase.RedisConnectionString;
        info.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
        using var server = Process.Start(info)!;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            const string listening = "Now listening on: ";
            while (await server.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (!line.TrimStart().StartsWith(listening, StringComparison.Ordinal))
                    continue;

                var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                async Task DrainOutput()
                {
                    while (await server.StandardOutput.ReadLineAsync() is { } message)
                    {
                        if (message.Contains("Application is shutting down", StringComparison.Ordinal))
                            stopping.TrySetResult();
                    }
                }
                var drain = DrainOutput();
                using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
                {
                    BaseAddress = new Uri(line.Trim()[listening.Length..])
                };
                await scenario(client, server, stopping.Task);
                if (!server.HasExited)
                    server.Kill(true);
                await drain;
                return;
            }

            Assert.Fail("Kestrel exited before listening");
        }
        finally
        {
            if (!server.HasExited)
                server.Kill(true);
            await server.WaitForExitAsync();
        }
    }
}
