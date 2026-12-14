using System.Diagnostics;

namespace WebApi.Middleware;

internal static partial class RequestLog
{
    public static void Write(ILogger logger, HttpContext context, TimeSpan elapsed, string? reason, Exception? failure)
    {
        // решение: пишем шаблон маршрута и тип сбоя. Адрес, тело, заголовки и текст исключения могут содержать секреты.
        var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var route = template == null ? "unmatched" : "/" + template.TrimStart('/');
        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        var method = context.Request.Method;
        var status = context.Response.StatusCode;
        var ms = Math.Round(elapsed.TotalMilliseconds, 3);

        if (failure is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
            Aborted(logger, method, route, ms, traceId);
        else if (failure != null)
        {
            var cause = failure.GetBaseException();
            Failed(logger, method, route, status, ms, traceId, cause.GetType().FullName, cause.StackTrace);
        }
        else
        {
            var level = status switch
            {
                >= 500 => LogLevel.Error,
                StatusCodes.Status429TooManyRequests => LogLevel.Warning,
                _ => LogLevel.Information
            };
            Completed(logger, level, method, route, status, ms, traceId, reason);
        }
    }

    [LoggerMessage(EventId = 1000, Message = "{Method} {Route} returned {StatusCode} in {ElapsedMs} ms. Trace {TraceId}. {Reason}")]
    private static partial void Completed(ILogger logger, LogLevel level, string method, string route,
        int statusCode, double elapsedMs, string traceId, string? reason);

    [LoggerMessage(1001, LogLevel.Error,
        "{Method} {Route} failed with {StatusCode} in {ElapsedMs} ms. Trace {TraceId}. {ErrorType} {StackTrace}")]
    private static partial void Failed(ILogger logger, string method, string route, int statusCode,
        double elapsedMs, string traceId, string? errorType, string? stackTrace);

    [LoggerMessage(1002, LogLevel.Information, "{Method} {Route} aborted after {ElapsedMs} ms. Trace {TraceId}")]
    private static partial void Aborted(ILogger logger, string method, string route, double elapsedMs, string traceId);
}
