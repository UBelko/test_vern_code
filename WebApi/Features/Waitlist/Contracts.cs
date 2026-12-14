namespace WebApi.Features.Waitlist;

public sealed record Queued(long Id, long ClassId, int Seats, int Position, DateTime CreatedAt);

public sealed record LeftQueue(long Id, string Status);
