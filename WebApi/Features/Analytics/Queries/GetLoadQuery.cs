using DataAccessLayer;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Analytics.Contracts;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Analytics.Queries;

public sealed class GetLoadQuery(ClubDbContext db)
{
    public async Task<LoadReport> ExecuteAsync(LoadRequest request, CancellationToken ct)
    {
        // решение: сначала суммируем места по занятию, чтобы не умножать вместимость на число броней.
        var rows = await FilterClasses(request).Select(x => new
        {
            Date = DateOnly.FromDateTime(x.StartsAt),
            x.RoomId,
            x.Room.Name,
            x.Capacity,
            Seats = x.Enrollments.Where(e => e.Status == Enrollment.Active).Sum(e => e.Seats)
        })
            .GroupBy(x => new { x.Date, x.RoomId, x.Name })
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.RoomId)
            .Select(g => new LoadRow(g.Key.Date, new RoomInfo(g.Key.RoomId, g.Key.Name),
                g.Count(), g.Sum(x => x.Capacity), g.Sum(x => x.Seats)))
            .ToListAsync(ct);
        return new LoadReport(rows);
    }

    private IQueryable<Class> FilterClasses(LoadRequest request)
    {
        var lower = request.From!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var classes = db.Classes.Where(x => x.StartsAt >= lower);
        if (request.To!.Value != DateOnly.MaxValue)
        {
            var upper = request.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            classes = classes.Where(x => x.StartsAt < upper);
        }
        return request.RoomId is long roomId ? classes.Where(x => x.RoomId == roomId) : classes;
    }
}
