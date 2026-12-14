using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApi.Features.Analytics.Contracts;
using WebApi.Features.Analytics.Queries;
using WebApi.Features.Shared;

namespace WebApi.Features.Analytics;

[Authorize(Roles = AdminRole)]
[Route("analytics/load")]
public sealed class LoadController(GetLoadQuery query) : ClubController
{
    [HttpGet]
    [TypeFilter<QueryValidation<LoadRequest>>]
    [ProducesResponseType<LoadReport>(200, "application/json")]
    [ProducesResponseType(typeof(void), 403)]
    public Task<LoadReport> Load([FromQuery(Name = "")] LoadRequest request, CancellationToken ct) =>
        query.ExecuteAsync(request, ct);
}
