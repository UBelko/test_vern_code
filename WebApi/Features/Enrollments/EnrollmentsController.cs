using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Features.Enrollments;

[Route("enrollments")]
[ProducesResponseType<ProblemDetails>(404)]
public sealed class EnrollmentsController(BookingService bookings) : ClubController
{
    [HttpPost]
    [ProducesResponseType<BookingCreated>(201)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> Create(BookingInput input,
        [FromHeader(Name = "Idempotency-Key"), Required] string key, CancellationToken ct)
    {
        return StatusCode(201, await bookings.CreateAsync(CurrentUserId, input, key, ct));
    }

    [HttpGet("{id}")]
    public Task<BookingCard> Get(long id, CancellationToken ct)
    {
        return bookings.CardAsync(CurrentUserId, id, ct);
    }
}
