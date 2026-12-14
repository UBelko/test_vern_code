using WebApi.Features.Shared;

namespace WebApi.Features.Enrollments;

public sealed record Cancellation(long Id, string Status, int RefundedVisits);
public sealed record BookingCreated(long Id, long ClassId, int Seats, string Status, DateTime CreatedAt);
public sealed record ClassInfo(long Id, string Title, DateTime StartsAt, int DurationMinutes, bool IsCancelled, RoomInfo Room);
public sealed record PassInfo(int RemainingVisits, DateOnly ValidUntil);
public sealed record BookingCard(long Id, string Status, int Seats, DateTime CreatedAt, ClassInfo Class, PassInfo Pass);
