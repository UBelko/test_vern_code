namespace DataAccessLayer.Errors;

public sealed class BookingConflictReason
{
    private BookingConflictReason(string code) => Code = code;

    public string Code { get; }

    public static readonly BookingConflictReason CapacityExceeded = new("capacity-exceeded");
    public static readonly BookingConflictReason PassExhausted = new("pass-exhausted");
    public static readonly BookingConflictReason PassExpired = new("pass-expired");
    public static readonly BookingConflictReason ClassStarted = new("class-started");
    public static readonly BookingConflictReason ClassCancelled = new("class-cancelled");
    public static readonly BookingConflictReason IdempotencyConflict = new("idempotency-conflict");
    public static readonly BookingConflictReason EnrollmentCancelled = new("enrollment-cancelled");
    public static readonly BookingConflictReason PassBalanceOverflow = new("pass-balance-overflow");
    public static readonly BookingConflictReason SeatsAvailable = new("seats-available");
    public static readonly BookingConflictReason AlreadyWaiting = new("already-waiting");
    public static readonly BookingConflictReason GroupTooLarge = new("group-too-large");
    public static readonly BookingConflictReason AlreadyPromoted = new("already-promoted");
}
