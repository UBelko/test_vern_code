using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests;

[TestClass]
public sealed class HttpTests : ClubScenario
{
    [TestMethod]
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

    private static async Task WithServer(Func<HttpClient, Task> scenario)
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

                var drain = server.StandardOutput.ReadToEndAsync();
                using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
                {
                    BaseAddress = new Uri(line.Trim()[listening.Length..])
                };
                await scenario(client);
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
