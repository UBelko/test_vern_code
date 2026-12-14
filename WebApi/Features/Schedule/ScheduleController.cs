using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DataAccessLayer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApi.Auth;

namespace WebApi.Features.Schedule;

public sealed record ScheduleRow(long ClassId, string Title, DateTime StartsAt, int DurationMinutes,
    RoomInfo Room, int Capacity, int FreeSeats, int MySeats);

public sealed record SchedulePage(List<ScheduleRow> Items, string? ContinuationToken);

[Route("schedule")]
public sealed class ScheduleController(ClubDbContext db, JwtOptions jwt) : ClubController
{
    private static readonly string[] Formats =
        ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    [HttpGet]
    [ProducesResponseType<SchedulePage>(200)]
    public async Task<ActionResult<SchedulePage>> List(
        [FromQuery, Required] string from, [FromQuery, Required] string to,
        CancellationToken ct, [FromQuery] long? roomId = null, [FromQuery, Range(1, 100)] int limit = 20,
        [FromQuery] string? continuationToken = null)
    {
        if (!Instant(from, out var first) || !Instant(to, out var end) || first >= end ||
            (roomId == null && Request.Query.ContainsKey("roomId")) ||
            (continuationToken == null && Request.Query.ContainsKey("continuationToken")))
            return Problem(statusCode: 400);

        var cursor = new ScheduleCursor(jwt, first, end, roomId);
        var lower = Ceiling(first);
        var upper = Ceiling(end);
        var classes = db.Classes.Where(x => x.StartsAt >= lower && x.StartsAt < upper);
        if (roomId.HasValue)
            classes = classes.Where(x => x.RoomId == roomId.Value);
        if (continuationToken != null)
        {
            if (!cursor.TryDecode(continuationToken, out var time, out var id))
                return Problem(statusCode: 400);

            // решение: ID разрешает совпадение времени двух разных занятий.
            classes = classes.Where(x => EF.Functions.GreaterThan(
                ValueTuple.Create(x.StartsAt, x.Id), ValueTuple.Create(time, id)));
        }

        var user = CurrentUserId;
        var rows = await classes.OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Take(limit + 1)
            .Select(x => new ScheduleRow(x.Id, x.Title, x.StartsAt, x.DurationMinutes,
                new RoomInfo(x.RoomId, x.Room.Name), x.Capacity,
                Math.Max(0, x.Capacity - x.Enrollments.Where(e => e.Status == "active").Sum(e => e.Seats)),
                x.Enrollments.Where(e => e.Status == "active" && e.UserId == user).Sum(e => e.Seats)))
            .ToListAsync(ct);
        string? token = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(limit);
            token = cursor.Encode(rows[^1].StartsAt, rows[^1].ClassId);
        }

        return new SchedulePage(rows, token);
    }

    private static bool Instant(string value, out DateTime utc)
    {
        var valid = DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var parsed);
        utc = parsed.UtcDateTime;
        return valid;
    }

    // решение: обе границы [from, to) округляем вверх до представимой микросекунды PostgreSQL.
    private static DateTime Ceiling(DateTime value) =>
        new(Math.Min(DateTime.MaxValue.Ticks, (value.Ticks + 9) / 10 * 10), DateTimeKind.Utc);
}
