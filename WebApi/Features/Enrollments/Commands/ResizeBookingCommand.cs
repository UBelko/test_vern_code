using DataAccessLayer.Bookings;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Shared;
using WebApi.Features.Waitlist;

namespace WebApi.Features.Enrollments.Commands;

public sealed class ResizeBookingCommand(BookingTransactions transactions, RequestClock clock)
{
    public Task<BookingCard> ExecuteAsync(long userId, long id, int seats, CancellationToken ct) =>
        transactions.ExecuteAsync(async db =>
        {
            var booking = await db.LockBookingAsync(userId, id, ct);
            var increase = seats > booking.Seats;
            var pass = increase ? await db.LockPassAsync(userId, ct) : null;
            var free = increase ? await db.FreeSeatsAsync(booking.Class, ct) : 0;
            var time = clock.CheckBooking();
            var refund = booking.ChangeSize(seats, time, free, pass);
            // решение: уменьшение тоже освобождает места. Выдаём их до формирования карточки.
            if (refund > 0)
                await SeatAllocation.ReleaseAsync(db, booking.Class, time.CheckedAt, userId, refund, ct);

            if (db.ChangeTracker.HasChanges())
                await db.SaveChangesAsync(ct);
            return await GetBookingQuery.ReadAsync(db, userId, id, ct);
        }, ct);
}
