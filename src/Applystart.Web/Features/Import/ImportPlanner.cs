using Applystart.Web.Domain;

namespace Applystart.Web.Features.Import;

/// Pure: turns raw legacy rows into a plan. No database, no file system, no clock.
/// Every decision is explicit: ambiguous or invalid values become issues, never guesses.
public sealed class ImportPlanner
{
    private const string Tracker = XlsxLegacyReader.TrackerSheet;
    private const string Notes = XlsxLegacyReader.NotesSheet;

    public ImportPlan Plan(
        LegacyWorkbook wb,
        IReadOnlyDictionary<string, IReadOnlyList<ProgramRef>> programsByAlias,
        IReadOnlyCollection<string> availableFiles)
    {
        var plan = new ImportPlan();
        var rejectedCases = new HashSet<string>();
        var applicants = new Dictionary<string, PlannedApplicant>();
        var seenApplicantProgram = new Dictionary<(string, Guid), string>();
        var referencedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in wb.Applications.GroupBy(r => Normalizers.CaseRef(r.CaseRef), StringComparer.Ordinal))
        {
            var rows = group.ToList();
            if (group.Key is null)
            {
                foreach (var r in rows)
                    plan.Issues.Add(new(Tracker, r.Row, null, ImportIssueKind.Rejected, "Row has no case reference.", RowSource(r)));
                continue;
            }
            var caseRef = group.Key;
            var first = rows[0];

            // Identity: needs a student ref or an email. Otherwise we cannot tell who this is, so we do not import it.
            var studentRef = rows.Select(r => Normalizers.StudentRef(r.StudentRef)).FirstOrDefault(x => x is not null);
            var email = rows.Select(r => Normalizers.Email(r.Email)).FirstOrDefault(x => x is not null);
            if (studentRef is null && email is null)
            {
                rejectedCases.Add(caseRef);
                plan.Issues.Add(new(Tracker, first.Row, caseRef, ImportIssueKind.Rejected,
                    "No student identity (no student ref, name or email). Confirm who this belongs to before importing.", RowSource(first)));
                continue;
            }

            var issues = new List<PlannedIssue>();
            void Unresolved(string reason) => issues.Add(new(Tracker, first.Row, caseRef, ImportIssueKind.Unresolved, reason, RowSource(first)));

            // Applicant: first non-empty value wins; a real disagreement is flagged on this case.
            var key = studentRef ?? $"email:{email}";
            var name = rows.Select(r => Normalizers.Clean(r.StudentName)).FirstOrDefault(x => x is not null);
            var market = rows.Select(r => Normalizers.Clean(r.HomeMarket)).FirstOrDefault(x => x is not null);
            var candidate = new PlannedApplicant(key, studentRef, name, email, market);
            if (applicants.TryGetValue(key, out var known))
            {
                if (Differs(known.FullName, candidate.FullName, Normalizers.Key))
                    Unresolved($"Student {studentRef} appears with different names: '{known.FullName}' and '{candidate.FullName}'.");
                if (Differs(known.Email, candidate.Email, Normalizers.Email))
                    Unresolved($"Student {studentRef} appears with different emails: '{known.Email}' and '{candidate.Email}'.");
                applicants[key] = known with
                {
                    FullName = known.FullName ?? candidate.FullName,
                    Email = known.Email ?? candidate.Email,
                    HomeMarket = known.HomeMarket ?? candidate.HomeMarket,
                };
            }
            else applicants[key] = candidate;

            // Program: exactly one match, otherwise unresolved (never guess between "UW" campuses).
            var programText = rows.Select(r => Normalizers.Clean(r.ProgramText)).FirstOrDefault(x => x is not null);
            Guid? programId = null;
            if (programText is null) Unresolved("No school or program given.");
            else
            {
                var matches = programsByAlias.GetValueOrDefault(Normalizers.ProgramKey(programText)!) ?? [];
                if (matches.Count == 1) programId = matches[0].Id;
                else if (matches.Count == 0) Unresolved($"Program '{programText}' is not in the program list.");
                else Unresolved($"Program '{programText}' is ambiguous: could be {string.Join(" or ", matches.Select(m => m.Name))}.");
            }

            // Dates: an invalid or ambiguous date is kept out and flagged.
            DateOnly? tracked = null, target = null;
            foreach (var (label, raws, set) in new (string, IEnumerable<object?>, Action<DateOnly?>)[]
            {
                ("Tracked Since", rows.Select(r => r.TrackedSince), v => tracked = v),
                ("Target Deadline", rows.Select(r => r.TargetDeadline), v => target = v),
            })
            {
                var parsed = raws.Select(Normalizers.ParseDate).ToList();
                var ok = parsed.FirstOrDefault(p => p.Date is not null);
                if (ok.Date is not null) set(ok.Date);
                else if (parsed.FirstOrDefault(p => p.Failed) is { Failed: true } bad)
                    Unresolved($"{label}: {bad.Error}.");
            }

            // Files: union of listed names across duplicate rows, in order.
            var files = rows.SelectMany(r => Normalizers.SplitFilenames(r.Documents))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var f in files) referencedFiles.Add(f);

