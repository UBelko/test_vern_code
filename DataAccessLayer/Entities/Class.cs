using Common.Database.Interfaces;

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
            throw new BookingConflict("class-cancelled");
        if (StartsAt <= now)
            throw new BookingConflict("class-started");
    }

    public bool CanAllocate(DateTime now) => !IsCancelled && StartsAt > now;

    public int RefundFor(int seats, DateTime now)
    {
        if (IsCancelled)
            return seats;
        EnsureOpen(now);
        return StartsAt - now >= TimeSpan.FromHours(2) ? seats : 0;
    }
}
