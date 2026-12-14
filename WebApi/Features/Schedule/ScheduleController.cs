using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Features.Schedule;

[Route("schedule")]
public sealed class ScheduleController(GetSchedule query) : ClubController
{
    private static readonly string[] Formats =
        ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    [HttpGet]
    [ProducesResponseType<SchedulePage>(200)]
    public async Task<ActionResult<SchedulePage>> List(
        [FromQuery, Required] string from, [FromQuery, Required] string to,
        CancellationToken ct, [FromQuery] long? roomId = null, [FromQuery, Range(1, 100)] int limit = 20,
        [FromQuery] string? continuationToken = null)
    {
        if (!Instant(from, out var first) || !Instant(to, out var end) || first >= end ||
            (roomId == null && Request.Query.ContainsKey("roomId")) ||
            (continuationToken == null && Request.Query.ContainsKey("continuationToken")))
            return Problem(statusCode: 400);

        var page = await query.ExecuteAsync(CurrentUserId, first, end, roomId, limit, continuationToken, ct);
        return page is null ? Problem(statusCode: 400) : page;
    }

    private static bool Instant(string value, out DateTime utc)
    {
        var valid = DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var parsed);
        utc = parsed.UtcDateTime;
        return valid;
    }
}
