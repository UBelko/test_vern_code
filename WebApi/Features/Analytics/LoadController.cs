using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Features.Analytics;

[Authorize(Roles = AdminRole)]
[Route("analytics/load")]
public sealed class LoadController(GetLoad query) : ClubController
{
    [HttpGet]
    [ProducesResponseType<LoadReport>(200)]
    [ProducesResponseType(403)]
    public async Task<ActionResult<LoadReport>> Load(
        [FromQuery, Required] string from, [FromQuery, Required] string to,
        CancellationToken ct, [FromQuery] long? roomId = null)
    {
        if (!DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            !DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last) ||
            last < first || (roomId == null && Request.Query.ContainsKey("roomId")))
            return Problem(statusCode: 400);

        return await query.ExecuteAsync(first, last, roomId, ct);
    }
}
