using System.Net;
using System.Net.Http.Json;

namespace Applystart.Web.Tests.Submissions;

public sealed class PartnerListenerTests : IDisposable
{
    private readonly PartnerHost _host = new();
    public void Dispose() => _host.Dispose();

    private static object Body(string caseRef = "A-1001") => new
    {
        caseRef, applicant = new { name = "Maya Sen", email = "maya.sen@example.test", studentRef = "S-001" },
        program = new { id = "seed:asu", name = "Arizona State University" }, files = new[] { new { filename = "A-1001.pdf", sha256 = "ab", sizeBytes = 10 } },
    };

    private static async Task<HttpResponseMessage> Post(HttpClient c, object body, string? mode = null, string? key = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "submissions") { Content = JsonContent.Create(body) };
        if (mode is not null) req.Headers.Add("X-Partner-Mode", mode);
        if (key is not null) req.Headers.Add("Idempotency-Key", key);
        return await c.SendAsync(req);
    }

    [Fact]
    public async Task Accepts_by_default_and_records_the_receipt()
    {
        var c = _host.Client();
        var res = await Post(c, Body(), key: "k1");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("accepted", json.GetProperty("status").GetString());
        Assert.StartsWith("PR-", json.GetProperty("reference").GetString());
        Assert.Single(await _host.ReceiptsAsync());
    }

    [Fact]
    public async Task Rejects_with_422_and_a_reason()
    {
        var res = await Post(_host.Client(), Body(), "reject");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("rejected", json.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("reason").GetString()));
    }

    [Fact]
    public async Task The_same_idempotency_key_is_recorded_again_and_flagged_with_the_same_reference()
    {
        var c = _host.Client();
        var a = await (await Post(c, Body(), key: "same")).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var b = await (await Post(c, Body(), key: "same")).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(a.GetProperty("reference").GetString(), b.GetProperty("reference").GetString());
        var receipts = await _host.ReceiptsAsync();
        Assert.Equal(2, receipts.Count);
        Assert.False(receipts[0].GetProperty("duplicate").GetBoolean());
        Assert.True(receipts[1].GetProperty("duplicate").GetBoolean());
    }

    [Fact]
    public async Task Duplicate_mode_records_one_submission_twice()
    {
        var res = await Post(_host.Client(), Body(), "duplicate");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var receipts = await _host.ReceiptsAsync();
        Assert.Equal(2, receipts.Count);
        Assert.Equal(receipts[0].GetProperty("reference").GetString(), receipts[1].GetProperty("reference").GetString());
        Assert.True(receipts[1].GetProperty("duplicate").GetBoolean());
    }

    [Fact]
    public async Task Slow_mode_still_answers_but_takes_time()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var res = await Post(_host.Client(), Body(), "slow");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(sw.Elapsed >= TimeSpan.FromMilliseconds(150));
    }

    [Fact]
    public async Task Timeout_mode_records_the_submission_even_though_the_caller_gives_up()
    {
        var c = _host.Client(timeoutSeconds: 0.5);
        await Assert.ThrowsAnyAsync<TaskCanceledException>(() => Post(c, Body(), "timeout", "late"));
        var receipts = await _host.ReceiptsAsync();
        Assert.Single(receipts);
        Assert.Equal("accepted-late", receipts[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Per_case_default_mode_applies_without_a_header()
    {
        var c = _host.Client();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("config/modes/A-1002", new { mode = "reject" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Post(c, Body("A-1002"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(c, Body("A-1003"))).StatusCode);   // other cases unaffected
    }

    [Fact]
    public async Task Invalid_requests_are_400()
    {
        var c = _host.Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, Body(), "explode")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, new { applicant = new { name = "x" } })).StatusCode);
    }
}
