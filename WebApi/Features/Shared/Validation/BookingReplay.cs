using DataAccessLayer.Errors;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Shared.Validation;

internal static class BookingReplay
{
    public static void VerifyReplay(this BookingInput input, long originalClass, int originalSeats)
    {
        // решение: повтор с другими значимыми полями отклоняем, чтобы ключ не обозначал две покупки.
        if (input.ClassId != originalClass || input.Seats != originalSeats)
            throw new BookingConflictException(BookingConflictReason.IdempotencyConflict);
    }
}
