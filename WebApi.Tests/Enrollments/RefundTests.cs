using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests.Enrollments;

[TestClass, TestCategory("Integration"), TestCategory("Enrollments")]
public sealed class RefundTests : ClubScenario
{
    [TestMethod, TestCategory("Rollback")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ExternalTopUpCannotOverflowRefundOrPartiallyReleaseSeats(bool cancel)
    {
        await using var app = new ApiApplicationFactory();
        using var owner = app.CreateClient();
        using var waiting = app.CreateClient();
        var user = await Login(owner);
        var other = await Login(waiting);
        var lesson = await NewClass(2);
        var receipt = await Book(owner, lesson, 2);
        await Send(waiting, "/enrollments/waitlist", 201, new { classId = lesson, seats = 1 }, "wait");

        await using var db = OpenDatabase();
        var pass = await db.Passes.SingleAsync(x => x.UserId == user);
        pass.RemainingVisits = int.MaxValue;
        await db.SaveChangesAsync();

        var path = $"/enrollments/{receipt["id"]}";
        var failure = cancel
            ? await Send(owner, path + "/cancel", 409, post: true)
            : await Send(owner, path + "/seats", 409, new { seats = 1 });
        Assert.AreEqual("pass-balance-overflow", failure["reason"]!.ToString());
        var card = await Send(owner, path);
        Assert.AreEqual("active", card["status"]!.ToString());
        Assert.AreEqual(2, card["seats"]!.GetValue<int>());
        Assert.AreEqual(int.MaxValue, card["pass"]!["remainingVisits"]!.GetValue<int>());
        Assert.AreEqual("waiting", (await db.Waitlist.SingleAsync(x => x.ClassId == lesson)).Status);
        Assert.AreEqual(5, (await db.Passes.SingleAsync(x => x.UserId == other)).RemainingVisits);
        Assert.AreEqual(1, await db.Enrollments.CountAsync(x => x.ClassId == lesson));

        pass.RemainingVisits -= 2;
        await db.SaveChangesAsync();
        await Send(owner, path + "/cancel", post: true);
        await db.Entry(pass).ReloadAsync();
        Assert.AreEqual(int.MaxValue, pass.RemainingVisits);
    }
}
