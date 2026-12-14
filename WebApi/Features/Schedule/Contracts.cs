using WebApi.Features.Shared;

namespace WebApi.Features.Schedule;

public sealed record ScheduleRow(long ClassId, string Title, DateTime StartsAt, int DurationMinutes,
    RoomInfo Room, int Capacity, int FreeSeats, int MySeats);

public sealed record SchedulePage(List<ScheduleRow> Items, string? ContinuationToken);
