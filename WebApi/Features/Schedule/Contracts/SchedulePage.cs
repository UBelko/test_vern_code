namespace WebApi.Features.Schedule.Contracts;

public sealed record SchedulePage(List<ScheduleRow> Items, string? ContinuationToken);
