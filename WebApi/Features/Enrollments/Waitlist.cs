using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Enrollments;

public sealed record Queued(long Id, long ClassId, int Seats, int Position, DateTime CreatedAt);

public sealed record LeftQueue(long Id, string Status);

public sealed partial class BookingService
{
    public async Task<Queued> JoinAsync(long userId, BookingInput input, string key, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var hash = await LockKeyAsync(userId, key, ct);
        var previous = await db.Waitlist.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId && x.RequestHash == hash, ct);
        if (previous != null)
        {
            ValidateReplay(input, previous.ClassId, previous.Seats);
            return Receipt(previous);
        }

        var lesson = await LockClassAsync(input.ClassId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        CheckClass(lesson, now);
        var waiting = Waiting(lesson.Id);
        if (await waiting.AnyAsync(x => x.UserId == userId, ct))
            throw new BookingException("already-waiting");
        if (await FreeSeatsAsync(lesson, ct) >= input.Seats)
            throw new BookingException("seats-available");
        // решение: невыполнимая группа заблокировала бы всю очередь.
        if (input.Seats > lesson.Capacity)
            throw new BookingException("group-too-large");

        var entry = new WaitlistEntry
        {
            UserId = userId,
            ClassId = lesson.Id,
            Seats = input.Seats,
            RequestHash = hash,
            CreatedAt = StoredTime(now),
            InitialPosition = await waiting.CountAsync(ct) + 1
        };
        db.Waitlist.Add(entry);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Receipt(entry);
    }

    public async Task<LeftQueue> LeaveAsync(long userId, long id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var owned = db.Waitlist.Where(x => x.Id == id && x.UserId == userId);
        var classId = await owned.Select(x => (long?)x.ClassId).SingleOrDefaultAsync(ct)
            ?? throw new BookingException();
        var lesson = await LockClassAsync(classId, ct);
        var entry = await owned.SingleAsync(ct);
        // решение: выход после выдачи не должен отменять уже созданную бронь.
        if (entry.Status == "promoted")
            throw new BookingException("already-promoted");
        if (entry.Status == "waiting")
        {
            entry.Status = "cancelled";
            await ReleaseAsync(lesson, clock.GetUtcNow().UtcDateTime, userId, 0, ct);
            await transaction.CommitAsync(ct);
        }

        return new LeftQueue(id, "cancelled");
    }

    // решение: повтор возвращает исходную позицию, новая заявка требует нового ключа.
    private static Queued Receipt(WaitlistEntry x) => new(x.Id, x.ClassId, x.Seats, x.InitialPosition, x.CreatedAt);

    private IQueryable<WaitlistEntry> Waiting(long classId) =>
        db.Waitlist.Where(x => x.ClassId == classId && x.Status == "waiting");

    private async Task ReleaseAsync(Class lesson, DateTime now, long owner, int refund, CancellationToken ct)
    {
        // решение: после уменьшения брони и выхода из очереди тоже проверяем, кому хватит места.
        await db.SaveChangesAsync(ct);
        var free = lesson.IsCancelled || lesson.StartsAt <= now ? 0 : await FreeSeatsAsync(lesson, ct);
        var queue = free > 0 ? await Waiting(lesson.Id).OrderBy(x => x.Id).ToListAsync(ct) : [];
        if (queue.Count == 0 && refund == 0)
            return;

        // решение: общий порядок блокировки абонементов исключает цикл при отменах на разных занятиях.
        var users = queue.Select(x => x.UserId).Append(owner).ToArray();
        var passes = await db.Passes
            .FromSql($"SELECT * FROM passes WHERE user_id = ANY({users}) ORDER BY user_id FOR UPDATE")
            .ToDictionaryAsync(x => x.UserId, ct);
        passes[owner].RemainingVisits += refund;

        foreach (var entry in queue)
        {
            // решение: строгий FIFO целыми группами. ID выдаётся под блокировкой занятия.
            if (entry.Seats > free)
                break;

            var pass = passes[entry.UserId];
            // решение: платёж при выдаче. Недействительную заявку снимаем, не задерживая остальных.
            if (pass.ValidUntil < DateOnly.FromDateTime(now) || pass.RemainingVisits < entry.Seats)
            {
                entry.Status = "cancelled";
                continue;
            }

            Book(lesson.Id, pass, entry.Seats, now);
            entry.Status = "promoted";
            free -= entry.Seats;
        }

        await db.SaveChangesAsync(ct);
    }
}
