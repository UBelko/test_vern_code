using Microsoft.AspNetCore.Mvc;
using WebApi.Auth;
using WebApi.Features.Auth.Commands;

namespace WebApi.Controllers;

[ApiController]
[Route("auth")]
public sealed class AuthController(LoginCommand command) : ControllerBase
{
    [HttpPost("login")]
    [ProducesResponseType<LoginResponse>(200)]
    [ProducesResponseType<ProblemDetails>(400)]
    [ProducesResponseType(401)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await command.ExecuteAsync(request, ct);
        return result == null ? Unauthorized() : Ok(result);
    }
}
