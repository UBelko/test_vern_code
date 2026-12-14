using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using DataAccessLayer.Errors;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Shared.Validation;
using WebApi.Features.Waitlist.Contracts;

namespace WebApi.Features.Waitlist.Commands;

public sealed class JoinWaitlistCommand(BookingTransactions transactions, TimeProvider clock)
{
    public async Task<Queued> ExecuteAsync(long userId, BookingInput input, string key, CancellationToken ct)
    {
        var entry = await transactions.ExecuteAsync(async db =>
        {
            var hash = await db.LockKeyAsync(userId, key, ct);
            var prior = await db.Waitlist.AsNoTracking()
                .SingleOrDefaultAsync(x => x.UserId == userId && x.RequestHash == hash, ct);
            if (prior != null)
            {
                input.VerifyReplay(prior.ClassId, prior.Seats);
                return prior;
            }

            var lesson = await db.LockClassAsync(input.ClassId, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            lesson.EnsureOpen(now);
            var waiting = db.WaitingFor(lesson.Id);
            if (await waiting.AnyAsync(x => x.UserId == userId, ct))
                throw new BookingConflictException(BookingConflictReason.AlreadyWaiting);
            var free = await db.FreeSeatsAsync(lesson, ct);
            var position = await waiting.CountAsync(ct) + 1;
            var created = WaitlistEntry.Join(lesson, userId, input.Seats, free, position, hash, now);
            db.Waitlist.Add(created);
            return created;
        }, ct);

        // решение: при повторе ключа сохраняем исходную позицию, даже если очередь уже сдвинулась.
        return new Queued(entry.Id, entry.ClassId, entry.Seats, entry.InitialPosition, entry.CreatedAt);
    }
}
