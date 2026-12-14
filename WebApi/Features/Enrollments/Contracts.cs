using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WebApi.Features.Enrollments;

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed class BookingInput
{
    public required long ClassId { get; init; }

    [Range(1, int.MaxValue)]
    public required int Seats { get; init; }
}

public sealed record Cancellation(long Id, string Status, int RefundedVisits);

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed class SeatInput
{
    [Range(1, int.MaxValue)]
    public required int Seats { get; init; }
}

public sealed record BookingCreated(long Id, long ClassId, int Seats, string Status, DateTime CreatedAt);

public sealed record ClassInfo(long Id, string Title, DateTime StartsAt, int DurationMinutes, bool IsCancelled, RoomInfo Room);

public sealed record PassInfo(int RemainingVisits, DateOnly ValidUntil);

public sealed record BookingCard(long Id, string Status, int Seats, DateTime CreatedAt, ClassInfo Class, PassInfo Pass);

public sealed class BookingException(string? reason = null) : Exception(reason)
{
    public string? Reason { get; } = reason;
}
