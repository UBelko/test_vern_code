using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace WebApi.Tests;

[TestClass]
public sealed class ContractTests : ClubScenario
{
    [TestMethod]
    public async Task AllEightOperationsDeclareAndRequireAuthentication()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        var document = await client.GetFromJsonAsync<JsonObject>("/swagger/v1/swagger.json");
        var paths = document!["paths"]!;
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
            foreach (var status in new[] { success, "400", "401", "429" })
                Assert.IsNotNull(operation["responses"]![status], $"{status} {path}");

            await Send(client, path.Replace("{id}", "1"), 401, post: method == "post");
        }

        var card = document["components"]!["schemas"]!["BookingCard"]!;
        CollectionAssert.AreEquivalent(new[] { "id", "status", "seats", "createdAt", "class", "pass" },
            card["required"]!.AsArray().Select(x => x!.ToString()).ToArray());
    }
}
