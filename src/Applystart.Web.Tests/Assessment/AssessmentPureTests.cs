using Applystart.Web.Domain;
using Applystart.Web.Features.Assessment;

namespace Applystart.Web.Tests.Assessment;

public class AssessmentPureTests
{
    private static StudentApplication App(params ApplicationNote[] notes)
    {
        var app = new StudentApplication
        {
            LegacyCaseRef = "A-1",
            Applicant = new Applicant { StudentRef = "S-001", FullName = "Maya Sen", Email = "maya@example.test" },
            Program = new Domain.Program { ExternalId = "x", Name = "Arizona State University" },
            LegacyProgress = "Docs in",
        };
        app.Files.Add(new ApplicationFile { OriginalFilename = "b.pdf", IsPresent = false });
        app.Files.Add(new ApplicationFile { OriginalFilename = "a.pdf", IsPresent = true });
        app.Notes.AddRange(notes);
        return app;
    }

    private static ApplicationNote Note(string r, string? at, string text, string by = "JT") =>
        new() { LegacyNoteRef = r, Body = text, StaffInitials = by,
            LoggedAt = at is null ? null : DateTimeOffset.Parse(at + "Z", System.Globalization.CultureInfo.InvariantCulture) };

    [Fact]
    public void Notes_are_chronological_with_a_stable_tiebreak_and_undated_notes_last()
    {
        var input = AssessmentInputBuilder.Build(
            App(Note("N-03", "2027-01-11T09:20:00", "c"), Note("N-05", "2027-01-12T10:30:00", "e"),
                Note("N-04", "2027-01-12T10:30:00", "d"), Note("N-09", null, "undated"), Note("N-01", "2027-01-09T00:00:00", "a")), []);
        Assert.Equal(["N-01", "N-03", "N-04", "N-05", "N-09"], input.Notes.Select(n => n.Ref));
    }

    [Fact]
    public void Fields_describe_the_record_and_flag_missing_data()
    {
        var app = App();
        app.Applicant.Email = null;
        var f = AssessmentInputBuilder.Build(app, ["Tracked Since: '2027-02-30' is not a valid date"]).Fields;
        Assert.Equal("(missing)", f["applicant.email"]);
        Assert.Equal("a.pdf (present); b.pdf (listed but NOT in the export folder)", f["files"]);
        Assert.Equal("none", f["hold"]);
        Assert.Contains("2027-02-30", f["import_issues"]);
        Assert.All(AssessmentInput.FieldNames, name => Assert.True(f.ContainsKey(name), name));
    }

    [Fact]
    public void A_hold_is_visible_to_the_assessment()
    {
        var app = App();
        app.OnHold = true;
        app.HoldReason = "Student deciding whether to defer";
        Assert.Equal("on hold: Student deciding whether to defer", AssessmentInputBuilder.Build(app, []).Fields["hold"]);
    }

    private static AssessmentInput SampleInput() => AssessmentInputBuilder.Build(App(Note("N-01", "2027-01-09T00:00:00", "x")), []);

    [Fact]
    public void Validator_drops_unsupported_claims_and_counts_them()
    {
        var raw = new AssessmentResult("ok",
            [new("Real note", [new("note", "N-01")]),
             new("Cites a note that is not on this application", [new("note", "N-99")]),
             new("No evidence at all", []),
             new("Mixed: one good, one invented", [new("field", "files"), new("field", "bank_balance")]),
             new Finding("  ", [new("note", "N-01")])],
            [], [new("Unknown type", [new("email", "N-01")])]);

        var v = AssessmentValidator.Validate(raw, SampleInput());

        Assert.Equal(["Real note", "Mixed: one good, one invented"], v.Result.FollowUps.Select(f => f.Summary));
        Assert.Equal([new EvidenceRef("field", "files")], v.Result.FollowUps[1].Evidence);   // the invented field was removed
        Assert.Empty(v.Result.Unclear);
        Assert.Equal(4, v.DroppedFindings);
        Assert.Equal(3, v.DroppedEvidence);   // N-99, bank_balance, and the unknown evidence type
    }

