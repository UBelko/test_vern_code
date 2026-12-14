using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace WebApi.Features.Shared;

public sealed class QueryDateBinder : IModelBinder
{
    private static readonly string[] Formats =
        ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    public Task BindModelAsync(ModelBindingContext context)
    {
        var name = context.ModelName;
        var value = context.ValueProvider.GetValue(name).FirstValue;
        // решение: пропуск даёт ошибку поля, неверный формат отклоняет валидатор с прежним ответом 400.
        if (string.IsNullOrWhiteSpace(value))
            context.ModelState.TryAddModelError(name, new RequiredAttribute().FormatErrorMessage(name));

        context.Result = ModelBindingResult.Success(
            context.ModelType == typeof(DateOnly?) ? ParseDate(value) : ParseInstant(value));
        return Task.CompletedTask;
    }

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : null;

    private static DateTime? ParseInstant(string? value) =>
        DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? instant.UtcDateTime : null;
}
