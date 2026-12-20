namespace UrlShortener.Api.Services;

public static class Base62
{
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public static string Encode(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (value == 0) return "0";

        Span<char> buf = stackalloc char[11]; // long.MaxValue base62'de 11 hane
        var i = buf.Length;
        while (value > 0)
        {
            buf[--i] = Alphabet[(int)(value % 62)];
            value /= 62;
        }
        return new string(buf[i..]);
    }

    public static long Decode(string s)
    {
        ArgumentException.ThrowIfNullOrEmpty(s);
        long result = 0;
        foreach (var c in s)
        {
            var idx = Alphabet.IndexOf(c);
            if (idx < 0) throw new FormatException($"Geçersiz Base62 karakteri: '{c}'");
            result = checked(result * 62 + idx);
        }
        return result;
    }

    public static bool IsValid(string s) => s.Length > 0 && s.All(c => Alphabet.Contains(c));
}
