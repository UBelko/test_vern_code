using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using WebApi.Features.Analytics;
using WebApi.Features.Schedule;

namespace WebApi.Features;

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

internal sealed class QueryParameterMetadata : IBindingMetadataProvider
{
    public void CreateBindingMetadata(BindingMetadataProviderContext context)
    {
        if (context.Key.ContainerType != typeof(LoadRequest) && context.Key.ContainerType != typeof(ScheduleRequest))
            return;

        // решение: сохраняем текст ошибки исходного параметра без добавления имени свойства DTO.
        var messages = context.BindingMetadata.ModelBindingMessageProvider ??= new DefaultModelBindingMessageProvider();
        messages.SetAttemptedValueIsInvalidAccessor((value, _) => messages.NonPropertyAttemptedValueIsInvalidAccessor(value));
    }
}
