namespace DataAccessLayer.Entities;

public sealed class BookingConflict(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}