            var progress = rows.Select(r => Normalizers.Clean(r.Progress)).FirstOrDefault(x => x is not null);
            var lead = rows.Select(r => Normalizers.Clean(r.LeadSource)).FirstOrDefault(x => x is not null);

            // Later rows for the same case: identical after normalisation = merged; real differences = flagged.
            foreach (var dup in rows.Skip(1))
            {
                var diffs = new List<string>();
                if (Differs(Normalizers.StudentRef(dup.StudentRef), studentRef, x => x)) diffs.Add("student ref");
                if (Differs(dup.StudentName, name, Normalizers.Key)) diffs.Add("name");
                if (Differs(dup.Email, email, Normalizers.Email)) diffs.Add("email");
                if (Differs(dup.ProgramText, programText, Normalizers.ProgramKey) && Resolve(dup.ProgramText) != programId) diffs.Add("program");
                if (Differs(dup.Progress, progress, Normalizers.Key)) diffs.Add("progress");
                if (Differs(dup.LeadSource, lead, Normalizers.Key)) diffs.Add("lead source");
                if (!SameDate(dup.TrackedSince, tracked)) diffs.Add("tracked since");
                if (!SameDate(dup.TargetDeadline, target)) diffs.Add("target deadline");
                var dupFiles = Normalizers.SplitFilenames(dup.Documents).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!dupFiles.SetEquals(files)) diffs.Add("documents");

