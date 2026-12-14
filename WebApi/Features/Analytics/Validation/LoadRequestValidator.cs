using FluentValidation;
using WebApi.Features.Analytics.Contracts;

namespace WebApi.Features.Analytics.Validation;

public sealed class LoadRequestValidator : AbstractValidator<LoadRequest>
{
    public LoadRequestValidator()
    {
        RuleFor(x => x.From).NotNull();
        RuleFor(x => x.To).NotNull().GreaterThanOrEqualTo(x => x.From);
    }
}
