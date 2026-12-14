using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests.Enrollments;

[TestClass, TestCategory("Integration"), TestCategory("Enrollments")]
public sealed class BookingTests : ClubScenario
{
    [TestMethod, TestCategory("Concurrency")]
    public async Task ParallelReplayChargesOnceAndCardTracksOtherBookings()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var userId = await Login(member);
        var lesson = await NewClass();
        var key = string.Concat(Enumerable.Range(0, 130).Select(_ => Guid.NewGuid().ToString("N")));
        var replies = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Book(member, lesson, 2, key)));
        Assert.IsTrue(replies.All(x => JsonNode.DeepEquals(x, replies[0])));
        var path = $"/enrollments/{replies[0]["id"]}";
        var card = await Send(member, path);
        Assert.AreEqual(3, card["pass"]!["remainingVisits"]!.GetValue<int>());
        Assert.AreEqual(replies[0]["createdAt"]!.ToString(), card["createdAt"]!.ToString());
        await Book(member, lesson);
        Assert.AreEqual(2, (await Send(member, path))["pass"]!["remainingVisits"]!.GetValue<int>());
        using var other = app.CreateClient();
        await Login(other);
        await Send(other, path + $"?userId={userId}", 404);
        await Send(other, path + "/seats", 404, new { seats = 1 });
        await Send(other, path + "/cancel", 404, post: true);
        Assert.AreEqual(2, (await Send(member, path))["seats"]!.GetValue<int>());
        await using var db = OpenDatabase();
        Assert.AreEqual(2, await db.Enrollments.CountAsync(x => x.ClassId == lesson));
        Assert.AreEqual(2, (await db.Passes.SingleAsync(x => x.UserId == userId)).RemainingVisits);
    }

    [TestMethod, TestCategory("Concurrency")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task RaceProtectsBothCapacityAndPass(bool lastSeat)
    {
        await using var app = new ApiApplicationFactory();
        using var first = app.CreateClient();
        using var second = app.CreateClient();
        var userId = await Login(first, lastSeat ? 5 : 1);
        var otherId = await Login(second);
        var a = await NewClass(1);
        var b = lastSeat ? a : await NewClass(1);
        async Task<int> Attempt(HttpClient client, long id)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/enrollments")
            {
                Content = System.Net.Http.Json.JsonContent.Create(new { classId = id, seats = 1 })
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await client.SendAsync(request);
            if ((int)response.StatusCode == 409)
            {
                var error = JsonNode.Parse(await response.Content.ReadAsStringAsync());
                Assert.AreEqual(lastSeat ? "capacity-exceeded" : "pass-exhausted", error!["reason"]!.ToString());
            }
            return (int)response.StatusCode;
        }
        var result = await Task.WhenAll(Attempt(first, a), Attempt(lastSeat ? second : first, b));
        CollectionAssert.AreEquivalent(new[] { 201, 409 }, result);
        await using var db = OpenDatabase();
        var winner = await db.Enrollments.SingleAsync(x => x.ClassId == a || x.ClassId == b);
        Assert.AreEqual(result[0] == 201 || !lastSeat ? userId : otherId, winner.UserId);
        Assert.AreEqual(lastSeat ? 9 : 5, await db.Passes.Where(x => x.UserId == userId || x.UserId == otherId)
            .SumAsync(x => x.RemainingVisits));
    }

    [TestMethod]
    [DataRow(true, 60, 1, 0, "class-cancelled")]
    [DataRow(false, -1, 1, 0, "class-started")]
    [DataRow(false, 60, 0, 0, "pass-exhausted")]
    [DataRow(false, 60, 1, -1, "pass-expired")]
    public async Task RejectionLeavesNoReceiptOrDebit(bool cancelled, int minutes, int visits, int expiry, string reason)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member, visits);
        var classId = await NewClass(1, DateTime.UtcNow.AddMinutes(minutes), cancelled);
        await using var db = OpenDatabase();
        var pass = await db.Passes.SingleAsync(x => x.UserId == user);
        pass.ValidUntil = pass.ValidUntil.AddDays(expiry);
        await db.SaveChangesAsync();
        var error = await Send(member, "/enrollments", 409, new { classId, seats = 1 }, "retry");
        Assert.AreEqual(reason, error["reason"]!.ToString());
        await db.Entry(pass).ReloadAsync();
        Assert.AreEqual(visits, pass.RemainingVisits);
        Assert.IsFalse(await db.Enrollments.AnyAsync(x => x.UserId == user));
        Assert.IsFalse(await db.Waitlist.AnyAsync(x => x.UserId == user));
        pass.ValidUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        pass.RemainingVisits = 1;
        await db.SaveChangesAsync();
        await Book(member, await NewClass(), 1, "retry");
    }
}
