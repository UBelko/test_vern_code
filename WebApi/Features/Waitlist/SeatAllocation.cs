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
        if (free <= 0)
        {
            if (refund > 0)
                (await db.LockPassAsync(owner, ct)).Refund(refund);
            return;
        }

        // решение: при совпадении времени порядок задаёт ID под блокировкой занятия.
        var queue = db.WaitingFor(lesson.Id).OrderBy(x => x.Id);
        var limit = free;
        while (true)
        {
            var batch = await queue.Take(limit).ToListAsync(ct);
            var (candidates, canExpand) = SelectCandidates(batch, lesson.Capacity, free, limit);
            if (candidates.Count == 0 && !canExpand && refund == 0)
                return;

            var transaction = db.Database.CurrentTransaction!;
            if (canExpand)
                await transaction.CreateSavepointAsync("before_passes", ct);

            var users = candidates.Select(x => x.UserId);
            if (refund > 0)
                users = users.Append(owner);
            var passes = await db.LockPassesAsync(users.Distinct().ToArray(), ct);
            // решение: владелец может оплатить место в очереди из возврата.
            if (refund > 0)
                passes[owner].Refund(refund);

            if (!canExpand || CanFinish(candidates, passes, free, now))
            {
                Promote(db, lesson, candidates, passes, free, now);
                return;
            }

            // решение: повторно блокируем расширенный набор по ID, исключая обратный порядок.
            await transaction.RollbackToSavepointAsync("before_passes", ct);
            foreach (var pass in passes.Values)
                db.Entry(pass).State = EntityState.Detached;
            limit = (int)Math.Min(int.MaxValue, 2L * limit);
        }
    }

    private static (List<WaitlistEntry> Candidates, bool CanExpand) SelectCandidates(
        List<WaitlistEntry> batch, int capacity, int free, int limit)
    {
        var candidates = new List<WaitlistEntry>();
        long seats = 0;
        foreach (var entry in batch)
        {
            // решение: после сокращения зала снимаем заведомо невыполнимую заявку.
            if (entry.Seats > capacity)
            {
                entry.Leave();
                continue;
            }
            // решение: ждём всю группу, сохраняя FIFO.
            if (entry.Seats > free)
                return (candidates, false);
            candidates.Add(entry);
            seats += entry.Seats;
            if (seats >= limit && limit < int.MaxValue)
                return (candidates, true);
        }
        return (candidates, batch.Count == limit && limit < int.MaxValue);
    }

    private static bool CanFinish(List<WaitlistEntry> candidates, Dictionary<long, Pass> passes, int free, DateTime now)
    {
        foreach (var entry in candidates)
        {
            if (entry.Seats > free)
                return true;
            if (passes[entry.UserId].CanDebit(entry.Seats, now))
                free -= entry.Seats;
        }
        return free == 0;
    }

    private static void Promote(ClubDbContext db, Class lesson, List<WaitlistEntry> candidates,
        Dictionary<long, Pass> passes, int free, DateTime now)
    {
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
