using System.Globalization;
using System.Text;

namespace Hub.Core.Home;

/// <summary>
/// Ids and names. Ids are made once from the name ("Living room" → "living-room",
/// then "living-room-2") and never change, so renaming touches nothing else.
/// </summary>
public static class Ids
{
    public const int MaxNameLength = 40;
    private const int MaxIdLength = 40;

    /// <summary>A new id for <paramref name="name"/> that isn't in <paramref name="taken"/>.</summary>
    public static string Make(string name, string fallback, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        var stem = Slug(name);
        if (stem.Length == 0) stem = fallback;

        if (!used.Contains(stem)) return stem;
        for (var n = 2; ; n++)
        {
            var candidate = $"{stem}-{n.ToString(CultureInfo.InvariantCulture)}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    /// <summary>Lower-case letters and digits joined by hyphens; accents dropped.</summary>
    public static string Slug(string name)
    {
        var decomposed = name.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingHyphen = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(c);
            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (pendingHyphen && builder.Length > 0) builder.Append('-');
                builder.Append(lower);
                pendingHyphen = false;
            }
            else
            {
                pendingHyphen = true;
            }
        }
        var slug = builder.ToString();
        return slug.Length <= MaxIdLength ? slug : slug[..MaxIdLength].TrimEnd('-');
    }

    /// <summary>The name, trimmed, or the reason it can't be used.</summary>
    public static (string? Name, string? Problem) CleanName(string? raw)
    {
        var name = raw?.Trim() ?? "";
        if (name.Length == 0) return (null, "A name is needed.");
        if (name.Length > MaxNameLength) return (null, $"Use at most {MaxNameLength} characters.");
        if (name.Any(char.IsControl)) return (null, "Names can't contain control characters.");
        return (name, null);
    }
}
