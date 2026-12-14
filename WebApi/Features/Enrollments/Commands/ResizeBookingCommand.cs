using DataAccessLayer.Bookings;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Waitlist;

namespace WebApi.Features.Enrollments.Commands;

public sealed class ResizeBookingCommand(BookingTransactions transactions, TimeProvider clock)
{
    public Task<BookingCard> ExecuteAsync(long userId, long id, int seats, CancellationToken ct) =>
        transactions.ExecuteAsync(async db =>
        {
            var booking = await db.LockBookingAsync(userId, id, ct);
            var increase = seats > booking.Seats;
            var pass = increase ? await db.LockPassAsync(userId, ct) : null;
            var free = increase ? await db.FreeSeatsAsync(booking.Class, ct) : 0;
            var now = clock.GetUtcNow().UtcDateTime;
            var refund = booking.ChangeSize(seats, now, free, pass);
            // решение: уменьшение тоже освобождает места. Выдаём их до формирования карточки.
            if (refund > 0)
                await SeatAllocation.ReleaseAsync(db, booking.Class, now, userId, refund, ct);

            if (db.ChangeTracker.HasChanges())
                await db.SaveChangesAsync(ct);
            return await GetBookingQuery.ReadAsync(db, userId, id, ct);
        }, ct);
}
