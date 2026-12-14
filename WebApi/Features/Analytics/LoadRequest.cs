using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WebApi.Features.Shared;

namespace WebApi.Features.Analytics;

public sealed class LoadRequest
{
    [FromQuery(Name = "from"), BindRequired, ModelBinder(typeof(QueryDateBinder))]
    public DateOnly? From { get; init; }

    [FromQuery(Name = "to"), BindRequired, ModelBinder(typeof(QueryDateBinder))]
    public DateOnly? To { get; init; }

    [FromQuery(Name = "roomId")]
    public long? RoomId { get; init; }
}

public sealed class LoadRequestValidator : AbstractValidator<LoadRequest>
{
    public LoadRequestValidator()
    {
        RuleFor(x => x.From).NotNull();
        RuleFor(x => x.To).NotNull().GreaterThanOrEqualTo(x => x.From);
    }
}
