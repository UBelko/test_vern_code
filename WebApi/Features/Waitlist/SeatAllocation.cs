using DataAccessLayer;
using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Waitlist;

internal static class SeatAllocation
{
    public static async Task ReleaseAsync(ClubDbContext db, Class lesson, DateTime now, long owner, int refund, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        var free = lesson.CanAllocate(now) ? await db.FreeSeatsAsync(lesson, ct) : 0;
        var candidates = new List<WaitlistEntry>();
        if (free > 0)
        {
            // решение: ID выдаётся под блокировкой занятия и разрешает совпадения времени постановки.
            var queue = db.WaitingFor(lesson.Id).OrderBy(x => x.Id).AsAsyncEnumerable();
            await foreach (var entry in queue.WithCancellation(ct))
            {
                // решение: снимаем заявку, если после сокращения вместимости группа не поместится даже в пустом зале.
                if (entry.Seats > lesson.Capacity)
                {
                    entry.Leave();
                    continue;
                }
                // решение: группа получает места целиком. Меньшие группы не обходят первую.
                if (entry.Seats > free)
                    break;
                candidates.Add(entry);
            }
        }

        if (candidates.Count == 0 && refund == 0)
            return;

        var users = candidates.Select(x => x.UserId);
        if (refund > 0)
            users = users.Append(owner);
        var passes = await db.LockPassesAsync(users.Distinct().ToArray(), ct);
        // решение: владелец тоже может ждать места. Возврат доступен до списания за новую бронь.
        if (refund > 0)
            passes[owner].Refund(refund);

        foreach (var entry in candidates)
        {
            if (entry.Seats > free)
                break;
            var booking = entry.Promote(lesson, passes[entry.UserId], free, now);
            if (booking == null)
                continue;
            db.Enrollments.Add(booking);
            free -= booking.Seats;
        }
    }
}
