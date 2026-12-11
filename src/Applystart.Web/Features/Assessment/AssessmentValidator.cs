namespace Applystart.Web.Features.Assessment;

public sealed record ValidationOutcome(AssessmentResult Result, int DroppedFindings, int DroppedEvidence);

/// Pure. The model may only cite things that exist on THIS application. Anything else is removed, and a finding
/// that is left with no evidence is dropped entirely: an unsupported claim is worse than no claim.
public static class AssessmentValidator
{
    public const int MaxPerList = 8, MaxSummary = 400, MaxOverview = 500;

    public static ValidationOutcome Validate(AssessmentResult raw, AssessmentInput input)
    {
        var noteRefs = input.Notes.Select(n => n.Ref).ToHashSet(StringComparer.Ordinal);
        var fieldNames = input.Fields.Keys.ToHashSet(StringComparer.Ordinal);
        int droppedFindings = 0, droppedEvidence = 0;

        List<Finding> Clean(List<Finding>? list)
        {
            var kept = new List<Finding>();
            foreach (var f in list ?? [])
            {
                var evidence = new List<EvidenceRef>();
                foreach (var e in f.Evidence ?? [])
                {
                    var ok = e.Type == AssessmentInput.NoteType ? noteRefs.Contains(e.Ref ?? "")
                           : e.Type == AssessmentInput.FieldType ? fieldNames.Contains(e.Ref ?? "")
                           : false;
                    if (ok && !evidence.Contains(e)) evidence.Add(e); else droppedEvidence++;
                }
                if (string.IsNullOrWhiteSpace(f.Summary) || evidence.Count == 0 || kept.Count >= MaxPerList)
                {
                    droppedFindings++;
                    continue;
                }
                kept.Add(new Finding(Trim(f.Summary, MaxSummary), evidence));
            }
            return kept;
        }

        var cleaned = new AssessmentResult(Trim(raw.Overview ?? "", MaxOverview), Clean(raw.FollowUps), Clean(raw.Conflicts), Clean(raw.Unclear));
        return new ValidationOutcome(cleaned, droppedFindings, droppedEvidence);
    }

    private static string Trim(string s, int max)
    {
        s = s.Trim();
        return s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
    }
}
