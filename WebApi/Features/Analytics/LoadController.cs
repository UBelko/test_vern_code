using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DataAccessLayer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Analytics;

public sealed record LoadRow(DateOnly Date, RoomInfo Room, int ClassesCount, int TotalCapacity, int BookedSeats);

public sealed record LoadReport(List<LoadRow> Items);

[Authorize(Roles = AdminRole)]
[Route("analytics/load")]
public sealed class LoadController(ClubDbContext db) : ClubController
{
    [HttpGet]
    [ProducesResponseType<LoadReport>(200)]
    [ProducesResponseType(403)]
    public async Task<ActionResult<LoadReport>> Load(
        [FromQuery, Required] string from, [FromQuery, Required] string to,
        CancellationToken ct, [FromQuery] long? roomId = null)
    {
        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last) ||
            last < first || (roomId == null && Request.Query.ContainsKey("roomId")))
            return Problem(statusCode: 400);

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
                Seats = x.Enrollments.Where(e => e.Status == "active").Sum(e => e.Seats)
            })
            .GroupBy(x => new { x.Date, x.RoomId, x.Name })
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.RoomId)
            .Select(g => new LoadRow(g.Key.Date, new RoomInfo(g.Key.RoomId, g.Key.Name),
                g.Count(), g.Sum(x => x.Capacity), g.Sum(x => x.Seats)))
            .ToListAsync(ct);
        return new LoadReport(rows);
    }
}
