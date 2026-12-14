using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using WebApi.Features.Analytics.Contracts;
using WebApi.Features.Schedule.Contracts;

namespace WebApi.Configuration;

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
