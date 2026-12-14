using Microsoft.AspNetCore.Mvc;
using WebApi.Features.Schedule.Contracts;
using WebApi.Features.Schedule.Queries;
using WebApi.Features.Shared;

namespace WebApi.Features.Schedule;

[Route("schedule")]
public sealed class ScheduleController(GetScheduleQuery query) : ClubController
{
    [HttpGet]
    [TypeFilter<QueryValidation<ScheduleRequest>>]
    [ProducesResponseType<SchedulePage>(200, "application/json")]
    public async Task<ActionResult<SchedulePage>> List([FromQuery(Name = "")] ScheduleRequest request, CancellationToken ct)
    {
        var page = await query.ExecuteAsync(CurrentUserId, request, ct);
        return page is null ? Problem(statusCode: 400) : page;
    }
}
