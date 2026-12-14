using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests.Enrollments;

[TestClass, TestCategory("Integration"), TestCategory("Enrollments")]
public sealed class ResizeRegressionTests : ClubScenario
{
    [TestMethod]
    public async Task IncreaseChargesOnlyTheDeltaAndRepeatingTheSizeIsFree()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member, 5);
        var lesson = await NewClass(5);
        var original = await Book(member, lesson, 2, "order");
        var id = original["id"]!.GetValue<long>();
        var path = $"/enrollments/{id}/seats";

        var card = await Send(member, path, 200, new { seats = 5 });
        Assert.AreEqual(5, card["seats"]!.GetValue<int>());
        Assert.AreEqual(0, card["pass"]!["remainingVisits"]!.GetValue<int>());
        Assert.IsTrue(JsonNode.DeepEquals(card, await Send(member, path, 200, new { seats = 5 })));
        Assert.IsTrue(JsonNode.DeepEquals(original, await Book(member, lesson, 2, "order")));

        await using var db = OpenDatabase();
        var booking = await db.Enrollments.SingleAsync(x => x.ClassId == lesson);
        Assert.AreEqual(id, booking.Id);
        Assert.AreEqual(5, booking.Seats);
        Assert.AreEqual(0, (await db.Passes.SingleAsync(x => x.UserId == user)).RemainingVisits);
    }

    [TestMethod]
    [DataRow(3, 5, "capacity-exceeded")]
    [DataRow(5, 3, "pass-exhausted")]
    public async Task RejectedIncreaseLeavesSeatsAndBalanceIntact(int capacity, int visits, string reason)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member, visits);
        var lesson = await NewClass(capacity);
        var created = await Book(member, lesson, 2);
        var error = await Send(member, $"/enrollments/{created["id"]}/seats", 409, new { seats = 4 });
        Assert.AreEqual(reason, error["reason"]!.ToString());

        await using var db = OpenDatabase();
        Assert.AreEqual(2, (await db.Enrollments.SingleAsync(x => x.ClassId == lesson)).Seats);
        Assert.AreEqual(visits - 2, (await db.Passes.SingleAsync(x => x.UserId == user)).RemainingVisits);
    }

    [TestMethod]
    [DataRow("class-started")]
    [DataRow("class-cancelled")]
    [DataRow("enrollment-cancelled")]
    public async Task SameSizeStillValidatesTheClassAndTheBooking(string reason)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        await Login(member);
        var lesson = await NewClass();
        var created = await Book(member, lesson, 2);
        var path = $"/enrollments/{created["id"]}";

        if (reason == "enrollment-cancelled")
        {
            await Send(member, path + "/cancel", post: true);
        }
        else
        {
            await using var db = OpenDatabase();
            var item = await db.Classes.SingleAsync(x => x.Id == lesson);
            if (reason == "class-started")
                item.StartsAt = DateTime.UtcNow.AddMinutes(-1);
            else
                item.IsCancelled = true;
            await db.SaveChangesAsync();
        }

        var error = await Send(member, path + "/seats", 409, new { seats = 2 });
        Assert.AreEqual(reason, error["reason"]!.ToString());
    }
}
