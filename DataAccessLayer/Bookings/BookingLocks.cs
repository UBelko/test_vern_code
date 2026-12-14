using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DataAccessLayer.Entities;
using DataAccessLayer.Errors;
using Microsoft.EntityFrameworkCore;

namespace DataAccessLayer.Bookings;

public static class BookingLocks
{
    public static async Task<string> LockKeyAsync(this ClubDbContext db, long userId, string key, CancellationToken ct)
    {
        // решение: хеш ограничивает размер индекса, а блокировка ключа защищает повтор даже для разных занятий.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{userId}:{key}")));
        var lockId = BinaryPrimitives.ReadInt64LittleEndian(hash);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockId})", ct);
        return Convert.ToHexString(hash);
    }

    // решение: блокируем занятие до подсчёта мест, затем абонементы, общие для разных занятий.
    public static async Task<Class> LockClassAsync(this ClubDbContext db, long id, CancellationToken ct) =>
        await db.Classes.FromSql($"SELECT * FROM classes WHERE id = {id} FOR UPDATE")
            .IgnoreQueryFilters().SingleOrDefaultAsync(ct)
            ?? throw new BookingNotFoundException(BookingResource.Class);

    public static async Task<Enrollment> LockBookingAsync(this ClubDbContext db, long userId, long id, CancellationToken ct)
    {
        var owned = db.Enrollments.Where(x => x.Id == id && x.UserId == userId);
        var classId = await owned.Select(x => (long?)x.ClassId).SingleOrDefaultAsync(ct)
            ?? throw new BookingNotFoundException(BookingResource.Enrollment);
        var lesson = await db.LockClassAsync(classId, ct);
        var booking = await owned.SingleAsync(ct);
        booking.Class = lesson;
        return booking;
    }

    public static Task<Pass> LockPassAsync(this ClubDbContext db, long userId, CancellationToken ct) =>
        db.Passes.FromSql($"SELECT * FROM passes WHERE user_id = {userId} FOR UPDATE").SingleAsync(ct);

    // решение: единый порядок по владельцу исключает цикл при выдаче на разных занятиях.
    public static Task<Dictionary<long, Pass>> LockPassesAsync(this ClubDbContext db, long[] users, CancellationToken ct) =>
        db.Passes.FromSql($"SELECT * FROM passes WHERE user_id = ANY({users}) ORDER BY user_id FOR UPDATE")
            .ToDictionaryAsync(x => x.UserId, ct);

    public static async Task<int> FreeSeatsAsync(this ClubDbContext db, Class lesson, CancellationToken ct) =>
        lesson.Capacity - await db.Enrollments.Where(x => x.ClassId == lesson.Id && x.Status == Enrollment.Active)
            .SumAsync(x => x.Seats, ct);

    public static IQueryable<WaitlistEntry> WaitingFor(this ClubDbContext db, long classId) =>
        db.Waitlist.Where(x => x.ClassId == classId && x.Status == WaitlistEntry.Waiting);
}
