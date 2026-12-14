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
            options.OperationFilter<ClubOpenApi>();
            options.SchemaFilter<ClubOpenApi>();
            options.DocumentFilter<ClubOpenApi>();
        });
    }
}

public sealed class ClubOpenApi : IOperationFilter, ISchemaFilter, IDocumentFilter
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
        if (operation.RequestBody != null)
            operation.Responses["415"] = new OpenApiResponse { Description = "Unsupported Media Type" };

        if (context.MethodInfo.DeclaringType?.IsAssignableTo(typeof(ClubController)) != true)
            return;

        var bearer = new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference { Id = "Bearer", Type = ReferenceType.SecurityScheme }
        };
        operation.Security.Add(new OpenApiSecurityRequirement { [bearer] = Array.Empty<string>() });
        if (operation.Responses.TryGetValue("409", out var conflict))
        {
            conflict.Content.Clear();
            conflict.Content["application/problem+json"] = new OpenApiMediaType
            {
                Schema = new OpenApiSchema
                {
                    Type = "object",
                    Required = new HashSet<string> { "title", "status", "reason" },
                    Properties =
                    {
                        ["status"] = new OpenApiSchema { Type = "integer", Enum = { new OpenApiInteger(409) } },
                        ["title"] = new OpenApiSchema { Type = "string" },
                        ["reason"] = new OpenApiSchema
                        {
                            Type = "string",
                            Enum = Reasons(context).Select(x => (IOpenApiAny)new OpenApiString(x)).ToList()
                        }
                    }
                }
            };
        }

        foreach (var parameter in operation.Parameters)
        {
            if (parameter.Name is "from" or "to")
                parameter.Schema.Format = context.MethodInfo.DeclaringType == typeof(LoadController) ? "date" : null;
            if (parameter.Name == "Idempotency-Key")
                parameter.Schema.Pattern = @"\S";
        }
    }

    private static string[] Reasons(OperationFilterContext context) => context.MethodInfo.Name switch
    {
        nameof(EnrollmentsController.Create) =>
            ["capacity-exceeded", "pass-exhausted", "pass-expired", "class-started", "class-cancelled", "idempotency-conflict"],
        nameof(EnrollmentsController.Resize) =>
            ["capacity-exceeded", "pass-exhausted", "pass-expired", "class-started", "class-cancelled",
                "enrollment-cancelled", "pass-balance-overflow"],
        nameof(EnrollmentsController.Cancel) => ["class-started", "pass-balance-overflow"],
        nameof(WaitlistController.Join) =>
            ["seats-available", "already-waiting", "class-started", "class-cancelled", "group-too-large", "idempotency-conflict"],
        nameof(WaitlistController.Leave) => ["already-promoted"],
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
