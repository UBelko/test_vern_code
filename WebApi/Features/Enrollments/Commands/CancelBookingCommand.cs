using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Shared;
using WebApi.Features.Waitlist;

namespace WebApi.Features.Enrollments.Commands;

public sealed class CancelBookingCommand(BookingTransactions transactions, RequestClock clock)
{
    public Task<Cancellation> ExecuteAsync(long userId, long id, CancellationToken ct) =>
        transactions.ExecuteAsync(async db =>
        {
            var booking = await db.LockBookingAsync(userId, id, ct);
            if (booking.Status != Enrollment.Cancelled)
            {
                var time = clock.CheckBooking();
                var refund = booking.Cancel(time);
                await SeatAllocation.ReleaseAsync(db, booking.Class, time.CheckedAt, userId, refund, ct);
            }
            return new Cancellation(id, booking.Status, booking.RefundedVisits ?? 0);
        }, ct);
}
