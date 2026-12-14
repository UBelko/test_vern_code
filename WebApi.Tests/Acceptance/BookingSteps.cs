using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Reqnroll;

namespace WebApi.Tests.Acceptance;

[Binding]
public sealed class BookingSteps : ClubScenario
{
    private readonly ApiApplicationFactory _app = new();
    private readonly DateTime _start = DateTime.UtcNow.Date.AddDays(120);
    private HttpClient _owner = null!;
    private HttpClient _waiter = null!;
    private long _lesson;
    private long _room;
    private long _user;
    private long _entry;
    private JsonObject _receipt = null!;
    private JsonObject _response = null!;
    private string BookingPath => $"/enrollments/{_receipt["id"]}";
    private string ReportPath => $"/analytics/load?from={_start:yyyy-MM-dd}&to={_start:yyyy-MM-dd}&roomId={_room}";

    [Given("вместимость занятия {int}, остаток посещений {int}")]
    public async Task StartBooking(int capacity, int visits)
    {
        _owner = _app.CreateClient();
        _user = await Login(_owner, visits);
        _lesson = await NewClass(capacity, _start);
        await using var db = OpenDatabase();
        _room = await db.Classes.Where(x => x.Id == _lesson).Select(x => x.RoomId).SingleAsync();
    }

    [Given("клиент забронировал {int} места")]
    public async Task Purchase(int seats) => _receipt = await Book(_owner, _lesson, seats, "first");

    [When("клиент меняет число мест на {int}")]
    public async Task Resize(int seats) => await Send(_owner, BookingPath + "/seats", 200, new { seats });

    [When("повторяет исходный запрос на покупку")]
    public async Task Replay() => _response = await Book(_owner, _lesson, _receipt["seats"]!.GetValue<int>(), "first");

    [Then("ответ совпадает с первой покупкой")]
    public void CheckReceipt() => Assert.IsTrue(JsonNode.DeepEquals(_receipt, _response));

    [When("клиент пытается увеличить бронь до {int} мест")]
    public async Task TryIncrease(int seats) =>
        _response = await Send(_owner, BookingPath + "/seats", 409, new { seats });

    [Then("клуб отклоняет изменение с причиной {string}")]
    public void CheckConflict(string reason) => Assert.AreEqual(reason, _response["reason"]!.ToString());

    [Then("в действующей брони {int} места, остаток посещений {int}")]
    public async Task CheckPurchase(int seats, int remaining)
    {
        var card = await Send(_owner, BookingPath);
        Assert.AreEqual("active", card["status"]!.ToString());
        Assert.AreEqual(seats, card["seats"]!.GetValue<int>());
        Assert.AreEqual(remaining, card["pass"]!["remainingVisits"]!.GetValue<int>());
        await using var db = OpenDatabase();
        var booking = await db.Enrollments.SingleAsync(x => x.ClassId == _lesson);
        Assert.AreEqual(_receipt["id"]!.GetValue<long>(), booking.Id);
        Assert.AreEqual(seats, booking.Seats);
        Assert.AreEqual(remaining, (await db.Passes.SingleAsync(x => x.UserId == _user)).RemainingVisits);
    }

    [Given("второй клиент ждёт {int} места")]
    public async Task JoinQueue(int seats)
    {
        _waiter = _app.CreateClient();
        await Login(_waiter);
        var entry = await Send(_waiter, "/enrollments/waitlist", 201, new { classId = _lesson, seats }, "queue");
        _entry = entry["id"]!.GetValue<long>();
    }

    [When("второй клиент выходит из очереди")]
    public async Task LeaveQueue() => await Send(_waiter, $"/enrollments/waitlist/{_entry}/cancel", post: true);

    [When("владелец отменяет бронь")]
    public async Task Cancel() => await Send(_owner, BookingPath + "/cancel", post: true);

    [Then("в расписании второго клиента своих мест {int}, свободных {int}")]
    public async Task CheckSchedule(int mine, int free)
    {
        var path = $"/schedule?from={_start:O}&to={_start.AddHours(1):O}&roomId={_room}";
        var row = (await Send(_waiter, path))["items"]!.AsArray().Single()!;
        Assert.AreEqual(_lesson, row["classId"]!.GetValue<long>());
        Assert.AreEqual(mine, row["mySeats"]!.GetValue<int>());
        Assert.AreEqual(free, row["freeSeats"]!.GetValue<int>());
    }

    [Then("клиент не имеет доступа к отчёту")]
    public async Task DenyMemberAccess() => await Send(_owner, ReportPath, 403);

    [Then("в отчёте администратора занято {int} места из {int}")]
    public async Task CheckLoad(int booked, int capacity)
    {
        using var admin = _app.CreateClient();
        await Login(admin, role: "admin");
        var row = (await Send(admin, ReportPath))["items"]!.AsArray().Single()!;
        Assert.AreEqual(booked, row["bookedSeats"]!.GetValue<int>());
        Assert.AreEqual(capacity, row["totalCapacity"]!.GetValue<int>());
    }

    [AfterScenario]
    public Task CloseHost() => _app.DisposeAsync().AsTask();
}
