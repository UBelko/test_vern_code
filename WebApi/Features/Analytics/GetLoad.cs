using DataAccessLayer;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Analytics;

public sealed record LoadRow(DateOnly Date, RoomInfo Room, int ClassesCount, int TotalCapacity, int BookedSeats);

public sealed record LoadReport(List<LoadRow> Items);

public sealed class GetLoad(ClubDbContext db)
{
    public async Task<LoadReport> ExecuteAsync(LoadRequest request, CancellationToken ct)
    {
        var first = request.From!.Value;
        var last = request.To!.Value;
        var roomId = request.RoomId;
        var lower = first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var classes = db.Classes.Where(x => x.StartsAt >= lower);
        if (last != DateOnly.MaxValue)
        {
            var upper = last.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            classes = classes.Where(x => x.StartsAt < upper);
        }
        if (roomId.HasValue)
            classes = classes.Where(x => x.RoomId == roomId.Value);

        // решение: сначала суммируем места по занятию, чтобы не умножать вместимость на число броней.
        var rows = await classes.Select(x => new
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
}
