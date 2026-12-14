using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace WebApi.Tests.Contracts;

[TestClass, TestCategory("Integration"), TestCategory("Contract")]
public sealed class ContractTests : ClubScenario
{
    private static readonly Dictionary<string, string[]> Responses = new()
    {
        ["BookingCreated"] = ["id", "classId", "seats", "status", "createdAt"],
        ["BookingCard"] = ["id", "status", "seats", "createdAt", "class", "pass"],
        ["ClassInfo"] = ["id", "title", "startsAt", "durationMinutes", "isCancelled", "room"],
        ["RoomInfo"] = ["id", "name"],
        ["PassInfo"] = ["remainingVisits", "validUntil"],
        ["Cancellation"] = ["id", "status", "refundedVisits"],
        ["Queued"] = ["id", "classId", "seats", "position", "createdAt"],
        ["LeftQueue"] = ["id", "status"],
        ["SchedulePage"] = ["items", "continuationToken"],
        ["ScheduleRow"] = ["classId", "title", "startsAt", "durationMinutes", "room", "capacity", "freeSeats", "mySeats"],
        ["LoadReport"] = ["items"],
        ["LoadRow"] = ["date", "room", "classesCount", "totalCapacity", "bookedSeats"]
    };

    private static void CheckFields(string model, JsonNode? value) =>
        CollectionAssert.AreEquivalent(Responses[model], value!.AsObject().Select(x => x.Key).ToArray(), model);

