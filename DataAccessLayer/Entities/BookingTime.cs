namespace DataAccessLayer.Entities;

public readonly record struct BookingTime(DateTime RequestedAt, DateTime CheckedAt)
{
    // решение: точность PostgreSQL сохраняет createdAt при повторе.
    public static DateTime ForStorage(DateTime now) => now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
}
