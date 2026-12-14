using DataAccessLayer.Bookings;
using DataAccessLayer.Errors;
using Microsoft.EntityFrameworkCore;
using WebApi.Features.Waitlist.Contracts;

namespace WebApi.Features.Waitlist.Commands;

public sealed class LeaveWaitlistCommand(BookingTransactions transactions, TimeProvider clock)
{
    public Task<LeftQueue> ExecuteAsync(long userId, long id, CancellationToken ct) =>
        transactions.ExecuteAsync(async db =>
        {
            var owned = db.Waitlist.Where(x => x.Id == id && x.UserId == userId);
            var classId = await owned.Select(x => (long?)x.ClassId).SingleOrDefaultAsync(ct)
            ?? throw new BookingNotFoundException(BookingResource.WaitlistEntry);
            var lesson = await db.LockClassAsync(classId, ct);
            var entry = await owned.SingleAsync(ct);
            // решение: после выхода первой группы оставшихся мест может хватить следующей.
            if (entry.Leave())
                await SeatAllocation.ReleaseAsync(db, lesson, clock.GetUtcNow().UtcDateTime, userId, 0, ct);
            return new LeftQueue(id, entry.Status);
        }, ct);
}
