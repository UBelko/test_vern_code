using WebApi.Features.Shared;

namespace WebApi.Features.Analytics;

public sealed record LoadRow(DateOnly Date, RoomInfo Room, int ClassesCount, int TotalCapacity, int BookedSeats);

public sealed record LoadReport(List<LoadRow> Items);
