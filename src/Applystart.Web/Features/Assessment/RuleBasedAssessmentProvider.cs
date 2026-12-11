using System.Text.RegularExpressions;

namespace Applystart.Web.Features.Assessment;

/// Deterministic, offline summary used when Claude is unavailable. Deliberately simple and labelled as such in the UI.
/// It flags notes that LOOK open and obvious record gaps. It CANNOT work out that a later note closed an earlier item,
/// so it says so instead of pretending to.
public sealed partial class RuleBasedAssessmentProvider : IAssessmentProvider
{
    public const string Source = "Rules";

    private static readonly string[] OpenPhrases =
    [
        "hold for", "waiting", "wait for", "has not arrived", "not arrived", "hasn't been booked", "not been booked",
        "needs checking", "needs confirmation", "still need", "ask the student", "nobody has confirmed",
        "no replacement has arrived", "still needs to be confirmed", "follow-up was requested", "can't find",
        "confirm the best", "please don't", "missing", "unsigned", "not in the export",
    ];

    private static readonly string[] ClosurePhrases =
    [
        "no further", "no follow-up", "no open items", "close the", "all pages are present", "should use the existing",
    ];

    /// (positive, negative) wordings that contradict each other when two people write them at the same moment.
    private static readonly (string Positive, string Negative)[] Opposites =
    [
        ("signed", "unsigned"), ("received", "not received"), ("present", "missing"), ("confirmed", "not confirmed"),
    ];

    public Task<ProviderResult> AssessAsync(AssessmentInput input, CancellationToken ct)
    {
        var followUps = new List<Finding>();
        var conflicts = new List<Finding>();
        var unclear = new List<Finding>();
        string Field(string name) => input.Fields[name];

        // Record gaps: facts we already know from the record.
        if (Field("applicant.email") == AssessmentInputBuilder.Missing)
            followUps.Add(F("No contact email is recorded for the student.", Fld("applicant.email")));
        if (Field("applicant.name") == AssessmentInputBuilder.Missing)
            followUps.Add(F("The student's name is missing.", Fld("applicant.name")));
        if (Field("program") == "(not resolved)")
            unclear.Add(F("The program could not be matched to a single program.", Fld("program")));
        if (Field("files").Contains("NOT in the export folder") || Field("files") == "(no files listed)")
            followUps.Add(F("A document is missing: " + Field("files") + ".", Fld("files")));
        if (Field("hold") != "none")
            followUps.Add(F("Staff placed this application " + Field("hold") + ".", Fld("hold")));
        if (Field("import_issues") != "none")
            unclear.Add(F("The import flagged this record: " + Field("import_issues") + ".", Fld("import_issues")));

        // Notes that look open.
        foreach (var n in input.Notes)
        {
            var t = n.Text.ToLowerInvariant();
            if (OpenPhrases.Any(t.Contains))
                followUps.Add(F($"Note {n.Ref} reads as an open item: \"{Shorten(n.Text)}\"", Note(n.Ref)));
        }

        // Later notes that may close earlier ones: say so, because this provider cannot tell which.
        var closers = input.Notes.Where(n => ClosurePhrases.Any(n.Text.ToLowerInvariant().Contains)).ToList();
        if (closers.Count > 0 && followUps.Any(f => f.Evidence.Any(e => e.Type == AssessmentInput.NoteType)))
            unclear.Add(F("Some notes read as closing earlier requests, but this summary cannot tell which item each one closes. "
                + "Read the note history before acting.", closers.Select(c => Note(c.Ref)).ToArray()));

        // Contradictions: opposite wording by different people at exactly the same moment.
        foreach (var group in input.Notes.Where(n => n.LoggedAt is not null).GroupBy(n => n.LoggedAt))
        {
            var pair = group.ToList();
            for (var i = 0; i < pair.Count; i++)
                for (var j = i + 1; j < pair.Count; j++)
                    if (pair[i].Initials != pair[j].Initials && Contradict(pair[i].Text, pair[j].Text))
                        conflicts.Add(F($"Notes {pair[i].Ref} and {pair[j].Ref} were written at the same time by different people and disagree. "
                            + "Their order is unknown, so it is unclear which is current.", Note(pair[i].Ref), Note(pair[j].Ref)));
        }

        var count = followUps.Count + conflicts.Count + unclear.Count;
        var overview = count == 0
            ? "No open items or conflicts were detected by the rule-based summary. Read the notes before sending."
            : $"Rule-based summary: {followUps.Count} possible follow-up(s), {conflicts.Count} conflict(s), {unclear.Count} unclear item(s).";

        var result = new AssessmentResult(overview, followUps, conflicts, unclear);
        return Task.FromResult(new ProviderResult(result, Source, null, null, null));
    }

    private static bool Contradict(string a, string b)
    {
        a = a.ToLowerInvariant(); b = b.ToLowerInvariant();
        foreach (var (pos, neg) in Opposites)
        {
            bool Has(string text, string word) => WordRegex(word).IsMatch(text);
            if ((Has(a, pos) && !Has(a, neg) && Has(b, neg)) || (Has(b, pos) && !Has(b, neg) && Has(a, neg))) return true;
        }
        return false;
    }

    private static Regex WordRegex(string w) => new($@"\b{Regex.Escape(w)}\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static Finding F(string summary, params EvidenceRef[] evidence) => new(summary, evidence.ToList());
    private static EvidenceRef Fld(string name) => new(AssessmentInput.FieldType, name);
    private static EvidenceRef Note(string r) => new(AssessmentInput.NoteType, r);
    private static string Shorten(string s) => s.Length <= 140 ? s : s[..139].TrimEnd() + "…";
}
