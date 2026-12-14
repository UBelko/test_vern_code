using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Analytics.Contracts;

public sealed record LoadRow(DateOnly Date, RoomInfo Room, int ClassesCount, int TotalCapacity, int BookedSeats);
