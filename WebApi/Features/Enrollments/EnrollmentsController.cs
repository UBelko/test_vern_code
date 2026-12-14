using System.ComponentModel.DataAnnotations;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Shared;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Enrollments;

[Route("enrollments")]
[ProducesResponseType(typeof(ProblemDetails), 404, "application/problem+json")]
public sealed class EnrollmentsController(IValidator<SeatInput> validator) : ClubController
{
    [HttpPost]
    [ProducesResponseType<BookingCreated>(201, "application/json")]
    [ProducesResponseType<ProblemDetails>(409, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(415, "application/problem+json")]
    public async Task<IActionResult> Create(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] BookingInput input,
        [FromHeader(Name = "Idempotency-Key"), Required] string key,
        [FromServices] CreateBookingCommand command, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(input, ct);
        return StatusCode(201, await command.ExecuteAsync(CurrentUserId, input, key, ct));
    }

    [HttpPost("{id}/seats")]
    [ProducesResponseType<BookingCard>(200, "application/json")]
    [ProducesResponseType<ProblemDetails>(409, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(415, "application/problem+json")]
    public async Task<BookingCard> Resize(long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] SeatInput input,
        [FromServices] ResizeBookingCommand command, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(input, ct);
        return await command.ExecuteAsync(CurrentUserId, id, input.Seats, ct);
    }

    [HttpPost("{id}/cancel")]
    [ProducesResponseType<Cancellation>(200, "application/json")]
    [ProducesResponseType<ProblemDetails>(409, "application/problem+json")]
    public Task<Cancellation> Cancel(long id, [FromServices] CancelBookingCommand command, CancellationToken ct) =>
        command.ExecuteAsync(CurrentUserId, id, ct);

    [HttpGet("{id}")]
    [ProducesResponseType<BookingCard>(200, "application/json")]
    public Task<BookingCard> Get(long id, [FromServices] GetBookingQuery query, CancellationToken ct) =>
        query.ExecuteAsync(CurrentUserId, id, ct);
}
