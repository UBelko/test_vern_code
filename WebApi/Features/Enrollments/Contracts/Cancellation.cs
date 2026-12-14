namespace WebApi.Features.Enrollments.Contracts;

public sealed record Cancellation(long Id, string Status, int RefundedVisits);
