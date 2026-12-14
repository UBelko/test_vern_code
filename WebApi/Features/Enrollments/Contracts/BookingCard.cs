namespace WebApi.Features.Enrollments.Contracts;

public sealed record BookingCard(long Id, string Status, int Seats, DateTime CreatedAt, ClassInfo Class, PassInfo Pass);
