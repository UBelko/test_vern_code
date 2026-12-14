using Microsoft.AspNetCore.Mvc;
using WebApi.Auth;

namespace WebApi.Controllers;

[ApiController]
[Route("auth")]
public sealed class AuthController(Login login) : ControllerBase
{
    [HttpPost("login")]
    [ProducesResponseType<LoginResponse>(200)]
    [ProducesResponseType<ProblemDetails>(400)]
    [ProducesResponseType(401)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await login.ExecuteAsync(request, ct);
        return result == null ? Unauthorized() : Ok(result);
    }
}
