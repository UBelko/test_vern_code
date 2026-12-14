namespace WebApi.Features.Enrollments.Contracts;

public sealed record BookingCreated(long Id, long ClassId, int Seats, string Status, DateTime CreatedAt);
