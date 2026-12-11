using System.Net;
using System.Text.Json;

namespace Applystart.Web.Features.Submissions;

public sealed class PartnerOptions
{
    public string BaseUrl { get; set; } = "http://localhost:5159";
    public int TimeoutSeconds { get; set; } = 5;
}

public sealed record PartnerPayload(
    string CaseRef, PartnerApplicantDto Applicant, PartnerProgramDto Program, IReadOnlyList<PartnerFileDto> Files);
public sealed record PartnerApplicantDto(string? Name, string? Email, string StudentRef);
public sealed record PartnerProgramDto(string Id, string Name);
public sealed record PartnerFileDto(string Filename, string? Sha256, long SizeBytes);

public enum PartnerResultKind { Accepted, Rejected, TimedOut, Unreachable, UnexpectedError }

public sealed record PartnerResult(PartnerResultKind Kind, int? HttpStatus, string? Reference, string? Detail);

/// Talks to the simulated institution. It never throws for expected failures; it classifies them.
/// There is deliberately NO automatic retry: a timeout does not mean "not delivered", so a blind retry could
/// duplicate a submission. Staff retry explicitly, and the same idempotency key is reused.
public sealed class PartnerClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<PartnerResult> SendAsync(PartnerPayload payload, Guid idempotencyKey, string? mode, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "submissions")
        {
            Content = JsonContent.Create(payload, options: Json),
        };
        req.Headers.Add("Idempotency-Key", idempotencyKey.ToString());
        if (!string.IsNullOrWhiteSpace(mode)) req.Headers.Add("X-Partner-Mode", mode);

        try
        {
            using var res = await http.SendAsync(req, ct);
            var body = await ReadAsync(res, ct);
            return res.StatusCode switch
            {
                HttpStatusCode.OK => new(PartnerResultKind.Accepted, 200, body.Reference, null),
                HttpStatusCode.UnprocessableEntity => new(PartnerResultKind.Rejected, 422, body.Reference, body.Reason ?? "Rejected by the partner."),
                _ => new(PartnerResultKind.UnexpectedError, (int)res.StatusCode, null,
                    $"Unexpected partner response {(int)res.StatusCode} {res.ReasonPhrase}."),
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient.Timeout elapsed. The partner may still have recorded it.
            return new(PartnerResultKind.TimedOut, null, null,
                $"No answer within {http.Timeout.TotalSeconds:0} seconds. The partner may still have received it.");
        }
        catch (OperationCanceledException)
        {
            return new(PartnerResultKind.TimedOut, null, null, "Cancelled before the partner answered. It may or may not have arrived.");
        }
        catch (HttpRequestException e)
        {
            return new(PartnerResultKind.Unreachable, null, null, $"Could not reach the partner: {e.Message}");
        }
    }

    private sealed record Body(string? Status, string? Reference, string? Reason);

    private static async Task<Body> ReadAsync(HttpResponseMessage res, CancellationToken ct)
    {
        try { return await res.Content.ReadFromJsonAsync<Body>(Json, ct) ?? new(null, null, null); }
        catch (JsonException) { return new(null, null, null); }
        catch (NotSupportedException) { return new(null, null, null); }
    }
}
