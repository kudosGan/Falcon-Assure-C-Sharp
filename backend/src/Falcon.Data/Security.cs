using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Falcon.Data;

/// <summary>Password hashing (Argon2id), random tokens and TOTP codes.</summary>
public static class Security
{
    public const int MinPassword = 12;

    // The same cost as the Python backend's library defaults.
    private const int MemoryKib = 65536, Iterations = 3, Parallelism = 4, SaltBytes = 16, HashBytes = 32;

    /// <summary>Verified against when an email is unknown, so both answers take the same time.</summary>
    public static readonly string DummyHash = HashPassword("timing-equaliser-not-a-real-password");

    /// <summary>Returns the standard PHC string: $argon2id$v=19$m=..,t=..,p=..$salt$hash</summary>
    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, MemoryKib, Iterations, Parallelism, HashBytes);
        return $"$argon2id$v=19$m={MemoryKib},t={Iterations},p={Parallelism}${Encode(salt)}${Encode(hash)}";
    }

    public static bool VerifyPassword(string stored, string password)
    {
        try
        {
            var parts = stored.Split('$');
            if (parts.Length != 6 || parts[1] != "argon2id")
            {
                return false;
            }
            var cost = parts[3].Split(',').Select(p => int.Parse(p[2..])).ToArray();
            var expected = Decode(parts[5]);
            var actual = Derive(password, Decode(parts[4]), cost[0], cost[1], cost[2], expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt, int memory, int iterations, int parallelism, int length)
    {
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memory,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon.GetBytes(length);
    }

    private static string Encode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=');

    private static byte[] Decode(string text) =>
        Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '='));

    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string TokenHash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    // ---------- TOTP (RFC 6238: HMAC-SHA1, 30 seconds, 6 digits) ----------

    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewTotpSecret()
    {
        var text = new char[32];
        for (var i = 0; i < text.Length; i++)
        {
            text[i] = Base32[RandomNumberGenerator.GetInt32(32)];
        }
        return new string(text);
    }

    public static string TotpUri(string secret, string email, string issuer)
    {
        var name = Uri.EscapeDataString(issuer);
        return $"otpauth://totp/{name}:{Uri.EscapeDataString(email)}?secret={secret}&issuer={name}";
    }

    public static string TotpCode(string secret, DateTimeOffset at)
    {
        var step = at.ToUnixTimeSeconds() / 30;
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(FromBase32(secret), counter);
        var offset = hash[^1] & 0x0f;
        var value = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & 0x7fffffff;
        return (value % 1_000_000).ToString("D6");
    }

    /// <summary>Accepts the current code and the one on either side, for clock drift.</summary>
    public static bool VerifyTotp(string secret, string code)
    {
        if (secret.Length == 0)
        {
            return false;
        }
        var given = Encoding.UTF8.GetBytes(code.Trim());
        var now = DateTimeOffset.UtcNow;
        return new[] { -30, 0, 30 }.Any(drift =>
            CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(TotpCode(secret, now.AddSeconds(drift)))));
    }

    private static byte[] FromBase32(string text)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text.TrimEnd('=').ToUpperInvariant())
        {
            var value = Base32.IndexOf(c);
            if (value < 0)
            {
                throw new FormatException("Not base32");
            }
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
            }
        }
        return [.. bytes];
    }
}

/// <summary>Sliding window kept in process memory (one API process; use Redis to scale out).</summary>
public sealed class RateLimiter(int limit, int seconds)
{
    private readonly ConcurrentDictionary<string, Queue<long>> _hits = new();

    public bool Allow(string key)
    {
        var queue = _hits.GetOrAdd(key, _ => new Queue<long>());
        lock (queue)
        {
            var now = Stopwatch.GetTimestamp();
            while (queue.Count > 0 && Stopwatch.GetElapsedTime(queue.Peek(), now).TotalSeconds > seconds)
            {
                queue.Dequeue();
            }
            if (queue.Count >= limit)
            {
                return false;
            }
            queue.Enqueue(now);
            return true;
        }
    }
}
