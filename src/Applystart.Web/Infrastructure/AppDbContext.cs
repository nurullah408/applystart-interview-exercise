using Applystart.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Applicant> Applicants => Set<Applicant>();
    public DbSet<Domain.Program> Programs => Set<Domain.Program>();
    public DbSet<ProgramAlias> ProgramAliases => Set<ProgramAlias>();
    public DbSet<StudentApplication> StudentApplications => Set<StudentApplication>();
    public DbSet<ApplicationFile> ApplicationFiles => Set<ApplicationFile>();
    public DbSet<ApplicationNote> ApplicationNotes => Set<ApplicationNote>();
    public DbSet<ReadinessResult> ReadinessResults => Set<ReadinessResult>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<ImportRun> ImportRuns => Set<ImportRun>();
    public DbSet<ImportIssue> ImportIssues => Set<ImportIssue>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Applicant>(e =>
        {
            e.HasIndex(x => x.StudentRef).IsUnique();
            e.HasIndex(x => x.Email).IsUnique();   // nullable: Postgres allows many NULLs
        });

        m.Entity<Domain.Program>(e =>
        {
            e.HasIndex(x => x.ExternalId).IsUnique();
            e.HasIndex(x => x.StudyQaId).IsUnique();   // nullable: many unlinked programs allowed
            e.HasMany(x => x.Aliases).WithOne().HasForeignKey(a => a.ProgramId).OnDelete(DeleteBehavior.Cascade);
        });
        // Unique per program, NOT globally: an alias that maps to several programs (e.g. "uw") is ambiguous, never guessed.
        m.Entity<ProgramAlias>().HasIndex(x => new { x.ProgramId, x.Alias }).IsUnique();

        m.Entity<StudentApplication>(e =>
        {
            e.HasIndex(x => x.LegacyCaseRef).IsUnique();
            e.HasIndex(x => new { x.ApplicantId, x.ProgramId }).IsUnique(); // one application per applicant per program
            e.HasOne(x => x.Applicant).WithMany(a => a.Applications).HasForeignKey(x => x.ApplicantId);
            e.HasOne(x => x.Program).WithMany().HasForeignKey(x => x.ProgramId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Readiness).WithOne().HasForeignKey<ReadinessResult>(r => r.ApplicationId);
            e.HasMany(x => x.Files).WithOne().HasForeignKey(f => f.ApplicationId);
            e.HasMany(x => x.Notes).WithOne().HasForeignKey(n => n.ApplicationId);
            e.HasMany(x => x.Submissions).WithOne().HasForeignKey(s => s.ApplicationId);
        });

        m.Entity<ApplicationFile>().HasIndex(x => new { x.ApplicationId, x.OriginalFilename }).IsUnique();
        m.Entity<ApplicationNote>().HasIndex(x => x.LegacyNoteRef).IsUnique();

        m.Entity<ReadinessResult>(e =>
        {
            e.HasKey(x => x.ApplicationId);
            e.Property(x => x.Results).HasColumnType("jsonb");
        });
        m.Entity<Submission>().HasIndex(x => new { x.ApplicationId, x.Attempt });
        m.Entity<Assessment>(e =>
        {
            e.Property(x => x.Findings).HasColumnType("jsonb");
            e.HasOne<StudentApplication>().WithMany().HasForeignKey(x => x.ApplicationId);
            e.HasIndex(x => new { x.ApplicationId, x.GeneratedAt });
        });
        m.Entity<ImportRun>().HasMany(x => x.Issues).WithOne().HasForeignKey(i => i.ImportRunId);
        m.Entity<ImportIssue>().Property(x => x.Source).HasColumnType("jsonb");
    }
}
