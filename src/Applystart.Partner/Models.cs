namespace Applystart.Partner;

/// What the web app sends. Deliberately a separate copy of the contract: the partner shares no code with the web app.
public sealed record SubmissionRequest(
    string? CaseRef, PartnerApplicant? Applicant, PartnerProgram? Program, List<PartnerFile>? Files);
public sealed record PartnerApplicant(string? Name, string? Email, string? StudentRef);
public sealed record PartnerProgram(string? Id, string? Name);
public sealed record PartnerFile(string? Filename, string? Sha256, long SizeBytes);

public sealed record Receipt(
    Guid ReceiptId, string Reference, string? IdempotencyKey, string? CaseRef, string? ApplicantName, string? Program,
    int FileCount, string Mode, string Outcome, bool Duplicate, DateTimeOffset ReceivedAt);

public static class Modes
{
    public const string Accept = "accept", Reject = "reject", Slow = "slow", Timeout = "timeout", Duplicate = "duplicate";
    public static readonly string[] All = [Accept, Reject, Slow, Timeout, Duplicate];
}

public sealed class PartnerOptions
{
    /// "slow": delay before answering, still inside the web app's timeout.
    public double SlowSeconds { get; set; } = 3;
    /// "timeout": the listener records the submission but answers this late (the web app gives up first).
    public double LateResponseSeconds { get; set; } = 30;
    public string LogFile { get; set; } = "partner-log.jsonl";
}
