using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests.Analytics;

[TestClass, TestCategory("Integration"), TestCategory("Analytics")]
public sealed class LoadTests : ClubScenario
{
    [TestMethod]
    public async Task OnlyAdminSeesCapacityOnceIncludingLessonsWithNoBookings()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        using var admin = app.CreateClient();
        await Login(member, 10);
        await Login(admin, role: "admin");
        var day = DateTime.UtcNow.Date.AddDays(45);
        var id = await NewClass(10, day);
        await using var db = OpenDatabase();
        var room = await db.Classes.Where(x => x.Id == id).Select(x => x.RoomId).SingleAsync();
        Class Extra(DateTime at, bool cancelled = false) => new()
        {
            RoomId = room,
            Capacity = 12,
            StartsAt = at,
            DurationMinutes = 90,
            Title = "Climbing",
            IsCancelled = cancelled
        };
        db.Classes.AddRange(Extra(day.AddHours(23)), Extra(day.AddHours(12), true), Extra(day.AddDays(1)));
        await db.SaveChangesAsync();
        await Book(member, id, 2);
        await Book(member, id, 3);
        var cancelled = await Book(member, id);
        await Send(member, $"/enrollments/{cancelled["id"]}/cancel", post: true);
        var path = $"/analytics/load?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&roomId={room}";
        await Send(member, path, 403);
        var row = (await Send(admin, path))["items"]!.AsArray().Single()!;
        Assert.AreEqual(2, row["classesCount"]!.GetValue<int>());
        Assert.AreEqual(22, row["totalCapacity"]!.GetValue<int>());
        Assert.AreEqual(5, row["bookedSeats"]!.GetValue<int>());
        Assert.AreEqual(day.ToString("yyyy-MM-dd"), row["date"]!.ToString());
        await Send(admin, "/analytics/load?from=2026-03-01T00:00:00&to=2026-03-01", 400);
        var none = await Send(admin, "/analytics/load?from=2026-03-01&to=2026-03-01&roomId=-1");
        Assert.AreEqual(0, none["items"]!.AsArray().Count);
    }
}
