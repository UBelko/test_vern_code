using DataAccessLayer.Entities;

namespace WebApi.Features.Shared;

public sealed class RequestClock(TimeProvider clock)
{
    private readonly long _started = clock.GetTimestamp();
    private readonly DateTime _receivedAt = clock.GetUtcNow().UtcDateTime;

    public TimeSpan Elapsed => clock.GetElapsedTime(_started);

    // решение: ожидание блокировки не меняет срок абонемента и сумму возврата.
    public BookingTime CheckBooking() => new(_receivedAt, clock.GetUtcNow().UtcDateTime);
}
