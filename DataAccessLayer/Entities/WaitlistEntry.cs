using Common.Database.Interfaces;
using DataAccessLayer.Errors;

namespace DataAccessLayer.Entities;

public sealed class WaitlistEntry : IEntity
{
    public const string Waiting = "waiting";
    public const string Promoted = "promoted";
    public const string Cancelled = "cancelled";

    public long Id { get; set; }
    public long ClassId { get; private set; }
    public long UserId { get; private set; }
    public int Seats { get; private set; }
    public string Status { get; private set; } = Waiting;
    public DateTime CreatedAt { get; private set; }
    public string RequestHash { get; private set; } = null!;
    public int InitialPosition { get; private set; }

    private WaitlistEntry() { }

    public static WaitlistEntry Join(Class lesson, long userId, int seats, int free,
        int position, string hash, DateTime now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);
        lesson.EnsureOpen(now);
        if (seats <= free)
            throw new BookingConflictException(BookingConflictReason.SeatsAvailable);
        // решение: отклоняем группу больше вместимости, чтобы она не заблокировала очередь.
        if (seats > lesson.Capacity)
            throw new BookingConflictException(BookingConflictReason.GroupTooLarge);

        return new WaitlistEntry
        {
            UserId = userId,
            ClassId = lesson.Id,
            Seats = seats,
            RequestHash = hash,
            CreatedAt = BookingTime.ForStorage(now),
            InitialPosition = position
        };
    }

    public bool Leave()
    {
        // решение: выход после выдачи не должен отменять уже созданную бронь.
        if (Status == Promoted)
            throw new BookingConflictException(BookingConflictReason.AlreadyPromoted);
        if (Status == Cancelled)
            return false;
        Status = Cancelled;
        return true;
    }

    public Enrollment? Promote(Class lesson, Pass pass, int free, DateTime now)
    {
        if (Status != Waiting || lesson.Id != ClassId || pass.UserId != UserId)
            throw new InvalidOperationException("Inconsistent waitlist promotion.");
        // решение: если списание невозможно, снимаем заявку, чтобы следующая группа могла получить места.
        if (!pass.CanDebit(Seats, now))
        {
            Leave();
            return null;
        }
        var booking = Enrollment.Issue(lesson, pass, Seats, free, now);
        Status = Promoted;
        return booking;
    }
}
