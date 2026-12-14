using System.Text.Json.Nodes;
using DataAccessLayer;
using DataAccessLayer.Entities;
using DataAccessLayer.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Waitlist.Commands;

namespace WebApi.Tests.Waitlist;

[TestClass, TestCategory("Integration"), TestCategory("Waitlist")]
public sealed class WaitlistTests : ClubScenario
{
    private static Task<JsonObject> Join(HttpClient client, long classId, int seats = 1, string key = "line") =>
        Send(client, "/enrollments/waitlist", 201, new { classId, seats }, key);

    [TestMethod]
    public async Task WholeGroupsWaitInOrderAndLeavingUnblocksNext()
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var first = app.CreateClient();
        using var next = app.CreateClient();
        await Login(owner);
        var firstId = await Login(first);
        var nextId = await Login(next);
        var lesson = await NewClass(2);
        var booked = await Book(owner, lesson, 2);
        var a = await Join(first, lesson, 2);
        var b = await Join(next, lesson);
        Assert.AreEqual(2, b["position"]!.GetValue<int>());
        await Send(owner, $"/enrollments/{booked["id"]}/seats", 200, new { seats = 1 });
        await using var db = OpenDatabase();
        Assert.AreEqual(2, await db.Waitlist.CountAsync(x => x.ClassId == lesson && x.Status == "waiting"));
        var path = $"/enrollments/waitlist/{a["id"]}/cancel";
        await Send(next, path, 404, post: true);
        await Send(first, path, post: true);
        await Send(first, path, post: true);
        Assert.IsTrue(JsonNode.DeepEquals(b, await Join(next, lesson)));
        var conflict = await Send(next, $"/enrollments/waitlist/{b["id"]}/cancel", 409, post: true);
        Assert.AreEqual("already-promoted", conflict["reason"]!.ToString());
        Assert.AreEqual(5, (await db.Passes.SingleAsync(x => x.UserId == firstId)).RemainingVisits);
        Assert.AreEqual(4, (await db.Passes.SingleAsync(x => x.UserId == nextId)).RemainingVisits);
        Assert.AreEqual(2, await db.Enrollments.Where(x => x.ClassId == lesson).SumAsync(x => x.Seats));
    }

    [TestMethod, TestCategory("Concurrency")]
    public async Task ExhaustedMemberIsSkippedAndReplayDoesNotPromoteTwice()
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var first = app.CreateClient();
        using var next = app.CreateClient();
        var ownerId = await Login(owner);
        var firstId = await Login(first, 1);
        var nextId = await Login(next);
        var lesson = await NewClass(1);
        var path = $"/enrollments/{(await Book(owner, lesson))["id"]}/cancel";
        await Join(first, lesson);
        await Join(next, lesson);
        await Book(first, await NewClass());
        var replies = await Task.WhenAll(Send(owner, path, post: true), Send(owner, path, post: true));
        Assert.IsTrue(JsonNode.DeepEquals(replies[0], replies[1]));
        await using var db = OpenDatabase();
        Assert.AreEqual(nextId, (await db.Enrollments.SingleAsync(x => x.ClassId == lesson && x.Status == "active")).UserId);
        Assert.AreEqual(5, (await db.Passes.SingleAsync(x => x.UserId == ownerId)).RemainingVisits);
        Assert.AreEqual(0, (await db.Passes.SingleAsync(x => x.UserId == firstId)).RemainingVisits);
        Assert.AreEqual(4, (await db.Passes.SingleAsync(x => x.UserId == nextId)).RemainingVisits);
    }

    private sealed class StopBeforePromotion : SaveChangesInterceptor
    {
        private int _writes;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (++_writes == 2)
                throw new IOException("Simulated failure");

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    [TestMethod, TestCategory("Rollback")]
    public async Task FailureInsideCancellationRollsBackBeforeRetry()
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var first = app.CreateClient();
        var ownerId = await Login(owner);
        var waiterId = await Login(first);
        var lesson = await NewClass(1);
        var booking = (await Book(owner, lesson))["id"]!.GetValue<long>();
        await Join(first, lesson);
        var options = new DbContextOptionsBuilder<ClubDbContext>()
            .UseNpgsql(TestDatabase.PostgresConnectionString)
            .AddInterceptors(new StopBeforePromotion());
        var cancel = new CancelBookingCommand(Transactions(options.Options), TimeProvider.System);
        await Assert.ThrowsExactlyAsync<IOException>(() => cancel.ExecuteAsync(ownerId, booking, default));
        await using var check = OpenDatabase();
        Assert.AreEqual("active", (await check.Enrollments.SingleAsync(x => x.ClassId == lesson)).Status);
        Assert.AreEqual("waiting", (await check.Waitlist.SingleAsync(x => x.ClassId == lesson)).Status);
        Assert.AreEqual(4, (await check.Passes.SingleAsync(x => x.UserId == ownerId)).RemainingVisits);
        Assert.AreEqual(5, (await check.Passes.SingleAsync(x => x.UserId == waiterId)).RemainingVisits);
        await Send(owner, $"/enrollments/{booking}/cancel", post: true);
        Assert.AreEqual(waiterId, await check.Enrollments.Where(x => x.ClassId == lesson && x.Status == "active")
            .Select(x => x.UserId).SingleAsync());
    }

    [TestMethod, TestCategory("Concurrency")]
    public async Task ExitAndPromotionCannotBothWin()
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var member = app.CreateClient();
        var ownerId = await Login(owner);
        var userId = await Login(member);
        var lesson = await NewClass(1);
        var booking = (await Book(owner, lesson))["id"]!.GetValue<long>();
        var input = new BookingInput { ClassId = lesson, Seats = 1 };
        var transactions = Transactions();
        var exit = new LeaveWaitlistCommand(transactions, TimeProvider.System);
        var cancellation = new CancelBookingCommand(transactions, TimeProvider.System);
        var join = new JoinWaitlistCommand(transactions, TimeProvider.System);
        var entry = await join.ExecuteAsync(userId, input, "request", default);
        async Task<bool> Leave()
        {
            try
            {
                await exit.ExecuteAsync(userId, entry.Id, default);
                return true;
            }
            catch (BookingConflictException e) when (e.Reason == BookingConflictReason.AlreadyPromoted)
            {
                return false;
            }
        }

        var cancel = cancellation.ExecuteAsync(ownerId, booking, default);
        var leaving = Leave();
        await Task.WhenAll(cancel, leaving);
        var exited = await leaving;
        await using var check = OpenDatabase();
        Assert.AreEqual(exited ? "cancelled" : "promoted", (await check.Waitlist.SingleAsync(x => x.Id == entry.Id)).Status);
        Assert.AreEqual(exited ? 5 : 4, (await check.Passes.SingleAsync(x => x.UserId == userId)).RemainingVisits);
        Assert.AreEqual(exited ? 0 : 1, await check.Enrollments.CountAsync(x => x.ClassId == lesson && x.Status == "active"));
    }

    [TestMethod]
    public async Task PromotionUsesTheRefundWhenOwnerAlsoWaitsForGuests()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var userId = await Login(member, 2);
        var lesson = await NewClass(2);
        var booking = (await Book(member, lesson, 2))["id"]!.GetValue<long>();
        var oversized = await Send(member, "/enrollments/waitlist", 409, new { classId = lesson, seats = 3 }, "group");
        Assert.AreEqual("group-too-large", oversized["reason"]!.ToString());
        await Join(member, lesson, 2);
        var duplicate = await Send(member, "/enrollments/waitlist", 409, new { classId = lesson, seats = 2 }, "group");
        Assert.AreEqual("already-waiting", duplicate["reason"]!.ToString());
        var resize = new ResizeBookingCommand(Transactions(), TimeProvider.System);
        var card = await resize.ExecuteAsync(userId, booking, 1, default);
        Assert.AreEqual(1, card.Pass.RemainingVisits);
        await Send(member, $"/enrollments/{booking}/cancel", post: true);
        await using var check = OpenDatabase();
        Assert.AreEqual(0, (await check.Passes.SingleAsync(x => x.UserId == userId)).RemainingVisits);
        Assert.AreEqual(2, (await check.Enrollments.SingleAsync(x => x.ClassId == lesson && x.Status == "active")).Seats);
    }

    [TestMethod]
    public async Task CapacityCutDropsImpossibleGroupWithoutBlockingTheNext()
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var first = app.CreateClient();
        using var next = app.CreateClient();
        await Login(owner);
        var firstId = await Login(first);
        var nextId = await Login(next);
        var lesson = await NewClass(3);
        var receipt = await Book(owner, lesson, 2);
        await Join(first, lesson, 3);
        await Join(next, lesson, 2);

        await using var db = OpenDatabase();
        var item = await db.Classes.SingleAsync(x => x.Id == lesson);
        item.Capacity = 2;
        await db.SaveChangesAsync();
        await Send(owner, $"/enrollments/{receipt["id"]}/cancel", post: true);
        var queue = await db.Waitlist.Where(x => x.ClassId == lesson).ToDictionaryAsync(x => x.UserId);
        Assert.AreEqual("cancelled", queue[firstId].Status);
        Assert.AreEqual("promoted", queue[nextId].Status);
        var active = await db.Enrollments.SingleAsync(x => x.ClassId == lesson && x.Status == "active");
        Assert.AreEqual(nextId, active.UserId);
        Assert.AreEqual(2, active.Seats);
        Assert.AreEqual(5, (await db.Passes.SingleAsync(x => x.UserId == firstId)).RemainingVisits);
        Assert.AreEqual(3, (await db.Passes.SingleAsync(x => x.UserId == nextId)).RemainingVisits);
    }
}
