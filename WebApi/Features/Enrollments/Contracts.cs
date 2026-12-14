using System.Text.Json.Serialization;
using DataAccessLayer.Entities;
using FluentValidation;

namespace WebApi.Features.Enrollments;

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

public sealed record Cancellation(long Id, string Status, int RefundedVisits);
public sealed record BookingCreated(long Id, long ClassId, int Seats, string Status, DateTime CreatedAt);
public sealed record ClassInfo(long Id, string Title, DateTime StartsAt, int DurationMinutes, bool IsCancelled, RoomInfo Room);
public sealed record PassInfo(int RemainingVisits, DateOnly ValidUntil);
public sealed record BookingCard(long Id, string Status, int Seats, DateTime CreatedAt, ClassInfo Class, PassInfo Pass);
