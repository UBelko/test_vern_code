using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using WebApi.Features.Analytics;
using WebApi.Features.Enrollments;

namespace WebApi.Features;

public sealed class ClubOpenApi : IOperationFilter, ISchemaFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType?.IsAssignableTo(typeof(ClubController)) != true)
            return;

        var bearer = new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference { Id = "Bearer", Type = ReferenceType.SecurityScheme }
        };
        operation.Security.Add(new OpenApiSecurityRequirement { [bearer] = Array.Empty<string>() });
        foreach (var parameter in operation.Parameters)
        {
            if (parameter.Name is "from" or "to" && context.MethodInfo.DeclaringType == typeof(LoadController))
                parameter.Schema.Format = "date";
            if (parameter.Name == "Idempotency-Key")
                parameter.Schema.Pattern = @"\S";
        }
    }

    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        var type = context.Type;
        if (type.Namespace?.StartsWith("WebApi.Features", StringComparison.Ordinal) != true)
            return;

        schema.AdditionalPropertiesAllowed = type == typeof(BookingInput) || type == typeof(SeatInput);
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
