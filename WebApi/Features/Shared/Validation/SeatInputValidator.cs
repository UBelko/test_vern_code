using FluentValidation;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Shared.Validation;

public sealed class SeatInputValidator : AbstractValidator<SeatInput>
{
    public SeatInputValidator() => RuleFor(x => x.Seats).GreaterThan(0);
}
