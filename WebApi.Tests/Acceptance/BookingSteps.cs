using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Reqnroll;

namespace WebApi.Tests.Acceptance;

[Binding]
public sealed class BookingSteps : ClubScenario
{
    private const string BookingKey = "first";
    private readonly ApiApplicationFactory _app = new();
    private DateTime _start;
    private HttpClient _owner = null!;
    private HttpClient _waiter = null!;
    private HttpClient _admin = null!;
    private long _lesson;
    private long _room;
    private long _user;
    private long _entry;
    private JsonObject _receipt = null!;
    private JsonObject _response = null!;
    private string BookingPath => $"/enrollments/{_receipt["id"]}";
    private string ReportPath => $"/analytics/load?from={_start:yyyy-MM-dd}&to={_start:yyyy-MM-dd}&roomId={_room}";

    [Given("клиент вошёл в систему, остаток посещений {int}")]
    public async Task SignIn(int visits)
    {
        _owner = _app.CreateClient();
        _user = await Login(_owner, visits);
    }

    [Given("до начала занятия {int} минут, всего мест {int}")]
    public async Task ScheduleClass(int minutes, int capacity)
    {
        _start = DateTime.UtcNow.AddMinutes(minutes);
        _lesson = await NewClass(capacity, _start);
        await using var db = OpenDatabase();
        _room = await db.Classes.Where(x => x.Id == _lesson).Select(x => x.RoomId).SingleAsync();
    }

    [Given("клиент забронировал {int} места")]
    public async Task Purchase(int seats) => _receipt = await Book(_owner, _lesson, seats, BookingKey);

    [When("клиент выбирает занятие в расписании и бронирует {int} место/места")]
    public async Task BookFromSchedule(int seats)
    {
        var row = await ScheduleRow(_owner);
        Assert.IsTrue(row["freeSeats"]!.GetValue<int>() >= seats);
        _receipt = await Book(_owner, row["classId"]!.GetValue<long>(), seats, BookingKey);
    }

    [When("клиент пытается забронировать {int} места")]
    public async Task TryPurchase(int seats) =>
        _response = await Send(_owner, "/enrollments", 409, new { classId = _lesson, seats }, "attempt");

    [Then("бронь и заявка в очередь не созданы, остаток посещений {int}")]
    public async Task CheckRejectedPurchase(int remaining)
    {
        await using var db = OpenDatabase();
        Assert.IsFalse(await db.Enrollments.AnyAsync(x => x.UserId == _user));
        Assert.IsFalse(await db.Waitlist.AnyAsync(x => x.UserId == _user));
        Assert.AreEqual(remaining, (await db.Passes.SingleAsync(x => x.UserId == _user)).RemainingVisits);
    }

    [When("клиент меняет число мест на {int}")]
    public async Task Resize(int seats) => await Send(_owner, BookingPath + "/seats", 200, new { seats });

    [When("повторяет исходный запрос на покупку")]
    public async Task Replay() => _response = await Book(_owner, _lesson, _receipt["seats"]!.GetValue<int>(), BookingKey);

    [Then("ответ совпадает с первой покупкой")]
    public void CheckReceipt() => Assert.IsTrue(JsonNode.DeepEquals(_receipt, _response));

    [When("клиент пытается увеличить бронь до {int} мест")]
    public async Task TryIncrease(int seats) =>
        _response = await Send(_owner, BookingPath + "/seats", 409, new { seats });

    [Then("причина отказа {string}")]
    public void CheckConflict(string reason) => Assert.AreEqual(reason, _response["reason"]!.ToString());

    [Then("в активной брони {int} место, остаток посещений {int}")]
    [Then("в активной брони {int} места, остаток посещений {int}")]
    public async Task CheckPurchase(int seats, int remaining)
    {
        var card = await Send(_owner, BookingPath);
        Assert.AreEqual(_lesson, card["class"]!["id"]!.GetValue<long>());
        Assert.AreEqual("active", card["status"]!.ToString());
        Assert.AreEqual(seats, card["seats"]!.GetValue<int>());
        Assert.AreEqual(remaining, card["pass"]!["remainingVisits"]!.GetValue<int>());
        await using var db = OpenDatabase();
        var booking = await db.Enrollments.SingleAsync(x => x.ClassId == _lesson);
        Assert.AreEqual(_receipt["id"]!.GetValue<long>(), booking.Id);
        Assert.AreEqual(seats, booking.Seats);
        Assert.AreEqual(remaining, (await db.Passes.SingleAsync(x => x.UserId == _user)).RemainingVisits);
    }

