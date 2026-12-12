using Applystart.Web.Features.Programs;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Features.Reports;
using Applystart.Web.Features.Submissions;
using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Assessment;
using Applystart.Web.Features.Import;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")).UseSnakeCaseNamingConvention());

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(_ => new ReadinessEvaluator()); // explicit: the default rule set, never an empty one
builder.Services.AddScoped<ReadinessService>();

builder.Services.AddSingleton<ImportPlanner>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<HoldService>();
builder.Services.Configure<PartnerOptions>(builder.Configuration.GetSection("Partner"));
builder.Services.AddHttpClient<PartnerClient>((sp, c) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PartnerOptions>>().Value;
    c.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
});
builder.Services.AddScoped<SubmissionService>();
builder.Services.Configure<StudyQaOptions>(builder.Configuration.GetSection("StudyQa"));
builder.Services.AddHttpClient<StudyQaClient>((sp, c) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<StudyQaOptions>>().Value;
    c.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("ApplystartExercise/1.0");     // generic: no personal details
    c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    if (!string.IsNullOrWhiteSpace(o.ApiKey)) c.DefaultRequestHeaders.Add("X-Api-Key", o.ApiKey);
});
builder.Services.AddScoped<ProgramSyncService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<ApplicationQueries>();
builder.Services.AddScoped<ProgramQueries>();
builder.Services.Configure<AssessmentOptions>(builder.Configuration.GetSection("Assessment"));
builder.Services.AddSingleton<ClaudeAssessmentProvider>();
builder.Services.AddSingleton<RuleBasedAssessmentProvider>();
builder.Services.AddScoped(sp => new AssessmentService(
    sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ClaudeAssessmentProvider>(),
    sp.GetRequiredService<RuleBasedAssessmentProvider>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AssessmentOptions>>(), sp.GetRequiredService<TimeProvider>()));
builder.Services.Configure<ImportOptions>(builder.Configuration.GetSection("Import"));

var app = builder.Build();

app.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));

app.MapImport();
app.MapHolds();
app.MapSubmissions();
app.MapPrograms();
app.MapReports();
app.MapApplicationQueries();
app.MapAssessments();

app.Run();
