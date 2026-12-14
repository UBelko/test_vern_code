using DataAccessLayer;
using DataAccessLayer.Bookings;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Enrollments.Queries;

public sealed class GetBooking(ClubDbContext db)
{
    public Task<BookingCard> ExecuteAsync(long userId, long id, CancellationToken ct) =>
        ReadAsync(db, userId, id, ct);

    internal static async Task<BookingCard> ReadAsync(ClubDbContext context, long userId, long id, CancellationToken ct) =>
        // решение: читаем бронь и баланс одним запросом, включая занятия, отменённые клубом.
        await context.Enrollments.IgnoreQueryFilters()
            .Where(x => x.Id == id && x.UserId == userId)
            .Join(context.Passes, x => x.UserId, p => p.UserId, (x, p) =>
                new BookingCard(x.Id, x.Status, x.Seats, x.CreatedAt,
                    new ClassInfo(x.Class.Id, x.Class.Title, x.Class.StartsAt, x.Class.DurationMinutes,
                        x.Class.IsCancelled, new RoomInfo(x.Class.RoomId, x.Class.Room.Name)),
                    new PassInfo(p.RemainingVisits, p.ValidUntil)))
            .SingleOrDefaultAsync(ct) ?? throw new BookingNotFound();
}
