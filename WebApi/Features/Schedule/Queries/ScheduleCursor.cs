using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using WebApi.Auth;
using WebApi.Features.Schedule.Contracts;

namespace WebApi.Features.Schedule.Queries;

// решение: подпись связывает курсор с интервалом и залом, одинаковый ключ работает на всех хостах.
internal sealed class ScheduleCursor(JwtOptions jwt, ScheduleRequest request)
{
    private readonly byte[] _key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwt.Key),
        Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"schedule:{request.From!.Value.Ticks}:{request.To!.Value.Ticks}:{request.RoomId}")));

    public string Encode(DateTime start, long id)
    {
        var data = new byte[48];
        BinaryPrimitives.WriteInt64BigEndian(data, start.Ticks);
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(8), id);
        HMACSHA256.HashData(_key, data.AsSpan(0, 16), data.AsSpan(16));
        return WebEncoders.Base64UrlEncode(data);
    }

    public bool TryDecode(string token, out DateTime start, out long id)
    {
        start = default;
        id = default;
        if (token.Length != 64 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return false;

        var data = WebEncoders.Base64UrlDecode(token);
        var expected = HMACSHA256.HashData(_key, data.AsSpan(0, 16));
        if (!CryptographicOperations.FixedTimeEquals(expected, data.AsSpan(16)))
            return false;

        start = new DateTime(BinaryPrimitives.ReadInt64BigEndian(data), DateTimeKind.Utc);
        id = BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(8));
        return true;
    }
}
