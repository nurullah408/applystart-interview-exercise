using System.Net;
using System.Text.Json;

namespace Applystart.Web.Features.Programs;

public sealed class StudyQaOptions
{
    public string BaseUrl { get; set; } = "https://studyqa.com/api/v1/";
    /// Optional. Without a key the API allows 60 requests per hour per IP. Never commit it: use user-secrets or env var StudyQa__ApiKey.
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 10;
    /// Ignore deadlines closer than this many days: an imminent intake of some programme is not a realistic target.
    public int MinLeadDays { get; set; } = 30;
}

public sealed record StudyQaUniversity(int Id, string Name, string Url, string? City, string? CountryCode);
public sealed record StudyQaDeadline(DateOnly Date, bool Estimated);

public class StudyQaApiException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

public sealed class StudyQaRateLimitedException(TimeSpan? retryAfter)
    : StudyQaApiException($"StudyQA rate limit reached{(retryAfter is { } r ? $"; retry after {Math.Ceiling(r.TotalMinutes)} min" : "")}.", HttpStatusCode.TooManyRequests)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// Thin client for https://studyqa.com/api/docs (free, no key needed at low volume).
public sealed class StudyQaClient(HttpClient http, Microsoft.Extensions.Options.IOptions<StudyQaOptions>? options = null)
{
    private int LeadDays => options?.Value.MinLeadDays ?? 30;

    /// One university card, or null when the id does not exist.
    public async Task<StudyQaUniversity?> GetUniversityAsync(int id, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"universities/{id}", ct);
        if (doc is null) return null;
        var d = doc.RootElement.GetProperty("data");
        return new StudyQaUniversity(
            d.GetProperty("id").GetInt32(), d.GetProperty("name").GetString() ?? "", d.GetProperty("url").GetString() ?? "",
            Str(d, "city"), d.TryGetProperty("country", out var c) ? Str(c, "code") : null);
    }

    /// The nearest application deadline at least MinLeadDays away across the university's programmes, or null if none publish one.
    /// One request: the API filters (deadline_from) and sorts by upcoming deadline for us.
    public async Task<StudyQaDeadline?> GetNextDeadlineAsync(int universityId, DateOnly today, CancellationToken ct)
    {
        var from = today.AddDays(LeadDays).ToString("yyyy-MM-dd");
        using var doc = await GetJsonAsync($"programs?uni={universityId}&sort=deadline_upcoming&deadline_from={from}&per_page=1", ct);
        if (doc is null) return null;
        var data = doc.RootElement.GetProperty("data");
        if (data.GetArrayLength() == 0) return null;
        if (!data[0].TryGetProperty("application_deadline", out var dl) || dl.ValueKind != JsonValueKind.Object) return null;
        if (!DateOnly.TryParse(Str(dl, "date"), out var date) || date < today.AddDays(LeadDays)) return null;   // never trust a date outside the window
        return new StudyQaDeadline(date, dl.TryGetProperty("estimated", out var e) && e.ValueKind == JsonValueKind.True);
    }

    private async Task<JsonDocument?> GetJsonAsync(string path, CancellationToken ct)
    {
        try
        {
            using var res = await http.GetAsync(path, ct);
            if (res.StatusCode == HttpStatusCode.NotFound) return null;
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
                throw new StudyQaRateLimitedException(res.Headers.RetryAfter?.Delta);
            if (!res.IsSuccessStatusCode)
                throw new StudyQaApiException($"StudyQA returned {(int)res.StatusCode} {res.ReasonPhrase}.", res.StatusCode);
            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new StudyQaApiException("StudyQA did not answer in time.");
        }
        catch (HttpRequestException e)
        {
            throw new StudyQaApiException($"Could not reach StudyQA: {e.Message}");
        }
        catch (JsonException)
        {
            throw new StudyQaApiException("StudyQA returned an unreadable response.");
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
