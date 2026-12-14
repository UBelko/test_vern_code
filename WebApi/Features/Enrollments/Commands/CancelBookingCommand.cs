using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Waitlist;

namespace WebApi.Features.Enrollments.Commands;

public sealed class CancelBookingCommand(BookingTransactions transactions, TimeProvider clock)
{
    public Task<Cancellation> ExecuteAsync(long userId, long id, CancellationToken ct) =>
        transactions.ExecuteAsync(async db =>
        {
            var booking = await db.LockBookingAsync(userId, id, ct);
            if (booking.Status != Enrollment.Cancelled)
            {
                var now = clock.GetUtcNow().UtcDateTime;
                var refund = booking.Cancel(now);
                await SeatAllocation.ReleaseAsync(db, booking.Class, now, userId, refund, ct);
            }
            return new Cancellation(id, booking.Status, booking.RefundedVisits ?? 0);
        }, ct);
}
