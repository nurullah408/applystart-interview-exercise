using System.Security.Cryptography;
using Applystart.Web.Domain;
using Applystart.Web.Features.Programs;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Import;

public sealed class ImportOptions
{
    public string BundledWorkbook { get; set; } = "../../data/legacy/Applystart_Synthetic_Legacy_Export.xlsx";
    public string FilesDir { get; set; } = "../../data/legacy/files";
    public string StorageRoot { get; set; } = "../../storage";
}

public sealed record ImportReport(
    Guid RunId, string SourceFilename, string SourceSha256,
    int Imported, int Updated, int Unchanged, int Merged, int Rejected, int Unresolved,
    IReadOnlyList<ImportIssueDto> Issues, IReadOnlyList<ImportedApplicationDto> Applications);

public sealed record ImportIssueDto(string Sheet, int Row, string? SubjectRef, string Kind, string Reason);
public sealed record RuleDto(string Id, string Message);
public sealed record ImportedApplicationDto(
    Guid Id, string CaseRef, string? ApplicantName, string? Program, string Change,
    bool IsReady, IReadOnlyList<RuleDto> Blockers, IReadOnlyList<RuleDto> Warnings);

/// Applies an ImportPlan to the database in ONE transaction, then checks readiness automatically.
/// Repeatable: everything is keyed on case ref / note ref / student ref, and unchanged records are left untouched.
public sealed class ImportService(
    AppDbContext db, ImportPlanner planner, ReadinessService readiness, TimeProvider clock)
{
    public async Task<ImportReport> RunAsync(Stream workbook, string sourceFilename, string filesDir, string storageRoot,
        CancellationToken ct = default)
    {
        // Buffer + hash: the source is only ever read. Hash is recorded so "source unchanged" is checkable.
        using var buffer = new MemoryStream();
        await workbook.CopyToAsync(buffer, ct);
        var sha = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
        buffer.Position = 0;
        var legacy = XlsxLegacyReader.Read(buffer);

        var diskFiles = Directory.Exists(filesDir)
            ? Directory.GetFiles(filesDir).ToDictionary(p => Path.GetFileName(p)!, p => p, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await ProgramSeed.EnsureAsync(db, ct);
        var aliases = await ProgramSeed.AliasMapAsync(db, ct);
        var plan = planner.Plan(legacy, aliases, diskFiles.Keys.ToList());

        var run = new ImportRun { SourceFilename = sourceFilename, SourceSha256 = sha, StartedAt = clock.GetUtcNow() };
        db.ImportRuns.Add(run);
        foreach (var i in plan.Issues)
            run.Issues.Add(new ImportIssue { Sheet = i.Sheet, SourceRow = i.Row, SubjectRef = i.SubjectRef, Kind = i.Kind, Reason = i.Reason });

        var applicantByKey = await UpsertApplicantsAsync(plan, ct);
        var changes = await UpsertApplicationsAsync(plan, applicantByKey, diskFiles, storageRoot, ct);

        run.Imported = changes.Values.Count(c => c.Change == "Created");
        run.Updated = changes.Values.Count(c => c.Change == "Updated");
        run.Unchanged = changes.Values.Count(c => c.Change == "Unchanged");
        run.Merged = plan.Merged;
        run.Rejected = plan.Rejected;
        run.Unresolved = plan.Unresolved;
        run.FinishedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);               // run + issues must exist before readiness reads them (R6)

        // Automatic readiness check for everything the import touched. No separate step for staff.
        var outcomes = await readiness.RecomputeAsync(changes.Values.Select(c => c.App.Id).ToList(), ct);
        await tx.CommitAsync(ct);

        var programNames = await db.Programs.ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var apps = changes.Values.OrderBy(c => c.App.LegacyCaseRef, StringComparer.Ordinal).Select(c =>
        {
            var o = outcomes[c.App.Id];
            return new ImportedApplicationDto(c.App.Id, c.App.LegacyCaseRef, c.App.Applicant.FullName,
                c.App.ProgramId is { } pid ? programNames[pid] : null, c.Change, o.IsReady,
                o.Failures.Where(f => f.Severity == RuleSeverity.Blocking).Select(f => new RuleDto(f.Id, f.Message!)).ToList(),
                o.Failures.Where(f => f.Severity == RuleSeverity.Warning).Select(f => new RuleDto(f.Id, f.Message!)).ToList());
        }).ToList();

        return new ImportReport(run.Id, sourceFilename, sha, run.Imported, run.Updated, run.Unchanged,
            run.Merged, run.Rejected, run.Unresolved,
            plan.Issues.Select(i => new ImportIssueDto(i.Sheet, i.Row, i.SubjectRef, i.Kind.ToString(), i.Reason)).ToList(), apps);
    }

    private async Task<Dictionary<string, Applicant>> UpsertApplicantsAsync(ImportPlan plan, CancellationToken ct)
    {
        var refs = plan.Applicants.Select(a => a.StudentRef).Where(r => r is not null).ToList();
        var emails = plan.Applicants.Select(a => a.Email).Where(e => e is not null).ToList();
        var existing = await db.Applicants.Where(a => refs.Contains(a.StudentRef) || (a.Email != null && emails.Contains(a.Email))).ToListAsync(ct);

        var result = new Dictionary<string, Applicant>();
        foreach (var p in plan.Applicants)
        {
            var a = existing.FirstOrDefault(x => x.StudentRef == p.StudentRef)
                    ?? (p.StudentRef is null ? existing.FirstOrDefault(x => x.Email == p.Email) : null);
            if (a is null)
            {
                a = new Applicant { StudentRef = p.StudentRef ?? $"email:{p.Email}" };
                db.Applicants.Add(a);
                existing.Add(a);
            }
            // Only overwrite with real values; never blank out something staff already filled in.
            if (p.FullName is not null) a.FullName = p.FullName;
            if (p.HomeMarket is not null) a.HomeMarket = p.HomeMarket;
            if (p.Email is not null && !existing.Any(x => x != a && x.Email == p.Email)) a.Email = p.Email;
            result[p.Key] = a;
        }
        return result;
    }

    private sealed record AppChange(StudentApplication App, string Change);

    private async Task<Dictionary<string, AppChange>> UpsertApplicationsAsync(
        ImportPlan plan, Dictionary<string, Applicant> applicants, Dictionary<string, string> diskFiles,
        string storageRoot, CancellationToken ct)
    {
        var caseRefs = plan.Applications.Select(a => a.CaseRef).ToList();
        var existing = await db.StudentApplications
            .Include(a => a.Files).Include(a => a.Notes).Include(a => a.Applicant)
            .Where(a => caseRefs.Contains(a.LegacyCaseRef)).ToDictionaryAsync(a => a.LegacyCaseRef, ct);

        var notesByCase = plan.Notes.ToLookup(n => n.CaseRef);
        var otherNoteOwners = await db.ApplicationNotes.Select(n => new { n.LegacyNoteRef, n.ApplicationId }).ToListAsync(ct);

        var changes = new Dictionary<string, AppChange>();
        foreach (var p in plan.Applications)
        {
            var isNew = !existing.TryGetValue(p.CaseRef, out var app);
            var changed = false;
            if (isNew)
            {
                app = new StudentApplication { LegacyCaseRef = p.CaseRef, ApplicantId = applicants[p.ApplicantKey].Id };
                app.Applicant = applicants[p.ApplicantKey];
                db.StudentApplications.Add(app);
            }
            else if (app!.ApplicantId != applicants[p.ApplicantKey].Id)
            {
                app.Applicant = applicants[p.ApplicantKey];
                changed = true;
            }

            changed |= Set(app!.ProgramId, p.ProgramId, v => app.ProgramId = v);
            changed |= Set(app.TrackedSince, p.TrackedSince, v => app.TrackedSince = v);
            changed |= Set(app.LegacyTargetDeadline, p.TargetDeadline, v => app.LegacyTargetDeadline = v);
            changed |= Set(app.LegacyProgress, p.Progress, v => app.LegacyProgress = v);
            changed |= Set(app.LeadSource, p.LeadSource, v => app.LeadSource = v);

            foreach (var name in p.Files)
                changed |= SyncFile(app, name, diskFiles, storageRoot);

            foreach (var n in notesByCase[p.CaseRef])
                changed |= SyncNote(app, n);

            if (isNew) changes[p.CaseRef] = new AppChange(app, "Created");
            else if (changed || db.Entry(app).State == EntityState.Modified)
            {
                app.UpdatedAt = clock.GetUtcNow();
                changes[p.CaseRef] = new AppChange(app, "Updated");
            }
            else changes[p.CaseRef] = new AppChange(app, "Unchanged");
        }
        return changes;
    }

    private bool SyncFile(StudentApplication app, string name, Dictionary<string, string> diskFiles, string storageRoot)
    {
        var row = app.Files.FirstOrDefault(f => string.Equals(f.OriginalFilename, name, StringComparison.OrdinalIgnoreCase));
        var present = diskFiles.TryGetValue(name, out var source);
        if (row is null)
        {
            row = new ApplicationFile { ApplicationId = app.Id, OriginalFilename = name };
            app.Files.Add(row);
            if (present) Store(row, source!, app.LegacyCaseRef, storageRoot);
            return true;
        }
        if (!present) return Set(row.IsPresent, false, v => row.IsPresent = v);

        var sha = HashFile(source!);
        if (row.IsPresent && row.Sha256 == sha) return false;       // same content: do not re-copy, do not touch
        Store(row, source!, app.LegacyCaseRef, storageRoot);
        return true;
    }

    private static void Store(ApplicationFile row, string source, string caseRef, string storageRoot)
    {
        var dir = Path.Combine(storageRoot, caseRef);               // deterministic: re-import never makes duplicates
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, Path.GetFileName(source));
        File.Copy(source, dest, overwrite: true);                   // copy: the legacy folder is never modified
        row.StoredPath = Path.Combine(caseRef, Path.GetFileName(source));
        row.SizeBytes = new FileInfo(dest).Length;
        row.Sha256 = HashFile(dest);
        row.IsPresent = true;
    }

    private static string HashFile(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    private bool SyncNote(StudentApplication app, PlannedNote n)
    {
        var row = app.Notes.FirstOrDefault(x => x.LegacyNoteRef == n.NoteRef)
                  ?? db.ApplicationNotes.Local.FirstOrDefault(x => x.LegacyNoteRef == n.NoteRef);
        if (row is null)
        {
            row = db.ApplicationNotes.FirstOrDefault(x => x.LegacyNoteRef == n.NoteRef);
        }
        if (row is null)
        {
            app.Notes.Add(new ApplicationNote { ApplicationId = app.Id, LegacyNoteRef = n.NoteRef, LoggedAt = n.LoggedAt,
                StaffInitials = n.Initials, Body = n.Text });
            return true;
        }
        var changed = Set(row.LoggedAt, n.LoggedAt, v => row.LoggedAt = v);
        changed |= Set(row.StaffInitials, n.Initials, v => row.StaffInitials = v);
        changed |= Set(row.Body, n.Text, v => row.Body = v);
        return changed;
    }

    private static bool Set<T>(T current, T value, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return false;
        assign(value);
        return true;
    }
}
