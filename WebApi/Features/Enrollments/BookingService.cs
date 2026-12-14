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

    public async Task<BookingCard> ResizeAsync(long userId, long id, int seats, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (lesson, booking) = await LockBookingAsync(userId, id, ct);
        if (booking.Status == "cancelled")
            throw new BookingException("enrollment-cancelled");

        var now = clock.GetUtcNow().UtcDateTime;
        CheckClass(lesson, now);
        var delta = seats - booking.Seats;
        if (delta != 0)
        {
            var pass = await LockPassAsync(userId, ct);
            if (delta > 0)
                CheckPurchase(pass, delta, await FreeSeatsAsync(lesson, ct), now);

            pass.RemainingVisits -= delta;
            booking.Seats = seats;
            await db.SaveChangesAsync(ct);
        }

        var card = await CardAsync(userId, id, ct);
        await transaction.CommitAsync(ct);
        return card;
    }

    public async Task<Cancellation> CancelAsync(long userId, long id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (lesson, booking) = await LockBookingAsync(userId, id, ct);
        if (booking.Status == "cancelled")
            return new Cancellation(id, booking.Status, booking.RefundedVisits ?? 0);

        var now = clock.GetUtcNow().UtcDateTime;
        if (!lesson.IsCancelled && lesson.StartsAt <= now)
            throw new BookingException("class-started");

        var refund = lesson.IsCancelled || lesson.StartsAt - now >= TimeSpan.FromHours(2) ? booking.Seats : 0;
        if (refund > 0)
        {
            var pass = await LockPassAsync(userId, ct);
            pass.RemainingVisits += refund;
        }

        booking.Status = "cancelled";
        booking.CancelledAt = StoredTime(now);
        booking.RefundedVisits = refund;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new Cancellation(id, booking.Status, refund);
    }

    private async Task<(Class, Enrollment)> LockBookingAsync(long userId, long id, CancellationToken ct)
    {
        var owned = db.Enrollments.Where(x => x.Id == id && x.UserId == userId);
        var classId = await owned.Select(x => (long?)x.ClassId).SingleOrDefaultAsync(ct)
            ?? throw new BookingException();
        var lesson = await LockClassAsync(classId, ct);
        return (lesson, await owned.SingleAsync(ct));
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
