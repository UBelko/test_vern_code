using System.Text.Json.Serialization;

namespace WebApi.Features.Shared.Contracts;

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed class BookingInput : SeatInput
{
    public required long ClassId { get; init; }
}
