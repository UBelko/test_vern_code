using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Schedule.Contracts;

public sealed record ScheduleRow(long ClassId, string Title, DateTime StartsAt, int DurationMinutes,
    RoomInfo Room, int Capacity, int FreeSeats, int MySeats);
