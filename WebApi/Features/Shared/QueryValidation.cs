using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebApi.Features.Shared;

public sealed class QueryValidation<T>(IValidator<T> validator) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.ActionArguments.Values.OfType<T>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        var values = context.HttpContext.Request.Query;
        var hasEmptyValue = context.ModelState.Keys.Any(key => string.IsNullOrWhiteSpace(values[key].FirstOrDefault()));
        if (!result.IsValid || hasEmptyValue)
        {
            context.Result = ((ControllerBase)context.Controller).Problem(statusCode: 400);
            return;
        }

        await next();
    }
}
