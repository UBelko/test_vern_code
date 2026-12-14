using System.Diagnostics;
using DataAccessLayer.Errors;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace WebApi.Middleware;

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetailsService)
    {
        var started = Stopwatch.GetTimestamp();
        string? reason = null;
        Exception? failure = null;
        try
        {
            await next(context);
        }
        catch (OperationCanceledException aborted) when (context.RequestAborted.IsCancellationRequested)
        {
            failure = aborted;
        }
        catch (ValidationException error) when (!context.Response.HasStarted)
        {
            await Results.ValidationProblem(error.Errors.GroupBy(x => x.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray())).ExecuteAsync(context);
        }
        catch (BookingNotFoundException error) when (!context.Response.HasStarted)
        {
            reason = error.Resource.ToString();
            await Results.Problem(statusCode: 404).ExecuteAsync(context);
        }
        catch (BookingConflictException error) when (!context.Response.HasStarted)
        {
            reason = error.Reason.Code;
            await Results.Problem(statusCode: 409, extensions: new Dictionary<string, object?>
            {
                ["reason"] = reason
            }).ExecuteAsync(context);
        }
        catch (Exception exception)
        {
            failure = exception;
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
        finally
        {
            RequestLog.Write(logger, context, Stopwatch.GetElapsedTime(started), reason, failure);
        }
    }
}
