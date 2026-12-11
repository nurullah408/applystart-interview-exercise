using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Applystart.Web.Features.Import;

/// Pure helpers. Nothing here guesses: unparseable or ambiguous input returns null / a failure reason.
public static partial class Normalizers
{
    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// " a-1001 " -> "A-1001"
    public static string? CaseRef(string? s) => Clean(s)?.ToUpperInvariant();

    /// "S001" / "s-1" / "S-001" -> "S-001"
    public static string? StudentRef(string? s)
    {
        var c = Clean(s);
        if (c is null) return null;
        var m = StudentRefRegex().Match(c);
        return m.Success ? $"S-{int.Parse(m.Groups[1].Value):000}" : c.ToUpperInvariant();
    }

    public static string? Email(string? s) => Clean(s)?.ToLowerInvariant();

    /// Case-insensitive comparison key for free text (names, progress, lead source).
    public static string? Key(string? s) =>
        Clean(s) is { } c ? WhitespaceRegex().Replace(c, " ").ToLowerInvariant() : null;

    /// "Boston Univ." -> "boston univ", "University of Michigan - Ann Arbor" -> "university of michigan ann arbor"
    public static string? ProgramKey(string? s)
    {
        var c = Clean(s);
        if (c is null) return null;
        var sb = new StringBuilder();
        foreach (var ch in c.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        return WhitespaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    /// Splits the Documents cell on line breaks / semicolons.
    public static IReadOnlyList<string> SplitFilenames(string? s) =>
        (s ?? "").Split(['\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static readonly string[] UnambiguousFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss",
        "dd MMM yyyy", "d MMM yyyy", "dd MMM yyyy HH:mm", "d MMM yyyy HH:mm",
        "MMM d, yyyy", "MMM dd, yyyy", "MMMM d, yyyy",
    ];

    /// Excel date cells arrive as DateTime; text cells use the formats above. "01/13/2027" is accepted only when
    /// exactly one reading is valid (a part > 12). "02/03/2027" is ambiguous and rejected, never guessed.
    public static DateParseResult ParseDate(object? raw)
    {
        switch (raw)
        {
            case null: return DateParseResult.Empty;
            case DateTime dt: return DateParseResult.Ok(dt);
            case DateTimeOffset dto: return DateParseResult.Ok(dto.DateTime);
        }

        var text = Clean(raw.ToString());
        if (text is null) return DateParseResult.Empty;

        if (DateTime.TryParseExact(text, UnambiguousFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return DateParseResult.Ok(d);

        var m = SlashDateRegex().Match(text);
        if (m.Success)
        {
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[3].Value);
            var us = a <= 12 && b > 12;   // MM/DD/YYYY only when day is unmistakable
            var eu = b <= 12 && a > 12;   // DD/MM/YYYY
            if (us && TryDate(y, a, b, out d)) return DateParseResult.Ok(d);
            if (eu && TryDate(y, b, a, out d)) return DateParseResult.Ok(d);
            return DateParseResult.Fail($"'{text}' is an ambiguous or invalid date");
        }
        return DateParseResult.Fail($"'{text}' is not a valid date");
    }

    private static bool TryDate(int y, int m, int d, out DateTime dt)
    {
        try { dt = new DateTime(y, m, d); return true; }
        catch (ArgumentOutOfRangeException) { dt = default; return false; }
    }

    [GeneratedRegex(@"^S-?0*(\d+)$", RegexOptions.IgnoreCase)] private static partial Regex StudentRefRegex();
    [GeneratedRegex(@"\s+")] private static partial Regex WhitespaceRegex();
    [GeneratedRegex(@"^(\d{1,2})/(\d{1,2})/(\d{4})$")] private static partial Regex SlashDateRegex();
}

public readonly record struct DateParseResult(DateTime? Value, bool IsEmpty, string? Error)
{
    public static DateParseResult Empty => new(null, true, null);
    public static DateParseResult Ok(DateTime d) => new(d, false, null);
    public static DateParseResult Fail(string error) => new(null, false, error);
    public bool Failed => Error is not null;
    public DateOnly? Date => Value is { } v ? DateOnly.FromDateTime(v) : null;
    /// Always UTC: Npgsql rejects timestamptz values with a non-zero offset.
    public DateTimeOffset? Utc => Value is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : null;
}
