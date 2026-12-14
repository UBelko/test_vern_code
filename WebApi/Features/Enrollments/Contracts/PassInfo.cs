namespace WebApi.Features.Enrollments.Contracts;

public sealed record PassInfo(int RemainingVisits, DateOnly ValidUntil);
