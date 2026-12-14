using Common.Database.Interfaces;
using DataAccessLayer.Errors;

namespace DataAccessLayer.Entities;

public class Enrollment : IEntity
{
    public long Id { get; set; }

    public long UserId { get; set; }

    public long ClassId { get; set; }

    public int Seats { get; set; }

    public string? RequestHash { get; private set; }

    public int? RequestedSeats { get; private set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? RefundedVisits { get; set; }

    public Class Class { get; set; } = null!;

    public const string Active = "active";
    public const string Cancelled = "cancelled";

    public static Enrollment Issue(Class lesson, Pass pass, int seats, int free, DateTime now, string? requestHash = null)
    {
        lesson.EnsureOpen(now);
        if (seats > free)
            throw new BookingConflictException(BookingConflictReason.CapacityExceeded);
        pass.Debit(seats, now);
        return new Enrollment
        {
            UserId = pass.UserId,
            ClassId = lesson.Id,
            Class = lesson,
            Seats = seats,
            Status = Active,
            // решение: сохраняем исходное число мест для повтора покупки, даже если бронь позднее изменилась.
            RequestHash = requestHash,
            RequestedSeats = requestHash is null ? null : seats,
            CreatedAt = BookingTime.ForStorage(now)
        };
    }

    public int ChangeSize(int seats, DateTime now, int free, Pass? payer)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);
        if (Status == Cancelled)
            throw new BookingConflictException(BookingConflictReason.EnrollmentCancelled);
        Class.EnsureOpen(now);
        var delta = seats - Seats;
        if (delta > 0)
        {
            if (delta > free)
                throw new BookingConflictException(BookingConflictReason.CapacityExceeded);
            if (payer?.UserId != UserId)
                throw new InvalidOperationException("The pass must belong to the booking owner.");
            payer.Debit(delta, now);
        }
        Seats = seats;
        return Math.Max(0, -delta);
    }

    public int Cancel(DateTime now)
    {
        if (Status == Cancelled)
            return 0;
        var refund = Class.RefundFor(Seats, now);
        Status = Cancelled;
        CancelledAt = BookingTime.ForStorage(now);
        RefundedVisits = refund;
        return refund;
    }
}
