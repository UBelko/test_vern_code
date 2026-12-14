using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace WebApi.Tests.Enrollments;

[TestClass, TestCategory("Integration"), TestCategory("Enrollments"), TestCategory("Contract")]
public sealed class ValidationTests : ClubScenario
{
    [TestMethod]
    [DataRow("/enrollments")]
    [DataRow("/enrollments/1/seats")]
    [DataRow("/enrollments/waitlist")]
    public async Task RequiredBodyDistinguishesMissingFromUnsupported(string path)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        await Login(member);
        member.DefaultRequestHeaders.Add("Idempotency-Key", "input");
        await Send(member, path, 400, post: true);
        using var wrong = await member.PostAsync(path, new StringContent("data", Encoding.UTF8, "text/plain"));
        Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, wrong.StatusCode);
        Assert.AreEqual("application/problem+json", wrong.Content.Headers.ContentType?.MediaType);
        foreach (var json in new[] { "{", "{}", "null", """{"classId":1,"seats":"1"}""" })
        {
            using var invalid = await member.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    [TestMethod]
    public async Task OnlyMeaningfulFieldsIdentifyThePurchase()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        await Login(member);
        var classId = await NewClass();
        var body = new { seats = 1, classId, userId = -1, extra = "ok" };
        await Send(member, "/enrollments", 400, body);
        var receipt = await Send(member, "/enrollments", 201, body, "order");
        Assert.IsTrue(JsonNode.DeepEquals(receipt, await Book(member, classId, 1, "order")));
        var error = await Send(member, "/enrollments", 409, new { classId, seats = 2 }, "order");
        Assert.AreEqual("idempotency-conflict", error["reason"]!.ToString());
    }
}
