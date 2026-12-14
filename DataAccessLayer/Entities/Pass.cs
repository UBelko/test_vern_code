using Common.Database.Interfaces;
using DataAccessLayer.Errors;

namespace DataAccessLayer.Entities;

public class Pass : IEntity
{
    public long Id { get; set; }

    public long UserId { get; set; }

    public int RemainingVisits { get; set; }

    public DateOnly ValidUntil { get; set; }

    private BookingConflictReason? Rejection(int seats, DateTime now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seats);
        if (DateOnly.FromDateTime(now) > ValidUntil)
            return BookingConflictReason.PassExpired;
        return seats > RemainingVisits ? BookingConflictReason.PassExhausted : null;
    }

    public bool CanDebit(int seats, DateTime now) => Rejection(seats, now) is null;

    public void Debit(int seats, DateTime now)
    {
        if (Rejection(seats, now) is { } reason)
            throw new BookingConflictException(reason);
        RemainingVisits -= seats;
    }

    public void Refund(int visits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(visits);
        // решение: после внешнего пополнения возможен выход за пределы int. Отклоняем всю операцию без потери посещений.
        if (visits > int.MaxValue - RemainingVisits)
            throw new BookingConflictException(BookingConflictReason.PassBalanceOverflow);
        RemainingVisits += visits;
    }
}
