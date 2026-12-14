namespace DataAccessLayer.Errors;

public sealed class BookingConflictException(BookingConflictReason reason) : Exception(reason.Code)
{
    public BookingConflictReason Reason { get; } = reason;
}
