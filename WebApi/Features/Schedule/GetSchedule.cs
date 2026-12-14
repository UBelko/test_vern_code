using AutoMapper.QueryableExtensions;
using DataAccessLayer;
using Microsoft.EntityFrameworkCore;
using WebApi.Auth;

namespace WebApi.Features.Schedule;

public sealed record ScheduleRow(long ClassId, string Title, DateTime StartsAt, int DurationMinutes,
    RoomInfo Room, int Capacity, int FreeSeats, int MySeats);

public sealed record SchedulePage(List<ScheduleRow> Items, string? ContinuationToken);

public sealed class GetSchedule(ClubDbContext db, JwtOptions jwt, AutoMapper.IConfigurationProvider projection)
{
    public async Task<SchedulePage?> ExecuteAsync(long userId, ScheduleRequest request, CancellationToken ct)
    {
        var first = request.From!.Value;
        var end = request.To!.Value;
        var roomId = request.RoomId;
        var limit = request.Limit;
        var continuationToken = request.ContinuationToken;
        var cursor = new ScheduleCursor(jwt, first, end, roomId);
        var lower = Ceiling(first);
        var upper = Ceiling(end);
        var classes = db.Classes.Where(x => x.StartsAt >= lower && x.StartsAt < upper);
        if (roomId.HasValue)
            classes = classes.Where(x => x.RoomId == roomId.Value);
        if (continuationToken != null)
        {
            if (!cursor.TryDecode(continuationToken, out var time, out var id))
                return null;

            classes = classes.Where(x => EF.Functions.GreaterThan(
                ValueTuple.Create(x.StartsAt, x.Id), ValueTuple.Create(time, id)));
        }

        // решение: второй ключ исключает пропуски на границе страницы при одинаковом времени начала.
        var rows = await classes.OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Take(limit + 1)
            .ProjectTo<ScheduleRow>(projection, new { userId })
            .ToListAsync(ct);
        string? token = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(limit);
            token = cursor.Encode(rows[^1].StartsAt, rows[^1].ClassId);
        }

        return new SchedulePage(rows, token);
    }

    // решение: обе границы [from, to) округляем вверх до представимой микросекунды PostgreSQL.
    private static DateTime Ceiling(DateTime value) =>
        new(Math.Min(DateTime.MaxValue.Ticks, (value.Ticks + 9) / 10 * 10), DateTimeKind.Utc);
}
