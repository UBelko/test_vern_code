using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Shared;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Shared.Validation;

namespace WebApi.Features.Enrollments.Commands;

public sealed class CreateBookingCommand(BookingTransactions transactions, RequestClock clock)
{
    public async Task<BookingCreated> ExecuteAsync(long userId, BookingInput input, string key, CancellationToken ct)
    {
        var booking = await transactions.ExecuteAsync(async db =>
        {
            var hash = await db.LockKeyAsync(userId, key, ct);
            var prior = await db.Enrollments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.UserId == userId && x.RequestHash == hash, ct);
            if (prior != null)
            {
                input.VerifyReplay(prior.ClassId, prior.RequestedSeats!.Value);
                return prior;
            }

            var lesson = await db.LockClassAsync(input.ClassId, ct);
            var pass = await db.LockPassAsync(userId, ct);
            var free = await db.FreeSeatsAsync(lesson, ct);
            var created = Enrollment.Issue(lesson, pass, input.Seats, free, clock.CheckBooking(), hash);
            db.Enrollments.Add(created);
            return created;
        }, ct);

        return new BookingCreated(booking.Id, booking.ClassId, booking.RequestedSeats!.Value, Enrollment.Active, booking.CreatedAt);
    }
}
