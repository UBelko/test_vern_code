using System.Linq.Expressions;
using DataAccessLayer;
using DataAccessLayer.Entities;
using DataAccessLayer.Errors;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Enrollments.Queries;

public sealed class GetBookingQuery(ClubDbContext db)
{
    public Task<BookingCard> ExecuteAsync(long userId, long id, CancellationToken ct) =>
        ReadAsync(db, userId, id, ct);

    internal static async Task<BookingCard> ReadAsync(ClubDbContext context, long userId, long id, CancellationToken ct) =>
        // решение: читаем бронь и баланс одним запросом, включая занятия, отменённые клубом.
        await context.Enrollments.IgnoreQueryFilters()
            .Where(x => x.Id == id && x.UserId == userId)
            .Join(context.Passes, x => x.UserId, p => p.UserId, CardProjection)
            .SingleOrDefaultAsync(ct) ?? throw new BookingNotFoundException(BookingResource.Enrollment);

    private static readonly Expression<Func<Enrollment, Pass, BookingCard>> CardProjection = (booking, pass) =>
        new BookingCard(booking.Id, booking.Status, booking.Seats, booking.CreatedAt,
            new ClassInfo(booking.Class.Id, booking.Class.Title, booking.Class.StartsAt, booking.Class.DurationMinutes,
                booking.Class.IsCancelled, new RoomInfo(booking.Class.RoomId, booking.Class.Room.Name)),
            new PassInfo(pass.RemainingVisits, pass.ValidUntil));
}
