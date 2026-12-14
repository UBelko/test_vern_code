namespace WebApi.Features.Waitlist.Contracts;

public sealed record Queued(long Id, long ClassId, int Seats, int Position, DateTime CreatedAt);
