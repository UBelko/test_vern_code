using Common.Database.Interfaces;
using DataAccessLayer.Errors;

namespace DataAccessLayer.Entities;

public class Class : IEntity
{
    public long Id { get; set; }

    public long RoomId { get; set; }

    public string Title { get; set; } = null!;

    public DateTime StartsAt { get; set; }

    public int DurationMinutes { get; set; }

    public int Capacity { get; set; }

    public bool IsCancelled { get; set; }

    public Room Room { get; set; } = null!;

    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();

    public void EnsureOpen(DateTime now)
    {
        if (IsCancelled)
            throw new BookingConflictException(BookingConflictReason.ClassCancelled);
        if (StartsAt <= now)
            throw new BookingConflictException(BookingConflictReason.ClassStarted);
    }

    public bool CanAllocate(DateTime now) => !IsCancelled && StartsAt > now;

    public int RefundFor(int seats, BookingTime time)
    {
        if (IsCancelled)
            return seats;
        EnsureOpen(time.CheckedAt);
        return StartsAt - time.RequestedAt >= TimeSpan.FromHours(2) ? seats : 0;
    }
}
