using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace WebApi.Features.Enrollments;

[Route("enrollments")]
[ProducesResponseType(typeof(ProblemDetails), 404)]
public sealed class EnrollmentsController(BookingService bookings) : ClubController
{
    [HttpPost]
    [ProducesResponseType<BookingCreated>(201)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> Create(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] BookingInput input,
        [FromHeader(Name = "Idempotency-Key"), Required] string key, CancellationToken ct)
    {
        return StatusCode(201, await bookings.CreateAsync(CurrentUserId, input, key, ct));
    }

    [HttpPost("{id}/seats")]
    [ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<BookingCard>(200)]
    public Task<BookingCard> Resize(long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] SeatInput input, CancellationToken ct)
    {
        return bookings.ResizeAsync(CurrentUserId, id, input.Seats, ct);
    }

    [HttpPost("{id}/cancel")]
    [ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<Cancellation>(200)]
    public Task<Cancellation> Cancel(long id, CancellationToken ct)
    {
        return bookings.CancelAsync(CurrentUserId, id, ct);
    }

    [HttpPost("waitlist")]
    [ProducesResponseType<Queued>(201)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> Join(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] BookingInput input,
        [FromHeader(Name = "Idempotency-Key"), Required] string key, CancellationToken ct)
    {
        return StatusCode(201, await bookings.JoinAsync(CurrentUserId, input, key, ct));
    }

    [HttpPost("waitlist/{id}/cancel")]
    [ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<LeftQueue>(200)]
    public Task<LeftQueue> Leave(long id, CancellationToken ct)
    {
        return bookings.LeaveAsync(CurrentUserId, id, ct);
    }

    [HttpGet("{id}")]
    [ProducesResponseType<BookingCard>(200)]
    public Task<BookingCard> Get(long id, CancellationToken ct)
    {
        return bookings.CardAsync(CurrentUserId, id, ct);
    }
}
