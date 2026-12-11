using Applystart.Web.Domain;
using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Features.Submissions;
using Applystart.Web.Infrastructure;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Applystart.Web.Tests.Submissions;

public sealed class SubmissionServiceTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    private readonly PartnerHost _partner = new(slowSeconds: 0.8, lateSeconds: 4);
    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");

    public async Task InitializeAsync()
    {
        await pg.InitializeAsync();
        if (!PostgresFixture.Available) return;
        await using var db = pg.NewContext();
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);
    }
    public async Task DisposeAsync() => await pg.DisposeAsync();
    public void Dispose() { _partner.Dispose(); if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 25, 9, 0, 0, TimeSpan.Zero);
    }
    private static readonly TimeProvider Clock = new FixedClock();

    private SubmissionService Svc(AppDbContext db, double timeout = 5, HttpMessageHandler? handler = null)
    {
        var http = handler is null ? _partner.Client(timeout)
            : new HttpClient(handler) { BaseAddress = new Uri("http://partner.test/"), Timeout = TimeSpan.FromSeconds(timeout) };
        return new SubmissionService(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), new PartnerClient(http), Clock,
            Options.Create(new Features.Submissions.PartnerOptions { TimeoutSeconds = (int)Math.Ceiling(timeout) }));
    }

    private async Task<Guid> IdOf(string caseRef)
    {
        await using var db = pg.NewContext();
        return (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == caseRef)).Id;
    }

    private async Task<SubmissionStatus> StatusOf(Guid id)
    {
        await using var db = pg.NewContext();
        return (await db.StudentApplications.AsNoTracking().SingleAsync(a => a.Id == id)).SubmissionStatus;
    }

    [PostgresFact]
    public async Task Not_ready_applications_are_refused_server_side_and_nothing_is_sent()
    {
        foreach (var (caseRef, rule) in new[] { ("A-1008", "R4"), ("A-1009", "R2"), ("A-1010", "R1"), ("A-1011", "R6") })
        {
            await using var db = pg.NewContext();
            var r = await Svc(db).SubmitAsync(await IdOf(caseRef), null);
            Assert.Equal(SubmitKind.NotReady, r.Kind);
            Assert.Contains(r.Blockers!, b => b.Id == rule);
        }
        Assert.Empty(await _partner.ReceiptsAsync());
    }

    [PostgresFact]
    public async Task A_hold_stops_a_send_and_clearing_it_allows_it()
    {
        var id = await IdOf("A-1013");
        await using (var db = pg.NewContext())
            await new HoldService(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock)
                .SetAsync(id, new HoldRequest("Student deciding whether to defer", "JT"));

        await using (var db = pg.NewContext())
            Assert.Equal(SubmitKind.NotReady, (await Svc(db).SubmitAsync(id, null)).Kind);
        Assert.Empty(await _partner.ReceiptsAsync());

        await using (var db = pg.NewContext())
        {
            await new HoldService(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock).ClearAsync(id);
            Assert.Equal(SubmitKind.Done, (await Svc(db).SubmitAsync(id, null)).Kind);
        }
    }

    [PostgresFact]
    public async Task Accepted_submission_is_recorded_and_cannot_be_sent_twice()
    {
        var id = await IdOf("A-1001");
        await using var db = pg.NewContext();
        var r = await Svc(db).SubmitAsync(id, "accept");
        Assert.Equal(SubmitKind.Done, r.Kind);
        Assert.Equal("Accepted", r.Status);
        Assert.Equal("Accepted", r.Submission!.Outcome);
        Assert.StartsWith("PR-", r.Submission.PartnerReference);
        Assert.Equal(1, r.Submission.Attempt);
        Assert.Equal(SubmissionStatus.Accepted, await StatusOf(id));

        await using var db2 = pg.NewContext();
        Assert.Equal(SubmitKind.AlreadyAccepted, (await Svc(db2).SubmitAsync(id, null)).Kind);
        Assert.Single(await _partner.ReceiptsAsync());
    }

    [PostgresFact]
    public async Task Rejection_is_shown_and_staff_can_send_again_with_a_new_key()
    {
        var id = await IdOf("A-1002");
        await using var db = pg.NewContext();
        var first = await Svc(db).SubmitAsync(id, "reject");
        Assert.Equal("Rejected", first.Submission!.Outcome);
        Assert.Equal(SubmissionStatus.RejectedByPartner, await StatusOf(id));
        Assert.Contains("requirements", first.Submission.Detail);

        await using var db2 = pg.NewContext();
        var second = await Svc(db2).SubmitAsync(id, "accept");
        Assert.Equal("Accepted", second.Submission!.Outcome);
        Assert.Equal(2, second.Submission.Attempt);
        Assert.NotEqual(first.Submission.IdempotencyKey, second.Submission.IdempotencyKey);   // a rejection is a final answer
    }

    [PostgresFact]
    public async Task Timeout_is_unconfirmed_and_a_retry_reuses_the_key_so_the_partner_flags_the_duplicate()
    {
        var id = await IdOf("A-1003");
        await using var db = pg.NewContext();
        var first = await Svc(db, timeout: 1).SubmitAsync(id, "timeout");
        Assert.Equal("TimedOut", first.Submission!.Outcome);
        Assert.Equal("Unconfirmed", first.Status);
        Assert.Equal(SubmissionStatus.Unconfirmed, await StatusOf(id));
        Assert.Single(await _partner.ReceiptsAsync());            // the partner DID get it

        await using var db2 = pg.NewContext();
        var retry = await Svc(db2).SubmitAsync(id, "accept");
        Assert.Equal("Accepted", retry.Submission!.Outcome);
        Assert.Equal(first.Submission.IdempotencyKey, retry.Submission.IdempotencyKey);
        Assert.Equal(2, retry.Submission.Attempt);

        var receipts = await _partner.ReceiptsAsync();
        Assert.Equal(2, receipts.Count);
        Assert.True(receipts[1].GetProperty("duplicate").GetBoolean());

        await using var db3 = pg.NewContext();
        var history = await Svc(db3).HistoryAsync(id);
        Assert.Equal([2, 1], history!.Select(h => h.Attempt));
    }

    [PostgresFact]
    public async Task An_unreachable_partner_is_unconfirmed_not_failed()
    {
        var id = await IdOf("A-1004");
        await using var db = pg.NewContext();
        var r = await Svc(db, handler: new ThrowingHandler()).SubmitAsync(id, null);
        Assert.Equal("Error", r.Submission!.Outcome);
        Assert.Contains("Could not reach", r.Submission.Detail);
        Assert.Equal(SubmissionStatus.Unconfirmed, await StatusOf(id));
    }

    [PostgresFact]
    public async Task An_unexpected_partner_error_marks_the_application_failed()
    {
        var id = await IdOf("A-1005");
        await using var db = pg.NewContext();
        var r = await Svc(db, handler: new StatusHandler(System.Net.HttpStatusCode.InternalServerError)).SubmitAsync(id, null);
        Assert.Equal("Error", r.Submission!.Outcome);
        Assert.Equal(500, r.Submission.HttpStatus);
        Assert.Equal(SubmissionStatus.Failed, await StatusOf(id));
    }

    [PostgresFact]
    public async Task Two_simultaneous_sends_result_in_exactly_one_partner_call()
    {
        var id = await IdOf("A-1006");
        await using var dbA = pg.NewContext();
        await using var dbB = pg.NewContext();
        var results = await Task.WhenAll(Svc(dbA).SubmitAsync(id, "slow"), Svc(dbB).SubmitAsync(id, "slow"));
        Assert.Single(results, r => r.Kind == SubmitKind.Done);
        Assert.Single(results, r => r.Kind == SubmitKind.Busy);
        Assert.Single(await _partner.ReceiptsAsync());
    }

    [PostgresFact]
    public async Task A_send_interrupted_long_ago_does_not_wedge_the_application()
    {
        var id = await IdOf("A-1007");
        var key = Guid.NewGuid();
        await using (var db = pg.NewContext())
        {
            (await db.StudentApplications.SingleAsync(a => a.Id == id)).SubmissionStatus = SubmissionStatus.Submitting;
            db.Submissions.Add(new Submission { ApplicationId = id, IdempotencyKey = key, Attempt = 1,
                SentAt = Clock.GetUtcNow().AddMinutes(-10) });
            await db.SaveChangesAsync();
        }
        await using var db2 = pg.NewContext();
        var r = await Svc(db2).SubmitAsync(id, "accept");
        Assert.Equal(SubmitKind.Done, r.Kind);
        Assert.Equal(key, r.Submission!.IdempotencyKey);          // may have been delivered, so same key
        Assert.Equal(2, r.Submission.Attempt);
    }

    [PostgresFact]
    public async Task A_recent_in_flight_send_is_busy()
    {
        var id = await IdOf("A-1014");
        await using (var db = pg.NewContext())
        {
            (await db.StudentApplications.SingleAsync(a => a.Id == id)).SubmissionStatus = SubmissionStatus.Submitting;
            db.Submissions.Add(new Submission { ApplicationId = id, IdempotencyKey = Guid.NewGuid(), Attempt = 1, SentAt = Clock.GetUtcNow() });
            await db.SaveChangesAsync();
        }
        await using var db2 = pg.NewContext();
        Assert.Equal(SubmitKind.Busy, (await Svc(db2).SubmitAsync(id, null)).Kind);
    }

    [PostgresFact]
    public async Task Invalid_mode_and_unknown_application()
    {
        await using var db = pg.NewContext();
        Assert.Equal(SubmitKind.InvalidMode, (await Svc(db).SubmitAsync(await IdOf("A-1001"), "explode")).Kind);
        Assert.Equal(SubmitKind.NotFound, (await Svc(db).SubmitAsync(Guid.NewGuid(), null)).Kind);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            throw new HttpRequestException("Connection refused");
    }

    private sealed class StatusHandler(System.Net.HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(code));
    }
}
