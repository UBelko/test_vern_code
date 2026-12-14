namespace DataAccessLayer.Errors;

public enum BookingResource
{
    Class,
    Enrollment,
    WaitlistEntry
}

public sealed class BookingNotFoundException(BookingResource resource) : Exception
{
    public BookingResource Resource { get; } = resource;
}
