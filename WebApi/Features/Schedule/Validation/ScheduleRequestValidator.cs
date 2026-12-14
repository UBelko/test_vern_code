using FluentValidation;
using WebApi.Features.Schedule.Contracts;

namespace WebApi.Features.Schedule.Validation;

public sealed class ScheduleRequestValidator : AbstractValidator<ScheduleRequest>
{
    public ScheduleRequestValidator()
    {
        RuleFor(x => x.From).NotNull();
        RuleFor(x => x.To).NotNull().GreaterThan(x => x.From);
    }
}
