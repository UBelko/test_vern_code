namespace DataAccessLayer.Entities;

internal static class BookingTime
{
    // решение: усекаем только записываемое время до микросекунды, чтобы повтор из PostgreSQL вернул тот же createdAt.
    public static DateTime ForStorage(DateTime now) => now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
}
