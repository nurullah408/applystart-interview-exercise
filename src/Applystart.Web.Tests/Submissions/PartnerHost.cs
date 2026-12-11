extern alias PartnerApp;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Applystart.Web.Tests.Submissions;

/// Runs the real partner listener in memory (no ports) with short delays for tests.
public sealed class PartnerHost : IDisposable
{
    private readonly string _log = Path.Combine(Path.GetTempPath(), $"partner-{Guid.NewGuid():N}.jsonl");
    private readonly WebApplicationFactory<PartnerApp::Program> _factory;

    public PartnerHost(double slowSeconds = 0.2, double lateSeconds = 3)
    {
        _factory = new WebApplicationFactory<PartnerApp::Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Partner:SlowSeconds"] = slowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Partner:LateResponseSeconds"] = lateSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Partner:LogFile"] = _log,
            }));
        });
    }

    /// An HttpClient wired to the in-memory listener, with the same shape the web app uses.
    public HttpClient Client(double timeoutSeconds = 5)
    {
        var c = _factory.CreateClient();
        c.BaseAddress = new Uri("http://partner.test/");
        c.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        return c;
    }

    public async Task<IReadOnlyList<System.Text.Json.JsonElement>> ReceiptsAsync()
    {
        using var c = _factory.CreateClient();
        return (await c.GetFromJsonAsync<List<System.Text.Json.JsonElement>>("/submissions"))!;
    }

    public void Dispose()
    {
        _factory.Dispose();
        if (File.Exists(_log)) File.Delete(_log);
    }
}
