using System.Net;
using Applystart.Web.Features.Programs;

namespace Applystart.Web.Tests.Programs;

public class StudyQaClientTests
{
    private static readonly DateOnly Today = new(2027, 1, 25);

    [Fact]
    public async Task Reads_a_university_card()
    {
        var u = await new StudyQaClient(new FakeStudyQa().Client()).GetUniversityAsync(72841, default);
        Assert.Equal(72841, u!.Id);
        Assert.Equal("US", u.CountryCode);
        Assert.StartsWith("https://studyqa.com/uni/", u.Url);
    }

    [Fact]
    public async Task Unknown_university_is_null_not_an_error()
    {
        var fake = new FakeStudyQa();
        fake.UnknownUniversities.Add(1);
        Assert.Null(await new StudyQaClient(fake.Client()).GetUniversityAsync(1, default));
    }

    [Fact]
    public async Task Reads_the_nearest_deadline_and_the_estimated_flag()
    {
        var fake = new FakeStudyQa { Deadlines = { [5] = ("2027-03-15", true) } };
        var d = await new StudyQaClient(fake.Client()).GetNextDeadlineAsync(5, Today, default);
        Assert.Equal(new DateOnly(2027, 3, 15), d!.Date);
        Assert.True(d.Estimated);
        var request = fake.Requests.Single();                                // one request: the API filters and sorts
        Assert.Contains("sort=deadline_upcoming", request);
        Assert.Contains("deadline_from=2027-02-24", request);                // today (01-25) + 30 days
    }

    [Fact]
    public async Task No_published_deadline_is_null()
    {
        Assert.Null(await new StudyQaClient(new FakeStudyQa().Client()).GetNextDeadlineAsync(5, Today, default));
    }

    [Fact]
    public async Task A_deadline_in_the_past_or_inside_the_lead_window_is_never_trusted()
    {
        var fake = new FakeStudyQa { Deadlines = { [5] = ("2027-02-10", false) } };   // before today + 30 days
        Assert.Null(await new StudyQaClient(fake.Client()).GetNextDeadlineAsync(5, Today, default));
    }

    [Fact]
    public async Task Rate_limit_is_reported_with_retry_after()
    {
        var fake = new FakeStudyQa { Override = _ =>
        {
            var r = FakeStudyQa.Json(HttpStatusCode.TooManyRequests, "{}");
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(42));
            return r;
        } };
        var e = await Assert.ThrowsAsync<StudyQaRateLimitedException>(() => new StudyQaClient(fake.Client()).GetUniversityAsync(1, default));
        Assert.Equal(TimeSpan.FromMinutes(42), e.RetryAfter);
    }

    [Fact]
    public async Task Server_errors_and_garbage_become_api_exceptions()
    {
        var down = new FakeStudyQa { Override = _ => FakeStudyQa.Json(HttpStatusCode.BadGateway, "") };
        await Assert.ThrowsAsync<StudyQaApiException>(() => new StudyQaClient(down.Client()).GetUniversityAsync(1, default));
        var junk = new FakeStudyQa { Override = _ => FakeStudyQa.Json(HttpStatusCode.OK, "<html>not json") };
        await Assert.ThrowsAsync<StudyQaApiException>(() => new StudyQaClient(junk.Client()).GetUniversityAsync(1, default));
    }
}
