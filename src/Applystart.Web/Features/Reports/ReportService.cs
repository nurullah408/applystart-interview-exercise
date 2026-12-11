using System.Data.Common;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Reports;

public sealed record ProgramReportRow(
    string Program, int Applications, int Ready, int NotReady, int WithMultipleFiles, int ApplicantsAlsoElsewhere,
    int MultiFileApplicantsAlsoElsewhere);

public sealed record ApplicantReportRow(
    string StudentRef, string? FullName, string? Email, int Applications, int ReadyApplications, string Status, string? Detail);

public sealed record Report(DateTimeOffset GeneratedAt, IReadOnlyList<ProgramReportRow> Programs, IReadOnlyList<ApplicantReportRow> Applicants);

/// Runs the SQL from db/report_*.sql (embedded) straight against the database. The same text is in the README.
public sealed class ReportService(AppDbContext db, TimeProvider clock)
{
    public static string Sql(string name)
    {
        var asm = typeof(ReportService).Assembly;
        using var s = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing embedded SQL '{name}'.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public async Task<Report> BuildAsync(CancellationToken ct = default)
    {
        var programs = await QueryAsync("report_programs.sql", r => new ProgramReportRow(
            r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6)), ct);
        var applicants = await QueryAsync("report_applicants.sql", r => new ApplicantReportRow(
            r.GetString(0), Str(r, 1), Str(r, 2), r.GetInt32(3), r.GetInt32(4), r.GetString(5), Str(r, 6)), ct);
        return new Report(clock.GetUtcNow(), programs, applicants);
    }

    private async Task<List<T>> QueryAsync<T>(string resource, Func<DbDataReader, T> map, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State != System.Data.ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = Sql(resource);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var rows = new List<T>();
            while (await reader.ReadAsync(ct)) rows.Add(map(reader));
            return rows;
        }
        finally { if (wasClosed) await conn.CloseAsync(); }
    }

    private static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
}

public static class ReportEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/report", async (ReportService svc, CancellationToken ct) => Results.Ok(await svc.BuildAsync(ct)));
}
