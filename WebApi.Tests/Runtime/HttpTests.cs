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

    [TestMethod, TestCategory("Logging")]
    public async Task StructuredEventsUseRouteTemplatesAndExcludeRequestSecrets()
    {
        var lines = new List<string>();
        var events = new List<JsonNode>();
        var logged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string bearer = null!;
        await WithServer(async (client, _, _) =>
        {
            var owner = await Login(client, 1);
            bearer = client.DefaultRequestHeaders.Authorization!.Parameter!;
            var classId = await NewClass(1);
            var result = await Send(client, "/enrollments?extra=private-query", 409,
                new { classId, seats = 2, extra = "private-body" }, "private-key");
            Assert.AreEqual("capacity-exceeded", result["reason"]!.ToString());
            var missing = await Send(client, "/enrollments/0", 404);
            Assert.IsFalse(missing.ContainsKey("reason"));
            await Send(client, "/enrollments", 404, new { classId = 0, seats = 1 }, "missing");
            await Send(client, "/enrollments/waitlist/0/cancel", 404, post: true);
            await Send(client, "/enrollments/private-segment", 400);
            await Send(client, "/analytics/load", 403);
            for (var i = 6; i < 60; i++)
                await Send(client, "/enrollments/0", 404);
            await Send(client, "/enrollments/0", 429);
            await using var db = OpenDatabase();
            Assert.IsFalse(await db.Enrollments.AnyAsync(x => x.ClassId == classId));
            Assert.AreEqual(1, (await db.Passes.SingleAsync(x => x.UserId == owner)).RemainingVisits);
            await logged.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }, line =>
        {
            lines.Add(line);
            if (!line.StartsWith('{'))
                return;
            var entry = JsonNode.Parse(line)!;
            if (entry["EventId"]?.GetValue<int>() != 1000)
                return;
            events.Add(entry);
            if (entry["State"]!["StatusCode"]!.GetValue<int>() == 429)
                logged.TrySetResult();
        });

        var output = string.Join(Environment.NewLine, lines);
        foreach (var secret in new[] { bearer, "private-key", "private-query", "private-body", "private-segment", "Password123!" })
            Assert.IsFalse(output.Contains(secret, StringComparison.Ordinal));

        Assert.AreEqual(62, events.Count);
        var states = events.Select(x => x["State"]!).ToArray();
        CollectionAssert.AreEquivalent(new[] { "Enrollment", "Class", "WaitlistEntry" },
            states.Where(x => x["StatusCode"]!.GetValue<int>() == 404).Select(x => x["Reason"]!.ToString()).Distinct().ToArray());
        var conflict = states.Single(x => x["StatusCode"]!.GetValue<int>() == 409);
        Assert.AreEqual("capacity-exceeded", conflict["Reason"]!.GetValue<string>());
        Assert.AreEqual("POST", conflict["Method"]!.GetValue<string>());
        Assert.AreEqual("/enrollments", conflict["Route"]!.GetValue<string>());
        Assert.IsTrue(conflict["ElapsedMs"]!.GetValue<double>() >= 0);
        Assert.AreEqual("/enrollments/{id}", states.Single(x => x["StatusCode"]!.GetValue<int>() == 400)["Route"]!.ToString());
        Assert.IsTrue(states.All(x => x["TraceId"]!.GetValue<string>().Length == 32));
        Assert.AreEqual(states.Length, states.Select(x => x["TraceId"]!.ToString()).Distinct().Count());
        Assert.AreEqual("Warning", events.Single(x => x["State"]!["StatusCode"]!.GetValue<int>() == 429)["LogLevel"]!.ToString());
    }

    private static Task WithServer(Func<HttpClient, Task> scenario) =>
        WithServer((client, _, _) => scenario(client));

    private static async Task WithServer(Func<HttpClient, Process, Task, Task> scenario, Action<string>? observe = null)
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
                var messageText = line.StartsWith('{') ? JsonNode.Parse(line)?["Message"]?.ToString() : line.TrimStart();
                if (messageText == null || !messageText.StartsWith(listening, StringComparison.Ordinal))
                    continue;

                var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                async Task DrainOutput()
                {
                    while (await server.StandardOutput.ReadLineAsync() is { } message)
                    {
                        observe?.Invoke(message);
                        if (message.Contains("Application is shutting down", StringComparison.Ordinal))
                            stopping.TrySetResult();
                    }
                }
                var drain = DrainOutput();
                using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
                {
                    BaseAddress = new Uri(messageText[listening.Length..])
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
