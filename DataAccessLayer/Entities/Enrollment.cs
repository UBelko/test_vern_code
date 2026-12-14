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

    public static Enrollment Issue(Class lesson, Pass pass, int seats, int free, BookingTime time, string? requestHash = null)
    {
        lesson.EnsureOpen(time.CheckedAt);
        if (seats > free)
            throw new BookingConflictException(BookingConflictReason.CapacityExceeded);
        pass.Debit(seats, time.RequestedAt);
        return new Enrollment
        {
            UserId = pass.UserId,
            ClassId = lesson.Id,
            Class = lesson,
            Seats = seats,
            Status = Active,
            // решение: для повторов храним исходное число мест.
            RequestHash = requestHash,
            RequestedSeats = requestHash is null ? null : seats,
            CreatedAt = BookingTime.ForStorage(time.CheckedAt)
        };
    }

    public int ChangeSize(int seats, BookingTime time, int free, Pass? payer)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);
        if (Status == Cancelled)
            throw new BookingConflictException(BookingConflictReason.EnrollmentCancelled);
        Class.EnsureOpen(time.CheckedAt);
        var delta = seats - Seats;
        if (delta > 0)
        {
            if (delta > free)
                throw new BookingConflictException(BookingConflictReason.CapacityExceeded);
            if (payer?.UserId != UserId)
                throw new InvalidOperationException("The pass must belong to the booking owner.");
            payer.Debit(delta, time.RequestedAt);
        }
        Seats = seats;
        return Math.Max(0, -delta);
    }

    public int Cancel(BookingTime time)
    {
        if (Status == Cancelled)
            return 0;
        var refund = Class.RefundFor(Seats, time);
        Status = Cancelled;
        CancelledAt = BookingTime.ForStorage(time.CheckedAt);
        RefundedVisits = refund;
        return refund;
    }
}
