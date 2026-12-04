using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hub.Core.Accounts;

/// <summary>
/// Password hashing: PBKDF2-HMAC-SHA256 with 600,000 iterations and a 16-byte random salt, OWASP's
/// figure for PBKDF2. A password is NFKC-normalized first, so the same characters typed on another
/// keyboard still match. Any password is accepted, up to <see cref="MaxLength"/> characters.
/// </summary>
public static class Passwords
{
    public const string Algorithm = "pbkdf2-sha256";
    public const int Iterations = 600_000;

    /// <summary>Longer passwords are refused so a request can't make the hub hash megabytes.</summary>
    public const int MaxLength = 256;

    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    /// <summary>The reason a new password can't be used, or null.</summary>
    public static string? Check(string? password) => password switch
    {
        null or "" => "A password is needed.",
        { Length: > MaxLength } => $"Use at most {MaxLength.ToString(CultureInfo.InvariantCulture)} characters.",
        _ when Normalized(password) is null => "That password has characters that can't be used.",
        _ => null,
    };

    /// <summary>A new hash for a password that passed <see cref="Check"/>.</summary>
    public static PasswordHash Hash(string password)
    {
        if (Check(password) is { } problem) throw new ArgumentException(problem, nameof(password));
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, Iterations)!;
        return new PasswordHash(Algorithm, Iterations, Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    /// <summary>
    /// Whether <paramref name="password"/> matches. False for a hash this hub can't read (another
    /// algorithm, or a damaged file), never an exception.
    /// </summary>
    public static bool Verify(string password, PasswordHash stored)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(stored);
        if (stored.Algorithm != Algorithm || stored.Iterations is < 1 or > 10_000_000 || password.Length > MaxLength) return false;
        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(stored.Salt);
            expected = Convert.FromBase64String(stored.Hash);
        }
        catch (FormatException)
        {
            return false;
        }
        if (salt.Length == 0 || expected.Length != HashBytes) return false;
        return Derive(password, salt, stored.Iterations) is { } actual && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>True when the hash is weaker than what <see cref="Hash"/> makes today.</summary>
    public static bool NeedsRehash(PasswordHash stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return stored.Algorithm != Algorithm || stored.Iterations < Iterations;
    }

    /// <summary>Whether a stored hash is one this hub can check (used when reading the file).</summary>
    public static bool IsReadable(PasswordHash stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        if (stored.Algorithm != Algorithm || stored.Iterations < 1) return false;
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(stored.Salt, buffer, out var saltLength) && saltLength > 0
            && Convert.TryFromBase64String(stored.Hash, buffer, out var hashLength) && hashLength == HashBytes;
    }

    // Null when the text isn't valid Unicode (a lone surrogate, which JSON can carry).
    private static byte[]? Derive(string password, byte[] salt, int iterations) =>
        Normalized(password) is { } text
            ? Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(text), salt, iterations, HashAlgorithmName.SHA256, HashBytes)
            : null;

    private static string? Normalized(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
