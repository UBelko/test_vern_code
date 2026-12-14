using DataAccessLayer.Entities;

namespace WebApi.Tests.Domain;

[TestClass, TestCategory("Unit"), TestCategory("Domain")]
public sealed class BookingRulesTests
{
    private static readonly DateTime Now = new DateTime(2026, 12, 14, 8, 0, 0, DateTimeKind.Utc).AddTicks(19);
    private static readonly BookingTime Time = new(Now, Now);

    private static Class Lesson() => new() { Id = 3, Capacity = 4, StartsAt = Now.AddHours(3) };

    private static Pass Membership(int visits) =>
        new() { UserId = 7, ValidUntil = DateOnly.FromDateTime(Now), RemainingVisits = visits };

    [TestMethod, TestCategory("Enrollments")]
    public void ResizeAndCancelPreserveTheOriginalPurchase()
    {
        var pass = Membership(4);
        var booking = Enrollment.Issue(Lesson(), pass, 1, 4, Time, "key");
        Assert.AreEqual(Now.AddTicks(-9), booking.CreatedAt);
        Assert.AreEqual(0, booking.ChangeSize(3, Time, 3, pass));
        Assert.AreEqual(1, pass.RemainingVisits);
        Assert.AreEqual(1, booking.RequestedSeats);
        Assert.AreEqual("key", booking.RequestHash);
        Assert.AreEqual(3, booking.Cancel(Time));
        Assert.AreEqual(0, booking.Cancel(new BookingTime(Now.AddDays(1), Now.AddDays(1))));
        Assert.AreEqual(3, booking.RefundedVisits);
    }

    [TestMethod, TestCategory("Enrollments")]
    public void InvalidOwnerCannotPayForAnIncrease()
    {
        var pass = Membership(4);
        var booking = Enrollment.Issue(Lesson(), pass, 1, 4, Time);
        var other = Membership(4);
        other.UserId++;
        Assert.ThrowsExactly<InvalidOperationException>(() => booking.ChangeSize(2, Time, 3, other));
        Assert.AreEqual(1, booking.Seats);
        Assert.AreEqual(3, pass.RemainingVisits);
        Assert.AreEqual(4, other.RemainingVisits);
    }

    [TestMethod, TestCategory("Waitlist")]
    public void ExpiredPassStopsPromotionWithoutDebit()
    {
        var lesson = Lesson();
        var pass = Membership(4);
        var entry = WaitlistEntry.Join(lesson, pass.UserId, 2, 0, 1, "key", Now);
        pass.ValidUntil = pass.ValidUntil.AddDays(-1);
        Assert.IsNull(entry.Promote(lesson, pass, 2, Now));
        Assert.AreEqual(WaitlistEntry.Cancelled, entry.Status);
        Assert.AreEqual(4, pass.RemainingVisits);
        Assert.IsFalse(entry.Leave());
    }
}