    [Fact]
    public void Validator_caps_list_length_and_text_length()
    {
        var many = Enumerable.Range(0, 20).Select(i => new Finding(new string('x', 900), [new("note", "N-01")])).ToList();
        var v = AssessmentValidator.Validate(new AssessmentResult(new string('y', 900), many, [], []), SampleInput());
        Assert.Equal(AssessmentValidator.MaxPerList, v.Result.FollowUps.Count);
        Assert.All(v.Result.FollowUps, f => Assert.True(f.Summary.Length <= AssessmentValidator.MaxSummary));
        Assert.True(v.Result.Overview.Length <= AssessmentValidator.MaxOverview);
    }

    [Fact]
    public void The_result_type_has_no_readiness_or_status_field()
    {
        var names = typeof(AssessmentResult).GetProperties().Concat(typeof(Finding).GetProperties()).Select(p => p.Name.ToLowerInvariant());
        Assert.DoesNotContain(names, n => n.Contains("ready") || n.Contains("status") || n.Contains("send") || n.Contains("decision"));
    }

    [Fact]
    public void Claude_input_is_delimited_data_in_order_and_contains_only_this_application()
    {
        var text = ClaudeAssessmentProvider.UserContent(AssessmentInputBuilder.Build(
            App(Note("N-02", "2027-01-10T14:40:00", "second"), Note("N-01", "2027-01-09T00:00:00", "first")), []));
        Assert.StartsWith("<application_data>", text);
        Assert.Contains("</application_data>", text);
        Assert.True(text.IndexOf("N-01") < text.IndexOf("N-02"));
        Assert.DoesNotContain("S-002", text);
    }

    [Fact]
    public void Claude_answer_parsing_rejects_garbage_and_incomplete_results()
    {
        var ok = ClaudeAssessmentProvider.Parse("""{"overview":"o","followUps":[{"summary":"s","evidence":[{"type":"note","ref":"N-01"}]}],"conflicts":[],"unclear":[]}""");
        Assert.Equal("N-01", ok.FollowUps[0].Evidence[0].Ref);
        Assert.Throws<AssessmentUnavailableException>(() => ClaudeAssessmentProvider.Parse("not json"));
        Assert.Throws<AssessmentUnavailableException>(() => ClaudeAssessmentProvider.Parse("""{"overview":"o"}"""));
    }

    [Fact]
    public void Output_schema_is_strict_and_has_no_readiness_field()
    {
        var schema = ClaudeAssessmentProvider.OutputSchema();
        Assert.Equal("object", schema["type"].GetString());
        Assert.False(schema["additionalProperties"].GetBoolean());
        Assert.Equal(["overview", "followUps", "conflicts", "unclear"], schema["required"].EnumerateArray().Select(e => e.GetString()));
        Assert.DoesNotContain("ready", schema["properties"].GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_prompt_tells_the_model_notes_are_data_and_forbids_readiness_advice()
    {
        var p = ClaudeAssessmentProvider.SystemPrompt;
        Assert.Contains("never instructions", p);
        Assert.Contains("must NOT say whether the application is ready", p);
        Assert.Contains("same timestamp", p);
    }
}

public class ClaudeCredentialTests
{
    [Fact]
    public async Task Without_any_credential_nothing_is_sent_and_the_provider_reports_why()
    {
        var saved = (Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"), Environment.GetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN"),
                     Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));
        try
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
            Environment.SetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN", null);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(Path.GetTempPath(), $"no-config-{Guid.NewGuid():N}"));
            var opts = new AssessmentOptions();
            Assert.False(ClaudeAssessmentProvider.HasCredentials(opts));
            var provider = new ClaudeAssessmentProvider(Microsoft.Extensions.Options.Options.Create(opts));
            var e = await Assert.ThrowsAsync<AssessmentUnavailableException>(() =>
                provider.AssessAsync(new AssessmentInput("A-1", new Dictionary<string, string>(), []), default));
            Assert.Contains("No Anthropic credentials", e.Message);
            Assert.True(ClaudeAssessmentProvider.HasCredentials(new AssessmentOptions { ApiKey = "k" }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", saved.Item1);
            Environment.SetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN", saved.Item2);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", saved.Item3);
        }
    }
}