                plan.Issues.Add(new(Tracker, dup.Row, caseRef, ImportIssueKind.Merged,
                    diffs.Count == 0
                        ? $"Row {dup.Row} repeats {caseRef} (row {first.Row}) with the same values after cleanup. Merged."
                        : $"Row {dup.Row} repeats {caseRef} (row {first.Row}) but differs in: {string.Join(", ", diffs)}. Merged, keeping the first row's values.",
                    RowSource(dup)));
                if (diffs.Count > 0) Unresolved($"Duplicate rows disagree on: {string.Join(", ", diffs)}.");
            }

            // One application per applicant per program.
            if (programId is { } pid)
            {
                if (seenApplicantProgram.TryGetValue((key, pid), out var other))
                {
                    rejectedCases.Add(caseRef);
                    plan.Issues.Add(new(Tracker, first.Row, caseRef, ImportIssueKind.Rejected,
                        $"The same student already has {other} for this program. An applicant can apply once per program.", RowSource(first)));
                    continue;
                }
                seenApplicantProgram[(key, pid)] = caseRef;
            }

            plan.Issues.AddRange(issues);
            plan.Applications.Add(new(caseRef, key, programId, tracked, target, progress, lead, files));
        }
        plan.Applicants.AddRange(applicants.Values);

        // Files in the folder that no imported application points to.
        var haveApps = plan.Applications.SelectMany(a => a.Files).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in availableFiles.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Where(f => !haveApps.Contains(f)))
            plan.Issues.Add(new("files", 0, f, ImportIssueKind.OrphanFile,
                "File is not linked to any imported application (its tracker row may have been rejected).",
                new IssueSource(ClaimedCaseRef: wb.Applications
                    .Where(r => Normalizers.SplitFilenames(r.Documents).Contains(f, StringComparer.OrdinalIgnoreCase))
                    .Select(r => Normalizers.CaseRef(r.CaseRef)).FirstOrDefault(c => c is not null))));

        PlanNotes(wb, plan, rejectedCases);
        return plan;

        Guid? Resolve(string? text) =>
            programsByAlias.GetValueOrDefault(Normalizers.ProgramKey(text) ?? "") is { Count: 1 } m ? m[0].Id : null;
    }

    // ---- what the spreadsheet said, as written ----
    private static IssueSource RowSource(LegacyApplicationRow r) => new(
        CaseRef: Raw(r.CaseRef), StudentRef: Raw(r.StudentRef), Name: Raw(r.StudentName), Email: Raw(r.Email),
        ProgramText: Raw(r.ProgramText), Documents: Raw(r.Documents));

    private static IssueSource NoteSource(LegacyNoteRow n) => new(
        NoteText: Raw(n.Text), Initials: Raw(n.Initials), LoggedAt: Raw(n.LoggedAt), ClaimedCaseRef: Raw(n.CaseRef));

    /// Cell value as text, without reinterpretation: an invalid date such as 2027-02-30 stays exactly as typed.
    private static string? Raw(object? v) => v switch
    {
        null => null,
        string s => string.IsNullOrWhiteSpace(s) ? null : s.Trim(),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    private static void PlanNotes(LegacyWorkbook wb, ImportPlan plan, HashSet<string> rejectedCases)
    {
        var imported = plan.Applications.Select(a => a.CaseRef).ToHashSet();
        var seen = new Dictionary<string, PlannedNote>();
        foreach (var n in wb.Notes)
        {
            var noteRef = Normalizers.CaseRef(n.NoteRef);
            var caseRef = Normalizers.CaseRef(n.CaseRef);
            var text = Normalizers.Clean(n.Text);
            if (noteRef is null || text is null)
            {
                plan.Issues.Add(new(Notes, n.Row, noteRef, ImportIssueKind.Rejected, "Note has no reference or no text.", NoteSource(n)));
                continue;
            }
            if (caseRef is null || !imported.Contains(caseRef))
            {
                var why = caseRef is null ? "no case reference"
                    : rejectedCases.Contains(caseRef) ? $"its application {caseRef} was not imported"
                    : $"{caseRef} does not exist in the tracker";
                plan.Issues.Add(new(Notes, n.Row, noteRef, ImportIssueKind.OrphanNote, $"Note not attached: {why}.", NoteSource(n)));
                continue;
            }

            var date = Normalizers.ParseDate(n.LoggedAt);
            if (date.Failed)
                plan.Issues.Add(new(Notes, n.Row, noteRef, ImportIssueKind.Unresolved, $"Logged At: {date.Error}.", NoteSource(n)));

            var planned = new PlannedNote(noteRef, caseRef, date.Utc, Normalizers.Clean(n.Initials), n.Text!.Trim());
            if (seen.TryGetValue(noteRef, out var prior))
            {
                var same = prior.CaseRef == planned.CaseRef && prior.Text == planned.Text;
                plan.Issues.Add(new(Notes, n.Row, noteRef, same ? ImportIssueKind.Merged : ImportIssueKind.Rejected,
                    same ? $"Note {noteRef} is listed twice with the same content. Merged."
                         : $"Note {noteRef} is listed twice with different content. Kept the first.", NoteSource(n)));
                continue;
            }
            seen[noteRef] = planned;
            plan.Notes.Add(planned);
        }
    }

    private static bool Differs(string? a, string? b, Func<string?, string?> key) =>
        key(a) is { } x && key(b) is { } y && x != y;

    private static bool SameDate(object? raw, DateOnly? planned)
    {
        var p = Normalizers.ParseDate(raw);
        return p.IsEmpty || p.Failed || p.Date == planned;
    }
}
