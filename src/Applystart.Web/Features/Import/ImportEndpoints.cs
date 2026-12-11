using Microsoft.Extensions.Options;

namespace Applystart.Web.Features.Import;

public static class ImportEndpoints
{
    public static void MapImport(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/import");

        // Runs the import on the workbook bundled in the repo (data/legacy). Repeatable and idempotent.
        g.MapPost("/bundled", async (ImportService svc, IOptions<ImportOptions> o, IWebHostEnvironment env, CancellationToken ct) =>
        {
            var opts = o.Value;
            var path = Path.GetFullPath(opts.BundledWorkbook, env.ContentRootPath);
            if (!File.Exists(path)) return Results.Problem($"Bundled workbook not found: {path}", statusCode: 404);
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);   // read-only
            return Results.Ok(await svc.RunAsync(fs, Path.GetFileName(path),
                Path.GetFullPath(opts.FilesDir, env.ContentRootPath), Path.GetFullPath(opts.StorageRoot, env.ContentRootPath), ct));
        });

        // Upload a workbook; attachments are resolved from the configured files folder.
        g.MapPost("/", async (IFormFile file, ImportService svc, IOptions<ImportOptions> o, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "Upload an .xlsx workbook." });
            var opts = o.Value;
            try
            {
                await using var s = file.OpenReadStream();
                return Results.Ok(await svc.RunAsync(s, file.FileName,
                    Path.GetFullPath(opts.FilesDir, env.ContentRootPath), Path.GetFullPath(opts.StorageRoot, env.ContentRootPath), ct));
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
            {
                return Results.BadRequest(new { error = $"Could not read the workbook: {e.Message}" });
            }
        }).DisableAntiforgery();
    }
}
