using DataAccessLayer;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using WebApi.Auth;
using WebApi.Features.Schedule.Contracts;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Schedule.Queries;

public sealed class GetScheduleQuery(ClubDbContext db, JwtOptions jwt)
{
    public async Task<SchedulePage?> ExecuteAsync(long userId, ScheduleRequest request, CancellationToken ct)
    {
        var cursor = new ScheduleCursor(jwt, request);
        var classes = FilterClasses(request);
        if (request.ContinuationToken is { } token)
        {
            if (!cursor.TryDecode(token, out var time, out var id))
                return null;

            classes = classes.Where(x => EF.Functions.GreaterThan(
                ValueTuple.Create(x.StartsAt, x.Id), ValueTuple.Create(time, id)));
        }

        // решение: ID исключает пропуски при совпадении времени старта.
        var rows = await classes.OrderBy(x => x.StartsAt).ThenBy(x => x.Id)
            .Take(request.Limit + 1)
            .Select(x => new ScheduleRow(x.Id, x.Title, x.StartsAt, x.DurationMinutes,
                new RoomInfo(x.RoomId, x.Room.Name), x.Capacity,
                Math.Max(0, x.Capacity - x.Enrollments.Where(e => e.Status == Enrollment.Active).Sum(e => e.Seats)),
                x.Enrollments.Where(e => e.Status == Enrollment.Active && e.UserId == userId).Sum(e => e.Seats)))
            .ToListAsync(ct);
        if (rows.Count <= request.Limit)
            return new SchedulePage(rows, null);

        rows.RemoveAt(request.Limit);
        return new SchedulePage(rows, cursor.Encode(rows[^1].StartsAt, rows[^1].ClassId));
    }

    private IQueryable<Class> FilterClasses(ScheduleRequest request)
    {
        var lower = Ceiling(request.From!.Value);
        var upper = Ceiling(request.To!.Value);
        var classes = db.Classes.Where(x => x.StartsAt >= lower && x.StartsAt < upper);
        return request.RoomId is long roomId ? classes.Where(x => x.RoomId == roomId) : classes;
    }

    // решение: обе границы [from, to) округляем вверх до представимой микросекунды PostgreSQL.
    private static DateTime Ceiling(DateTime value) =>
        new(Math.Min(DateTime.MaxValue.Ticks, (value.Ticks + 9) / 10 * 10), DateTimeKind.Utc);
}
