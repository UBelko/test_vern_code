using AutoMapper.QueryableExtensions;
using DataAccessLayer;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using WebApi.Auth;
using WebApi.Features.Schedule.Contracts;

namespace WebApi.Features.Schedule.Queries;

public sealed class GetScheduleQuery(ClubDbContext db, JwtOptions jwt, AutoMapper.IConfigurationProvider projection)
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

        // решение: второй ключ исключает пропуски на границе страницы при одинаковом времени начала.
        var rows = await classes.OrderBy(x => x.StartsAt).ThenBy(x => x.Id)
            .Take(request.Limit + 1)
            .ProjectTo<ScheduleRow>(projection, new { userId })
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
