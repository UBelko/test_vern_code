using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Controllers;

namespace WebApi.Features.Shared;

[ApiController]
[Authorize]
[ProducesResponseType<ProblemDetails>(400, "application/problem+json")]
[ProducesResponseType(typeof(void), 401)]
[ProducesResponseType<ProblemDetails>(429, "application/problem+json")]
public abstract class ClubController : BaseApiController;
