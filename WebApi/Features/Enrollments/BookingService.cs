using System.Security.Cryptography;
using System.Text;
using DataAccessLayer;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Features.Enrollments;

public sealed class BookingService(ClubDbContext db, TimeProvider clock)
{
    public async Task<BookingCreated> CreateAsync(long userId, BookingInput input, string key, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var hash = await LockKeyAsync(userId, key, ct);
        var previous = await db.Enrollments.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId && x.RequestHash == hash, ct);
        if (previous != null)
        {
            ValidateReplay(input, previous.ClassId, previous.RequestedSeats!.Value);
            return Created(previous);
        }

        var lesson = await LockClassAsync(input.ClassId, ct);
        var pass = await LockPassAsync(userId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        CheckClass(lesson, now);
        CheckPurchase(pass, input.Seats, await FreeSeatsAsync(lesson, ct), now);

        var booking = Book(lesson.Id, pass, input.Seats, now);
        booking.RequestHash = hash;
        booking.RequestedSeats = input.Seats;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Created(booking);
    }

    public async Task<BookingCard> CardAsync(long userId, long id, CancellationToken ct)
    {
        // решение: читаем баланс и бронь одним запросом, включая отменённые клубом занятия.
        return await db.Enrollments.IgnoreQueryFilters()
            .Where(x => x.Id == id && x.UserId == userId)
            .Join(db.Passes, x => x.UserId, p => p.UserId, (x, p) =>
                new BookingCard(x.Id, x.Status, x.Seats, x.CreatedAt,
                    new ClassInfo(x.Class.Id, x.Class.Title, x.Class.StartsAt, x.Class.DurationMinutes,
                        x.Class.IsCancelled, new RoomInfo(x.Class.RoomId, x.Class.Room.Name)),
                    new PassInfo(p.RemainingVisits, p.ValidUntil)))
            .SingleOrDefaultAsync(ct) ?? throw new BookingException();
    }

    private static BookingCreated Created(Enrollment booking) =>
        new(booking.Id, booking.ClassId, booking.RequestedSeats!.Value, "active", booking.CreatedAt);

    private Enrollment Book(long classId, Pass pass, int seats, DateTime now)
    {
        pass.RemainingVisits -= seats;
        var booking = new Enrollment
        {
            ClassId = classId,
            UserId = pass.UserId,
            Seats = seats,
            Status = "active",
            CreatedAt = StoredTime(now)
        };
        db.Enrollments.Add(booking);
        return booking;
    }

    // решение: округление вниз до точности PostgreSQL только при записи, не при сравнении времени.
    private static DateTime StoredTime(DateTime now) => now.AddTicks(-(now.Ticks % 10));

    private async Task<string> LockKeyAsync(long userId, string key, CancellationToken ct)
    {
        // решение: хеш ограничивает размер индекса. Блокировка защищает повтор даже для разных занятий.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{key}"));
        var lockId = BitConverter.ToInt64(hash);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockId})", ct);
        return Convert.ToHexString(hash);
    }

    private static void ValidateReplay(BookingInput input, long classId, int seats)
    {
        // решение: ключ с другими значимыми полями не может обозначать новую покупку.
        if (input.ClassId != classId || input.Seats != seats)
        {
            throw new BookingException("idempotency-conflict");
        }
    }

    // решение: все изменения сначала блокируют занятие, затем абонемент, общий для разных занятий.
    private async Task<Class> LockClassAsync(long id, CancellationToken ct) =>
        await db.Classes.FromSql($"SELECT * FROM classes WHERE id = {id} FOR UPDATE")
            .IgnoreQueryFilters().SingleOrDefaultAsync(ct) ?? throw new BookingException();

    private Task<Pass> LockPassAsync(long userId, CancellationToken ct) =>
        db.Passes.FromSql($"SELECT * FROM passes WHERE user_id = {userId} FOR UPDATE").SingleAsync(ct);

    private async Task<int> FreeSeatsAsync(Class lesson, CancellationToken ct) =>
        lesson.Capacity - await db.Enrollments.Where(x => x.ClassId == lesson.Id && x.Status == "active")
            .SumAsync(x => x.Seats, ct);

    private static void CheckClass(Class lesson, DateTime now)
    {
        if (lesson.IsCancelled)
            throw new BookingException("class-cancelled");
        if (lesson.StartsAt <= now)
            throw new BookingException("class-started");
    }

    private static void CheckPurchase(Pass pass, int seats, int free, DateTime now)
    {
        if (seats > free)
            throw new BookingException("capacity-exceeded");
        if (pass.ValidUntil < DateOnly.FromDateTime(now))
            throw new BookingException("pass-expired");
        if (pass.RemainingVisits < seats)
            throw new BookingException("pass-exhausted");
    }
}
