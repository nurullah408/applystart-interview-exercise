using System.Net;
using System.Text;

namespace Applystart.Web.Tests.Programs;

/// Canned StudyQA responses shaped like the real API (captured from https://studyqa.com/api/v1).
public sealed class FakeStudyQa : HttpMessageHandler
{
    public List<string> Requests { get; } = [];
    public Func<string, HttpResponseMessage?>? Override { get; set; }
    /// university id -> (date, estimated); missing = no deadline published
    public Dictionary<int, (string Date, bool Estimated)> Deadlines { get; } = [];
    public HashSet<int> UnknownUniversities { get; } = [];

    public HttpClient Client() => new(this) { BaseAddress = new Uri("https://studyqa.test/api/v1/") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.PathAndQuery.Replace("/api/v1/", "");
        Requests.Add(path);
        if (Override?.Invoke(path) is { } custom) return Task.FromResult(custom);

        if (path.StartsWith("universities/"))
        {
            var id = int.Parse(path["universities/".Length..]);
            if (UnknownUniversities.Contains(id)) return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"not_found\"}}"));
            return Task.FromResult(Json(HttpStatusCode.OK,
                """{"data":{"id":__ID__,"name":"University __ID__","url":"https://studyqa.com/uni/u__ID__","city":"Somewhere","country":{"code":"US","name":"United States"}}}"""
                    .Replace("__ID__", id.ToString())));
        }
        if (path.StartsWith("programs?uni="))
        {
            var id = int.Parse(path["programs?uni=".Length..].Split('&')[0]);
            if (!Deadlines.TryGetValue(id, out var d))
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":[{"id":1,"name":"P","application_deadline":null}],"meta":{"total":1}}"""));
            return Task.FromResult(Json(HttpStatusCode.OK,
                """{"data":[{"id":1,"name":"P","application_deadline":{"date":"__DATE__","estimated":__EST__,"note":"x"}}],"meta":{"total":1}}"""
                    .Replace("__DATE__", d.Date).Replace("__EST__", d.Estimated ? "true" : "false")));
        }
        return Task.FromResult(Json(HttpStatusCode.NotFound, "{}"));
    }

    public static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
