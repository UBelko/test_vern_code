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
        // решение: пропуск и неверный формат различаем по полю errors.
        if (string.IsNullOrWhiteSpace(value))
            context.ModelState.TryAddModelError(name, new RequiredAttribute().FormatErrorMessage(name));

        context.Result = ModelBindingResult.Success(
            context.ModelType == typeof(DateOnly?) ? ParseDate(value) : ParseInstant(value));
        return Task.CompletedTask;
    }

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : null;

    private static DateTime? ParseInstant(string? value)
    {
        if (value is null)
            return null;

        var dot = value.IndexOf('.');
        if (dot >= 0 && (dot == value.Length - 1 || !char.IsAsciiDigit(value[dot + 1])))
            return null;

        return DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? instant.UtcDateTime : null;
    }
}
