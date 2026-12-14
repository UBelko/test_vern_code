using System.ComponentModel.DataAnnotations;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WebApi.Features.Shared;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Waitlist.Commands;
using WebApi.Features.Waitlist.Contracts;

namespace WebApi.Features.Waitlist;

[Route("enrollments/waitlist")]
[ProducesResponseType(typeof(ProblemDetails), 404, "application/problem+json")]
public sealed class WaitlistController(IValidator<SeatInput> validator) : ClubController
{
    [HttpPost]
    [ProducesResponseType<Queued>(201, "application/json")]
    [ProducesResponseType<ProblemDetails>(409, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(415, "application/problem+json")]
    public async Task<IActionResult> Join(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow), Required] BookingInput input,
        [FromHeader(Name = "Idempotency-Key"), Required] string key,
        [FromServices] JoinWaitlistCommand command, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(input, ct);
        return StatusCode(201, await command.ExecuteAsync(CurrentUserId, input, key, ct));
    }

    [HttpPost("{id}/cancel")]
    [ProducesResponseType<LeftQueue>(200, "application/json")]
    [ProducesResponseType<ProblemDetails>(409, "application/problem+json")]
    public Task<LeftQueue> Leave(long id, [FromServices] LeaveWaitlistCommand command, CancellationToken ct) =>
        command.ExecuteAsync(CurrentUserId, id, ct);
}
