using System.Text;
using BeniCorn.Core.Memory;

namespace BeniCorn.Hle;

/// <summary>Reads bounded, null-terminated strings from guest memory.</summary>
public static class GuestStringReader
{
    public static string ReadUtf8Z(GuestMemory memory, uint address, int maxBytes = 4096)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ValidateLimit(maxBytes);
        var bytes = new List<byte>(Math.Min(maxBytes, 256));
        for (var i = 0; i < maxBytes; i++)
        {
            var current = CheckedAddress(address, (uint)i);
            Span<byte> one = stackalloc byte[1];
            memory.Read(current, one);
            if (one[0] == 0) return Encoding.UTF8.GetString(bytes.ToArray());
            bytes.Add(one[0]);
        }
        throw new InvalidDataException($"Guest UTF-8 string at 0x{address:X8} is not terminated within {maxBytes} bytes.");
    }

    public static string ReadUtf16Z(GuestMemory memory, uint address, int maxCharacters = 2048)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ValidateLimit(maxCharacters);
        var bytes = new byte[checked(maxCharacters * 2)];
        var length = 0;
        for (var i = 0; i < maxCharacters; i++)
        {
            var current = CheckedAddress(address, checked((uint)(i * 2)));
            memory.Read(current, bytes.AsSpan(i * 2, 2));
            if (bytes[i * 2] == 0 && bytes[i * 2 + 1] == 0)
            {
                length = i * 2;
                return Encoding.Unicode.GetString(bytes, 0, length);
            }
        }
        throw new InvalidDataException($"Guest UTF-16 string at 0x{address:X8} is not terminated within {maxCharacters} characters.");
    }

    private static uint CheckedAddress(uint address, uint offset)
    {
        var result = (ulong)address + offset;
        if (result > uint.MaxValue) throw new AccessViolationException("Guest string address overflow.");
        return (uint)result;
    }

    private static void ValidateLimit(int limit)
    {
        if (limit <= 0 || limit > 1_048_576) throw new ArgumentOutOfRangeException(nameof(limit));
    }
}
