using System.Text.Json.Serialization;

namespace WebApi.Features.Shared.Contracts;

[JsonNumberHandling(JsonNumberHandling.Strict)]
public class SeatInput
{
    public required int Seats { get; init; }
}