    [TestMethod]
    public async Task SwaggerUiIsAvailableAndSchemasReflectRequestAndResponseRules()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        StringAssert.Contains(await client.GetStringAsync("/swagger"), "Swagger UI");
        var document = await client.GetFromJsonAsync<JsonObject>("/swagger/v1/swagger.json");
        Assert.IsNotNull(document);
        var schemas = document["components"]!["schemas"]!;
        foreach (var name in new[] { "BookingInput", "SeatInput" })
            Assert.IsFalse(schemas[name]!["additionalProperties"]?.GetValue<bool>() == false);
        foreach (var (name, fields) in Responses)
        {
            var schema = schemas[name]!;
            Assert.IsFalse(schema["additionalProperties"]!.GetValue<bool>(), name);
            CheckFields(name, schema["properties"]);
            CollectionAssert.AreEquivalent(fields, schema["required"]!.AsArray().Select(x => x!.ToString()).ToArray(), name);
        }
    }

    [TestMethod]
    public async Task AllEightOperationsReturnOnlyTheFieldsFromTheAssignment()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        using var admin = app.CreateClient();
        await Login(member);
        await Login(admin, role: "admin");
        var at = DateTime.UtcNow.Date.AddDays(130);
        var lesson = await NewClass(2, at);
        var created = await Book(member, lesson, 2);
        CheckFields("BookingCreated", created);
        var booking = $"/enrollments/{created["id"]}";

        var waiting = await Send(admin, "/enrollments/waitlist", 201, new { classId = lesson, seats = 1 }, "wait");
        CheckFields("Queued", waiting);
        CheckFields("LeftQueue", await Send(admin, $"/enrollments/waitlist/{waiting["id"]}/cancel", post: true));

        var card = await Send(member, booking + "/seats", body: new { seats = 1 });
        CheckFields("BookingCard", card);
        CheckFields("ClassInfo", card["class"]);
        CheckFields("RoomInfo", card["class"]!["room"]);
        CheckFields("PassInfo", card["pass"]);
        Assert.IsTrue(JsonNode.DeepEquals(card, await Send(member, booking)));

        var room = card["class"]!["room"]!["id"];
        var page = await Send(member, $"/schedule?from={at:O}&to={at.AddHours(1):O}&roomId={room}");
        var report = await Send(admin, $"/analytics/load?from={at:yyyy-MM-dd}&to={at:yyyy-MM-dd}&roomId={room}");
        CheckFields("SchedulePage", page);
        CheckFields("LoadReport", report);
        CheckFields("ScheduleRow", page["items"]!.AsArray().Single());
        CheckFields("LoadRow", report["items"]!.AsArray().Single());
        CheckFields("RoomInfo", page["items"]![0]!["room"]);
        CheckFields("RoomInfo", report["items"]![0]!["room"]);
        CheckFields("Cancellation", await Send(member, booking + "/cancel", post: true));
    }

    [TestMethod]
    public async Task AllEightOperationsDeclareAndRequireAuthentication()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        var document = await client.GetFromJsonAsync<JsonObject>("/swagger/v1/swagger.json");
        var paths = document!["paths"]!.AsObject();
        Assert.AreEqual(10, paths.Count);
        var login = paths["/auth/login"]!["post"]!["responses"]!;
        foreach (var code in new[] { "400", "401", "415" })
            CheckProblem(login, code, "/auth/login");
        Assert.IsNotNull(paths["/health"]?["get"]);
        (string Path, string Method, string Success)[] routes =
        [
            ("/enrollments", "post", "201"),
            ("/enrollments/{id}", "get", "200"),
            ("/enrollments/{id}/seats", "post", "200"),
            ("/enrollments/{id}/cancel", "post", "200"),
            ("/enrollments/waitlist", "post", "201"),
            ("/enrollments/waitlist/{id}/cancel", "post", "200"),
            ("/schedule", "get", "200"),
            ("/analytics/load", "get", "200")
        ];
        foreach (var (path, method, success) in routes)
        {
            var operation = paths[path]![method]!;
            Assert.IsNotNull(operation["security"]![0]!["Bearer"]);
            var responses = operation["responses"]!;
            Assert.AreEqual("application/json", responses[success]!["content"]!.AsObject().Single().Key, path);
            if (operation["requestBody"] != null)
                CheckProblem(responses, "415", path);
            Assert.IsNotNull(responses["401"], path);
            Assert.IsNull(responses["401"]!["content"], path);
            foreach (var status in new[] { "400", "429" })
                CheckProblem(responses, status, path);
            if (path.StartsWith("/enrollments", StringComparison.Ordinal))
                CheckProblem(responses, "404", path);
            await Send(client, path.Replace("{id}", "1"), 401, post: method == "post");
        }

        var forbidden = paths["/analytics/load"]!["get"]!["responses"]!["403"];
        Assert.IsNotNull(forbidden);
        Assert.IsNull(forbidden["content"]);
        foreach (var bound in new[] { "from", "to" })
        {
            var parameter = paths["/schedule"]!["get"]!["parameters"]!.AsArray().Single(x => x!["name"]!.ToString() == bound)!;
            StringAssert.Contains(parameter["description"]!.ToString(), "UTC");
            Assert.IsNotNull(parameter["example"]);
        }
    }

    private static JsonNode CheckProblem(JsonNode responses, string status, string path)
    {
        var content = responses[status]?["content"]?.AsObject();
        Assert.IsNotNull(content, $"{status} {path}");
        Assert.AreEqual("application/problem+json", content.Single().Key, $"{status} {path}");
        return content.Single().Value!["schema"]!;
    }

    [TestMethod]
    public async Task SwaggerListsOnlyTheConflictsApplicableToEachCommand()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        var document = await client.GetFromJsonAsync<JsonObject>("/swagger/v1/swagger.json");
        var paths = document!["paths"]!;
        string[] purchase = ["capacity-exceeded", "pass-exhausted", "pass-expired", "class-started", "class-cancelled"];
        Dictionary<string, string[]> reasons = new()
        {
            ["/enrollments"] = [.. purchase, "idempotency-conflict"],
            ["/enrollments/{id}/seats"] = [.. purchase, "enrollment-cancelled", "pass-balance-overflow"],
            ["/enrollments/{id}/cancel"] = ["class-started", "pass-balance-overflow"],
            ["/enrollments/waitlist"] = ["seats-available", "already-waiting", "class-started", "class-cancelled",
                "group-too-large", "idempotency-conflict"],
            ["/enrollments/waitlist/{id}/cancel"] = ["already-promoted"]
        };
        foreach (var (path, expected) in reasons)
        {
            var schema = CheckProblem(paths[path]!["post"]!["responses"]!, "409", path);
            var codes = schema["properties"]!["reason"]!["enum"]!.AsArray();
            CollectionAssert.AreEquivalent(expected, codes.Select(x => x!.ToString()).ToArray(), path);
            Assert.IsTrue(schema["required"]!.AsArray().Any(x => x!.ToString() == "reason"));
        }
    }
}
