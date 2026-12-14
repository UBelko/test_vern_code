using System.Security.Claims;
using DataAccessLayer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using WebApi.Features.Shared;

namespace WebApi.Middleware;

public sealed class MemberQuotaMiddleware(RequestDelegate next)
{
    // решение: общее скользящее окно по часам Redis, включая 400 и 403 после аутентификации.
    private const string Admit = """
        local time = redis.call('TIME')
        local now = time[1] * 1000000 + time[2]
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now - 60000000)
        if redis.call('ZCARD', KEYS[1]) >= 60 then return 0 end
        redis.call('ZADD', KEYS[1], now, ARGV[1])
        redis.call('EXPIRE', KEYS[1], 60)
        return 1
        """;

    public async Task InvokeAsync(HttpContext context, IConnectionMultiplexer redis, ClubDbContext db)
    {
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user != null && action?.ControllerTypeInfo.IsAssignableTo(typeof(ClubController)) == true)
        {
            var key = $"club:{db.Database.GetDbConnection().Database}:quota:{user}";
            var admitted = await redis.GetDatabase().ScriptEvaluateAsync(Admit, [key], [Guid.NewGuid().ToString("N")]);
            if ((int)admitted == 0)
            {
                await Results.Problem(statusCode: 429).ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }
}
