using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Enrollments.Contracts;

public sealed record ClassInfo(long Id, string Title, DateTime StartsAt, int DurationMinutes, bool IsCancelled, RoomInfo Room);
