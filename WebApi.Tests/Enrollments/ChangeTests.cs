using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Tests.Enrollments;

[TestClass, TestCategory("Integration"), TestCategory("Enrollments")]
public sealed class ChangeTests : ClubScenario
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [TestMethod]
    [DataRow(-1, 2)]
    [DataRow(0, 2)]
    [DataRow(1, 0)]
    public async Task OriginalRefundSurvivesStart(int elapsedTicks, int expected)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member);
        var now = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12));
        var lesson = await NewClass(start: now.UtcDateTime.AddHours(2));
        var clock = new Clock(now);
        var input = new BookingInput { ClassId = lesson, Seats = 2 };
        var transactions = Transactions();
        var booking = await new CreateBookingCommand(transactions, clock).ExecuteAsync(user, input, "boundary", default);
        clock.Now = now.AddTicks(elapsedTicks);
        var refund = await new CancelBookingCommand(transactions, clock).ExecuteAsync(user, booking.Id, default);
        Assert.AreEqual(expected, refund.RefundedVisits);
        clock.Now = now.AddDays(1);
        await using var after = OpenDatabase();
        var restarted = Transactions();
        Assert.AreEqual(refund, await new CancelBookingCommand(restarted, clock).ExecuteAsync(user, booking.Id, default));
        Assert.AreEqual(booking, await new CreateBookingCommand(restarted, clock).ExecuteAsync(user, input, "boundary", default));
        Assert.AreEqual(3 + expected, (await new GetBookingQuery(after).ExecuteAsync(user, booking.Id, default)).Pass.RemainingVisits);
    }

    [TestMethod]
    public async Task LateReductionRefundsTheDeltaEvenWhenPassExpired()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member, 4);
        var lesson = await NewClass(start: DateTime.UtcNow.AddMinutes(50));
        var created = await Book(member, lesson, 4, "guests");
        var path = $"/enrollments/{created["id"]}";
        await using var db = OpenDatabase();
        var pass = await db.Passes.SingleAsync(x => x.UserId == user);
        pass.ValidUntil = pass.ValidUntil.AddDays(-1);
        await db.SaveChangesAsync();
        var smaller = await Send(member, path + "/seats", 200, new { seats = 1 });
        Assert.AreEqual(3, smaller["pass"]!["remainingVisits"]!.GetValue<int>());
        var denied = await Send(member, path + "/seats", 409, new { seats = 2 });
        Assert.AreEqual("pass-expired", denied["reason"]!.ToString());
        var result = await Send(member, path + "/cancel", post: true);
        Assert.AreEqual(0, result["refundedVisits"]!.GetValue<int>());
        Assert.IsTrue(JsonNode.DeepEquals(created, await Book(member, lesson, 4, "guests")));
        var card = await Send(member, path);
        Assert.AreEqual("cancelled", card["status"]!.ToString());
        Assert.AreEqual(3, card["pass"]!["remainingVisits"]!.GetValue<int>());
    }

    [TestMethod, TestCategory("Concurrency")]
    public async Task CancelledLessonStaysVisibleAndRefundsAfterStart()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        await Login(member);
        var lesson = await NewClass();
        var path = $"/enrollments/{(await Book(member, lesson, 2))["id"]}";
        await using var db = OpenDatabase();
        var item = await db.Classes.SingleAsync(x => x.Id == lesson);
        item.IsCancelled = true;
        item.StartsAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();
        Assert.IsTrue((await Send(member, path))["class"]!["isCancelled"]!.GetValue<bool>());
        var replies = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(member, path + "/cancel", post: true)));
        Assert.IsTrue(replies.All(x => x["refundedVisits"]!.GetValue<int>() == 2));
        Assert.AreEqual(5, (await Send(member, path))["pass"]!["remainingVisits"]!.GetValue<int>());
    }
}
