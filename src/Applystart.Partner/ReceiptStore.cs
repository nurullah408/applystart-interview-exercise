using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Applystart.Partner;

/// In-memory record of everything received, mirrored to an append-only JSON-lines file.
public sealed class ReceiptStore(IOptions<PartnerOptions> options)
{
    private readonly object _gate = new();
    private readonly List<Receipt> _receipts = [];
    private readonly Dictionary<string, string> _modeByCase = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// Records a receipt. The SAME idempotency key always gets the SAME reference, but each arrival is recorded
    /// again and flagged as a duplicate, so staff can see the partner received it more than once.
    public Receipt Record(SubmissionRequest req, string? idempotencyKey, string mode, string outcome, bool forceDuplicate = false)
    {
        lock (_gate)
        {
            var seenBefore = idempotencyKey is not null && _receipts.Any(r => r.IdempotencyKey == idempotencyKey);
            var reference = ReferenceFor(idempotencyKey, req.CaseRef);
            var receipt = new Receipt(Guid.NewGuid(), reference, idempotencyKey, req.CaseRef, req.Applicant?.Name,
                req.Program?.Name, req.Files?.Count ?? 0, mode, outcome, seenBefore || forceDuplicate, DateTimeOffset.UtcNow);
            _receipts.Add(receipt);
            Append(receipt);
            return receipt;
        }
    }

    public IReadOnlyList<Receipt> All() { lock (_gate) return _receipts.ToList(); }

    public void Clear() { lock (_gate) { _receipts.Clear(); _modeByCase.Clear(); } }

    public void SetDefaultMode(string caseRef, string? mode)
    {
        lock (_gate) { if (mode is null) _modeByCase.Remove(caseRef); else _modeByCase[caseRef] = mode; }
    }

    public string? DefaultModeFor(string? caseRef)
    {
        lock (_gate) return caseRef is not null && _modeByCase.TryGetValue(caseRef, out var m) ? m : null;
    }

    private static string ReferenceFor(string? key, string? caseRef)
    {
        var seed = key ?? $"{caseRef}:{Guid.NewGuid()}";
        return "PR-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seed)))[..8];
    }

    private void Append(Receipt r)
    {
        try { File.AppendAllText(options.Value.LogFile, JsonSerializer.Serialize(r, Json) + Environment.NewLine); }
        catch (IOException) { /* the log is a convenience; never fail a submission over it */ }
    }
}
