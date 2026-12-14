using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Shared;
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
        var booking = await new CreateBookingCommand(transactions, new RequestClock(clock)).ExecuteAsync(user, input, "boundary", default);
        clock.Now = now.AddTicks(elapsedTicks);
        var refund = await new CancelBookingCommand(transactions, new RequestClock(clock)).ExecuteAsync(user, booking.Id, default);
        Assert.AreEqual(expected, refund.RefundedVisits);
        clock.Now = now.AddDays(1);
        await using var after = OpenDatabase();
        var restarted = Transactions();
        Assert.AreEqual(refund, await new CancelBookingCommand(restarted, new RequestClock(clock)).ExecuteAsync(user, booking.Id, default));
        Assert.AreEqual(booking, await new CreateBookingCommand(restarted, new RequestClock(clock)).ExecuteAsync(user, input, "boundary", default));
        Assert.AreEqual(3 + expected, (await new GetBookingQuery(after).ExecuteAsync(user, booking.Id, default)).Pass.RemainingVisits);
    }

    [TestMethod, TestCategory("Concurrency")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RefundUsesRequestTimeButAnAlreadyStartedClassBlocksCancellation(bool started)
    {
        var before = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12));
        var clock = new Clock(before);
        await using var factory = new ApiApplicationFactory();
        await using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var member = app.CreateClient();
        await Login(member);
        var lesson = await NewClass(start: before.UtcDateTime.AddHours(2));
        var booking = await Book(member, lesson, 2);
        var path = $"/enrollments/{booking["id"]}";

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        await using var db = OpenDatabase();
        await using var hold = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT id FROM classes WHERE id = {lesson} FOR UPDATE", ct);
        var request = Send(member, path + "/cancel", started ? 409 : 200, post: true);
        await using var blocked = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))
            """, (NpgsqlConnection)db.Database.GetDbConnection());
        while (!((bool)(await blocked.ExecuteScalarAsync(ct))!))
            await Task.Delay(10, ct);

        clock.Now = started ? before.AddHours(2) : before.AddSeconds(1);
        await hold.CommitAsync(ct);
        var result = await request.WaitAsync(ct);
        if (started)
            Assert.AreEqual("class-started", result["reason"]!.ToString());
        else
            Assert.AreEqual(2, result["refundedVisits"]!.GetValue<int>());
        var card = await Send(member, path);
        Assert.AreEqual(started ? "active" : "cancelled", card["status"]!.ToString());
        Assert.AreEqual(started ? 3 : 5, card["pass"]!["remainingVisits"]!.GetValue<int>());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PassValidityUsesTheRequestDayAcrossUtcMidnight(bool resize)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member);
        var midnight = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1));
        var lesson = await NewClass(start: midnight.UtcDateTime.AddHours(4));
        var id = resize ? (await Book(member, lesson))["id"]!.GetValue<long>() : 0;
        var clock = new Clock(midnight.AddSeconds(-1));
        var request = new RequestClock(clock);
        clock.Now = midnight;
        if (resize)
        {
            await new ResizeBookingCommand(Transactions(), request).ExecuteAsync(user, id, 2, default);
        }
        else
        {
            var input = new BookingInput { ClassId = lesson, Seats = 2 };
            await new CreateBookingCommand(Transactions(), request).ExecuteAsync(user, input, "midnight", default);
        }

        await using var db = OpenDatabase();
        Assert.AreEqual(2, (await db.Enrollments.SingleAsync(x => x.ClassId == lesson)).Seats);
        Assert.AreEqual(3, (await db.Passes.SingleAsync(x => x.UserId == user)).RemainingVisits);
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
