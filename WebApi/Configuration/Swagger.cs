using DataAccessLayer.Errors;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using WebApi.Auth;
using WebApi.Features.Analytics;
using WebApi.Features.Enrollments;
using WebApi.Features.Enrollments.Contracts;
using WebApi.Features.Shared;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Waitlist;
using static DataAccessLayer.Errors.BookingConflictReason;

namespace WebApi.Configuration;

internal static class SwaggerRegistration
{
    public static void AddClubSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "Fitness Club API", Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });
            options.SupportNonNullableReferenceTypes();
            options.OperationFilter<SwaggerFilters>();
            options.SchemaFilter<SwaggerFilters>();
            options.DocumentFilter<SwaggerFilters>();
        });
    }
}

internal sealed class SwaggerFilters : IOperationFilter, ISchemaFilter, IDocumentFilter
{
    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        document.Paths["/health"] = new OpenApiPathItem
        {
            Operations =
            {
                [OperationType.Get] = new OpenApiOperation
                {
                    Summary = "Проверка живости процесса",
                    Responses =
                    {
                        ["200"] = new OpenApiResponse
                        {
                            Description = "Healthy",
                            Content = { ["text/plain"] = new OpenApiMediaType { Schema = new OpenApiSchema { Type = "string" } } }
                        }
                    }
                }
            }
        };
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType?.IsAssignableTo(typeof(ClubController)) != true)
            return;

        var bearer = new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference { Id = "Bearer", Type = ReferenceType.SecurityScheme }
        };
        operation.Security.Add(new OpenApiSecurityRequirement { [bearer] = Array.Empty<string>() });
        if (operation.Responses.TryGetValue("409", out var conflict))
        {
            var problem = conflict.Content["application/problem+json"];
            problem.Schema = new OpenApiSchema
            {
                AllOf = { problem.Schema },
                Required = new HashSet<string> { "title", "status", "reason" },
                Properties =
                {
                    ["reason"] = new OpenApiSchema
                    {
                        Type = "string",
                        Enum = Reasons(context).Select(x => (IOpenApiAny)new OpenApiString(x.Code)).ToList()
                    }
                }
            };
        }

        foreach (var parameter in operation.Parameters)
        {
            if (parameter.Name == "Idempotency-Key")
                parameter.Schema.Pattern = @"\S";
            if (parameter.Name is not ("from" or "to"))
                continue;

            var report = context.MethodInfo.DeclaringType == typeof(LoadController);
            var start = parameter.Name == "from";
            parameter.Schema.Format = report ? "date" : null;
            parameter.Description = report
                ? "Дата UTC включительно. Допустим отчёт за один день."
                : (start ? "Начало включительно." : "Конец не включён, строго позже from.") +
                  " ISO 8601. Без смещения используется UTC.";
            parameter.Example = new OpenApiString(report ? "2026-09-22"
                : start ? "2026-09-22T00:00:00Z" : "2026-09-23T00:00:00Z");
        }
    }

    private static BookingConflictReason[] Reasons(OperationFilterContext context) => context.MethodInfo.Name switch
    {
        nameof(EnrollmentsController.Create) =>
            [CapacityExceeded, PassExhausted, PassExpired, ClassStarted, ClassCancelled, IdempotencyConflict],
        nameof(EnrollmentsController.Resize) =>
            [CapacityExceeded, PassExhausted, PassExpired, ClassStarted, ClassCancelled, EnrollmentCancelled, PassBalanceOverflow],
        nameof(EnrollmentsController.Cancel) => [ClassStarted, PassBalanceOverflow],
        nameof(WaitlistController.Join) =>
            [SeatsAvailable, AlreadyWaiting, ClassStarted, ClassCancelled, GroupTooLarge, IdempotencyConflict],
        nameof(WaitlistController.Leave) => [AlreadyPromoted],
        _ => []
    };

    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        var type = context.Type;
        if (type.Namespace?.StartsWith("WebApi.Features", StringComparison.Ordinal) != true &&
            type != typeof(LoginRequest) && type != typeof(LoginResponse))
            return;

        schema.AdditionalPropertiesAllowed = type == typeof(BookingInput) || type == typeof(SeatInput) || type == typeof(LoginRequest);
        foreach (var (name, field) in schema.Properties)
        {
            schema.Required.Add(name);
            if (name is "seats" or "position")
                field.Minimum = 1;
            if (name is "remainingVisits" or "refundedVisits" or "capacity" or "freeSeats" or "mySeats"
                or "classesCount" or "totalCapacity" or "bookedSeats")
                field.Minimum = 0;
            if (name == "status")
            {
                if (type == typeof(BookingCreated) || type == typeof(BookingCard))
                    field.Enum.Add(new OpenApiString("active"));
                if (type != typeof(BookingCreated))
                    field.Enum.Add(new OpenApiString("cancelled"));
            }
        }
    }
}
