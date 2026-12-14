using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WebApi.Features.Shared;

namespace WebApi.Features.Schedule;

public sealed class ScheduleRequest
{
    [FromQuery(Name = "from"), BindRequired, ModelBinder(typeof(QueryDateBinder))]
    public DateTime? From { get; init; }

    [FromQuery(Name = "to"), BindRequired, ModelBinder(typeof(QueryDateBinder))]
    public DateTime? To { get; init; }

    [FromQuery(Name = "roomId")]
    public long? RoomId { get; init; }

    [FromQuery(Name = "limit"), Display(Name = "limit"), Range(1, 100), DefaultValue(20)]
    public int Limit { get; init; } = 20;

    [FromQuery(Name = "continuationToken")]
    public string? ContinuationToken { get; init; }
}

public sealed class ScheduleRequestValidator : AbstractValidator<ScheduleRequest>
{
    public ScheduleRequestValidator()
    {
        RuleFor(x => x.From).NotNull();
        RuleFor(x => x.To).NotNull().GreaterThan(x => x.From);
    }
}
