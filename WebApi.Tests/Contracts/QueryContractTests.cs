using System.Text.Json.Nodes;

namespace WebApi.Tests.Contracts;

[TestClass, TestCategory("Integration"), TestCategory("Contract")]
public sealed class QueryContractTests : ClubScenario
{
    [TestMethod]
    [DataRow("/schedule", "2026-03-01T10:00", "2026-03-02T10:00")]
    [DataRow("/analytics/load", "2026-03-01", "2026-03-02")]
    public async Task RequiredBoundsAndOptionalRoomKeepTheirErrorBodies(string path, string from, string to)
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        await Login(client, role: "admin");
        var missing = await Send(client, path, 400);
        CollectionAssert.AreEquivalent(new[] { "from", "to" }, missing["errors"]!.AsObject().Select(x => x.Key).ToArray());
        var empty = await Send(client, $"{path}?from=%20&to={to}", 400);
        Assert.IsNotNull(empty["errors"]!["from"]);
        var invalid = await Send(client, $"{path}?from={from}&to={to}&roomId=invalid", 400);
        Assert.AreEqual("The value 'invalid' is not valid.", invalid["errors"]!["roomId"]![0]!.ToString());
        foreach (var parameters in new[] { $"from={from}&to={to}&roomId=", $"from={to}&to={from}", $"from=bad&to={to}" })
        {
            var problem = await Send(client, $"{path}?{parameters}", 400);
            Assert.AreEqual("Bad Request", problem["title"]!.GetValue<string>());
            Assert.IsFalse(problem.ContainsKey("errors"));
        }
        var result = await Send(client, $"{path}?from={from}&to={to}&roomId=-1&extra=ignore&request.from=bad");
        Assert.AreEqual(0, result["items"]!.AsArray().Count);
        await Send(client, $"{path}?request.from={from}&request.to={to}", 400);
    }

    [TestMethod, TestCategory("Analytics")]
    public async Task LoadRequiresCalendarDatesAndAcceptsOneDay()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        await Login(client, role: "admin");
        const string prefix = "/analytics/load?from=2024-02-29&to=";
        await Send(client, prefix + "2024-02-29");
        foreach (var to in new[] { "2025-02-29", "2024-03-01T00:00:00Z", "2024-3-01", "2024-02-28" })
            await Send(client, prefix + to, 400);
    }

    [TestMethod, TestCategory("Schedule")]
    public async Task DecimalPointRequiresAtLeastOneDigitOnEitherBound()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        await Login(client);
        foreach (var suffix in new[] { ".", ".Z", ".%2B03:00", ".-02:00" })
        {
            await Send(client, $"/schedule?from=2026-01-01T10:20:30{suffix}&to=2026-01-02T00:00Z", 400);
            await Send(client, $"/schedule?from=2026-01-01T00:00Z&to=2026-01-02T10:20:30{suffix}", 400);
        }
        foreach (var suffix in new[] { "", "Z", ".0Z", ".1234567Z", ".123", "%2B03:00" })
            await Send(client, $"/schedule?from=2026-01-01T10:20:30{suffix}&to=2026-01-02T10:20:30{suffix}");
    }

    [TestMethod, TestCategory("Schedule")]
    public async Task ScheduleComparesInstantsInUtcAndMaintainsPageSize()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        await Login(client);
        var start = DateTime.UtcNow.Date.AddDays(110);
        for (var i = 0; i < 21; i++)
            await NewClass(start: start.AddMinutes(i));
        await NewClass(start: start.AddHours(1));

        var prefix = $"/schedule?from={start:yyyy-MM-dd}T00:00&to=";
        await Send(client, prefix + $"{start:yyyy-MM-dd}", 400);
        await Send(client, prefix + $"{start:yyyy-MM-dd}T03:00%2B03:00", 400);
        var path = prefix + $"{start:yyyy-MM-dd}T04:00%2B03:00";
        var first = await Send(client, path);
        Assert.AreEqual(20, first["items"]!.AsArray().Count);
        Assert.IsNotNull(first["continuationToken"]);
        var last = await Send(client, path + "&limit=100");
        Assert.AreEqual(21, last["items"]!.AsArray().Count);
        Assert.IsNull(last["continuationToken"]);
        Assert.IsTrue(JsonNode.DeepEquals(first, await Send(client, prefix + $"{start:yyyy-MM-dd}T01:00Z&limit=20")));
        var invalid = await Send(client, path + "&limit=bad", 400);
        Assert.AreEqual("The value 'bad' is not valid.", invalid["errors"]!["limit"]![0]!.ToString());
        var blank = await Send(client, path + "&continuationToken=%20", 400);
        Assert.IsFalse(blank.ContainsKey("errors"));
    }
}
