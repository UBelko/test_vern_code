using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetailsService)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (ValidationException error) when (!context.Response.HasStarted)
        {
            await Results.ValidationProblem(error.Errors.GroupBy(x => x.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray())).ExecuteAsync(context);
        }
        catch (BookingNotFound) when (!context.Response.HasStarted)
        {
            await Results.Problem(statusCode: 404).ExecuteAsync(context);
        }
        catch (BookingConflict error) when (!context.Response.HasStarted)
        {
            await Results.Problem(statusCode: 409, extensions: new Dictionary<string, object?>
            {
                ["reason"] = error.Reason
            }).ExecuteAsync(context);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Unhandled exception while processing {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;

            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Internal server error"
                }
            });
        }
    }
}
