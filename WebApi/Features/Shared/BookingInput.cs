using System.Text.Json.Serialization;
using DataAccessLayer.Entities;
using FluentValidation;

namespace WebApi.Features.Shared;

[JsonNumberHandling(JsonNumberHandling.Strict)]
public class SeatInput
{
    public required int Seats { get; init; }
}

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed class BookingInput : SeatInput
{
    public required long ClassId { get; init; }

    public void VerifyReplay(long originalClass, int originalSeats)
    {
        // решение: повтор с другими значимыми полями отклоняем, чтобы ключ не обозначал две покупки.
        if (ClassId != originalClass || Seats != originalSeats)
            throw new BookingConflict("idempotency-conflict");
    }
}

public sealed class SeatInputValidator : AbstractValidator<SeatInput>
{
    public SeatInputValidator() => RuleFor(x => x.Seats).GreaterThan(0);
}
