using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Controllers;

namespace WebApi.Features;

[ApiController]
[Authorize]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType(401)]
[ProducesResponseType<ProblemDetails>(429)]
public abstract class ClubController : BaseApiController;

public sealed record RoomInfo(long Id, string Name);
