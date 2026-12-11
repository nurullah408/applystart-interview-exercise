using Applystart.Web.Domain;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Programs;

namespace Applystart.Web.Tests.Import;

/// Runs the pure planner against the real synthetic export.
public class ImportPlannerTests
{
    private static ImportPlan PlanReal()
    {
        using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        var wb = XlsxLegacyReader.Read(fs);
        var files = Directory.GetFiles(TestPaths.FilesDir).Select(Path.GetFileName).ToList()!;
        return new ImportPlanner().Plan(wb, ProgramSeed.InMemoryAliasMap(), files!);
    }

    private static readonly ImportPlan Plan = PlanReal();

    [Fact]
    public void Counts_match_the_documented_numbers()
    {
        Assert.Equal(13, Plan.Applications.Count);
        Assert.Equal(12, Plan.Applicants.Count);
        Assert.Equal(2, Plan.Merged - Plan.Issues.Count(i => i.Kind == ImportIssueKind.Merged && i.Sheet != "Application Tracker"));
        Assert.Equal(1, Plan.Rejected);
        Assert.Equal(20, Plan.Notes.Count);
    }

    [Fact]
    public void Duplicates_are_merged_without_raising_false_conflicts()
    {
        var merged = Plan.Issues.Where(i => i.Kind == ImportIssueKind.Merged).Select(i => i.SubjectRef).Order().ToList();
        Assert.Equal(["A-1001", "A-1003"], merged);
        Assert.DoesNotContain(Plan.Issues, i => i.Kind == ImportIssueKind.Unresolved && i.SubjectRef is "A-1001" or "A-1003");
        Assert.All(Plan.Issues.Where(i => i.Kind == ImportIssueKind.Merged), i => Assert.Contains("same values", i.Reason));
    }

    [Fact]
    public void Maya_is_one_applicant_with_two_applications()
    {
        var maya = Assert.Single(Plan.Applicants, a => a.StudentRef == "S-001");
        Assert.Equal("maya.sen@example.test", maya.Email);
        Assert.Equal("Maya Sen", maya.FullName);
        Assert.Equal(2, Plan.Applications.Count(a => a.ApplicantKey == "S-001"));
    }

    [Fact]
    public void Rejected_unresolved_and_orphans_are_the_expected_records()
    {
        Assert.Equal("A-1012", Assert.Single(Plan.Issues, i => i.Kind == ImportIssueKind.Rejected).SubjectRef);

        var unresolvedApps = Plan.Issues.Where(i => i.Kind == ImportIssueKind.Unresolved).Select(i => i.SubjectRef).Distinct().Order();
        Assert.Equal(["A-1009", "A-1011"], unresolvedApps);

        var orphanNotes = Plan.Issues.Where(i => i.Kind == ImportIssueKind.OrphanNote).Select(i => i.SubjectRef).Order();
        Assert.Equal(["N-19", "N-22"], orphanNotes);
        Assert.Equal(4, Plan.Unresolved);
    }

    [Fact]
    public void Ambiguous_UW_is_left_without_a_program()
    {
        Assert.Null(Plan.Applications.Single(a => a.CaseRef == "A-1009").ProgramId);
        Assert.Contains("ambiguous", Plan.Issues.Single(i => i.SubjectRef == "A-1009" && i.Kind == ImportIssueKind.Unresolved).Reason);
    }

    [Fact]
    public void Invalid_date_is_dropped_and_flagged()
    {
        var a = Plan.Applications.Single(x => x.CaseRef == "A-1011");
        Assert.Null(a.TrackedSince);
        Assert.Contains("2027-02-30", Plan.Issues.Single(i => i.SubjectRef == "A-1011").Reason);
    }

    [Fact]
    public void Aliases_resolve_to_one_program_each()
    {
        var byCase = Plan.Applications.ToDictionary(a => a.CaseRef, a => a.ProgramId);
        Assert.Equal(byCase["A-1001"], byCase["A-1008"]);   // Arizona State University / ASU
        Assert.Equal(byCase["A-1002"], byCase["A-1006"]);   // UW Seattle / University of Washington - Seattle
        Assert.Equal(byCase["A-1004"], byCase["A-1010"]);   // Boston University / Boston Univ.
    }

    [Fact]
    public void Orphan_file_is_reported_for_the_rejected_application()
    {
        var o = Assert.Single(Plan.Issues, i => i.Kind == ImportIssueKind.OrphanFile);
        Assert.Equal("A-1012.pdf", o.SubjectRef);
    }

    [Fact]
    public void Missing_file_stays_listed_so_R4_and_R5_can_fire()
    {
        Assert.Equal(["A-1008.pdf"], Plan.Applications.Single(a => a.CaseRef == "A-1008").Files);
    }
}