    [Given("второй клиент вошёл в систему")]
    public async Task SignInSecondClient()
    {
        _waiter = _app.CreateClient();
        await Login(_waiter);
    }

    [When("второй клиент пытается забронировать {int} места")]
    public async Task TrySecondPurchase(int seats) =>
        _response = await Send(_waiter, "/enrollments", 409, new { classId = _lesson, seats }, "attempt");

    [Given("второй клиент ждёт {int} места")]
    [When("второй клиент встаёт в очередь на {int} места")]
    public async Task JoinQueue(int seats)
    {
        var entry = await Send(_waiter, "/enrollments/waitlist", 201, new { classId = _lesson, seats }, "queue");
        Assert.AreEqual(1, entry["position"]!.GetValue<int>());
        _entry = entry["id"]!.GetValue<long>();
    }

    [When("второй клиент выходит из очереди")]
    public async Task LeaveQueue() => await Send(_waiter, $"/enrollments/waitlist/{_entry}/cancel", post: true);

    [When("владелец отменяет бронь")]
    public async Task Cancel() => _response = await Send(_owner, BookingPath + "/cancel", post: true);

    [Then("бронь отменена, возвращено посещений {int}, остаток посещений {int}")]
    public async Task CheckCancellation(int refund, int remaining)
    {
        Assert.AreEqual("cancelled", _response["status"]!.ToString());
        Assert.AreEqual(refund, _response["refundedVisits"]!.GetValue<int>());
        var card = await Send(_owner, BookingPath);
        Assert.AreEqual("cancelled", card["status"]!.ToString());
        Assert.AreEqual(remaining, card["pass"]!["remainingVisits"]!.GetValue<int>());
    }

    private async Task<JsonNode> ScheduleRow(HttpClient client)
    {
        var path = $"/schedule?from={_start.Date:O}&to={_start.Date.AddDays(1):O}&roomId={_room}";
        var row = (await Send(client, path))["items"]!.AsArray().Single()!;
        Assert.AreEqual(_lesson, row["classId"]!.GetValue<long>());
        return row;
    }

    [Then("в расписании клиента своих мест {int}, свободных {int}")]
    public Task CheckOwnerSchedule(int mine, int free) => CheckSchedule(_owner, mine, free);

    [Then("в расписании второго клиента своих мест {int}, свободных {int}")]
    public Task CheckWaiterSchedule(int mine, int free) => CheckSchedule(_waiter, mine, free);

    private async Task CheckSchedule(HttpClient client, int mine, int free)
    {
        var row = await ScheduleRow(client);
        Assert.AreEqual(mine, row["mySeats"]!.GetValue<int>());
        Assert.AreEqual(free, row["freeSeats"]!.GetValue<int>());
    }

    [Then("клиент не имеет доступа к отчёту")]
    public async Task DenyMemberAccess() => await Send(_owner, ReportPath, 403);

    [When("администратор входит в систему и запрашивает отчёт по залу за день занятия")]
    public async Task RequestLoad()
    {
        _admin = _app.CreateClient();
        await Login(_admin, role: "admin");
        _response = await Send(_admin, ReportPath);
    }

    [Then("в отчёте одно занятие, занято {int} места из {int}")]
    public void CheckLoad(int booked, int capacity)
    {
        var row = _response["items"]!.AsArray().Single()!;
        Assert.AreEqual(_room, row["room"]!["id"]!.GetValue<long>());
        Assert.AreEqual(_start.ToString("yyyy-MM-dd"), row["date"]!.ToString());
        Assert.AreEqual(1, row["classesCount"]!.GetValue<int>());
        Assert.AreEqual(booked, row["bookedSeats"]!.GetValue<int>());
        Assert.AreEqual(capacity, row["totalCapacity"]!.GetValue<int>());
    }

    [Then("карточка брони клиента недоступна администратору")]
    public async Task DenyAdminAccessToBooking() => await Send(_admin, BookingPath, 404);

    [AfterScenario]
    public Task CloseHost() => _app.DisposeAsync().AsTask();
}
